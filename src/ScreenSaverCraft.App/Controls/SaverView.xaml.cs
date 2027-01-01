using ScreenSaverCraft.App.Rendering;
using ScreenSaverCraft.Core;
using SkiaSharp;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ScreenSaverCraft.App.Controls;

/// <summary>SkiaSharp 프레임을 WPF Image에 표시하고 영상 레이어를 겹친 뷰.</summary>
public partial class SaverView : UserControl
{
    private readonly RenderEngine _engine = new();
    private readonly DispatcherTimer _timer;
    private WriteableBitmap? _bitmap;
    private int _pixelWidth;
    private int _pixelHeight;
    private long _lastFrame;
    // Loaded 전에는 재생기를 열지 않는다. Unloaded와 같은 상태로 시작해
    // 생성 직후 Options 설정이 미리 재생을 시작하지 않게 한다.
    private bool _unloaded = true;
    private bool _paused;
    private double _dpiScale;
    private static readonly string[] VideoExtensions = [".mp4", ".wmv", ".avi", ".mkv", ".webm"];
    private readonly MediaPlayer _bgmPlayer = new();
    private string? _bgmPath;
    private bool _bgmOpened;
    private bool _bgmPlaying;
    private bool _bgmEnded;
    private bool _backgroundMusicEnabled = true;
    private SaverOptions _options = new();

    /// <summary>다중 모니터 세션에서 이 창이 배경 음악을 재생할지 지정한다.</summary>
    public bool BackgroundMusicEnabled
    {
        get => _backgroundMusicEnabled;
        set
        {
            if (_backgroundMusicEnabled == value) return;
            _backgroundMusicEnabled = value;
            ConfigureBgmLayer();
        }
    }

    /// <summary>현재 옵션에 재생할 수 있는 배경 음악이 있는지 여부.</summary>
    public bool HasBackgroundMusic =>
        _options.Template is Templates.Slideshow or Templates.Video &&
        ProjectStore.ResolveMedia(_options.BackgroundMusic) is not null;

    public SaverOptions Options
    {
        get => _options;
        set
        {
            _options = value;
            _lastFrame = 0;
            _engine.Reset();
            ConfigureVideoLayer();
            ConfigureBgmLayer();
        }
    }

    public void Refresh()
    {
        _lastFrame = 0;
        _engine.Reset();
        ConfigureVideoLayer();
        ConfigureBgmLayer();
    }

    /// <summary>렌더·영상 레이어는 그대로 두고 배경 음악 옵션(파일·볼륨·반복)만 즉시 반영한다.</summary>
    public void RefreshBackgroundMusic() => ConfigureBgmLayer();

    /// <summary>다른 모달 창 뒤에서 렌더 루프와 동영상 재생을 멈춘다.</summary>
    public void Pause()
    {
        _paused = true;
        _timer.Stop();
        if (!_unloaded)
        {
            VideoPlayer.Pause();
            if (_bgmPlaying)
            {
                _bgmPlayer.Pause();
                _bgmPlaying = false;
            }
        }
    }

    /// <summary>모달 창이 닫히면 렌더 루프를 다시 시작한다.</summary>
    public void Resume()
    {
        if (_unloaded) return;
        _paused = false;
        _lastFrame = 0;
        _timer.Start();
        // Pause()로 멈춘 MediaElement는 Resume()에서 다시 재생해야 한다.
        // Stop이 아니므로 현재 위치에서 이어 재생되며 처음부터 다시 시작하지 않는다.
        if (!_unloaded && VideoPlayer.Visibility == Visibility.Visible && VideoPlayer.Source is not null)
            VideoPlayer.Play();
        // 반복이 꺼진 배경 음악은 끝난 뒤 다시 시작하지 않는다.
        if (!_unloaded && _bgmPath is not null && _bgmOpened && !_bgmEnded && !_bgmPlaying)
        {
            _bgmPlayer.Play();
            _bgmPlaying = true;
        }
    }

    /// <summary>현재 옵션으로 지정된 크기의 비트맵에 프레임을 렌더링하여 반환한다.</summary>
    public SKBitmap RenderToBitmap(int width, int height, SaverOptions options, long nowMs)
    {
        var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        _engine.Render(canvas, width, height, options, nowMs);
        canvas.Flush();
        return bitmap;
    }

    public SaverView()
    {
        InitializeComponent();
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(8)
        };
        _timer.Tick += OnTick;
        Loaded += (_, _) =>
        {
            _unloaded = false;
            RebuildSurface();
            ConfigureVideoLayer();
            ConfigureBgmLayer();
            if (!_paused) _timer.Start();
        };
        // Source를 비우지 않으면 동영상 파일 핸들이 남아 프로젝트 저장·미디어 덮어쓰기가 실패할 수 있다.
        Unloaded += (_, _) =>
        {
            _unloaded = true;
            _timer.Stop();
            // 해제 후 도착하는 MediaOpened가 재생을 다시 시작하지 않도록 핸들러를 먼저 뗀다.
            VideoPlayer.MediaOpened -= OnMediaOpened;
            VideoPlayer.MediaEnded -= OnMediaEnded;
            VideoPlayer.Stop();
            VideoPlayer.Source = null;
            _bgmPlayer.Stop();
            _bgmPlayer.Close();
            _bgmPath = null;
            _bgmOpened = false;
            _bgmPlaying = false;
            _bgmEnded = false;
            ReleaseSurface();
            _engine.Dispose();
        };
        SizeChanged += (_, _) =>
        {
            RebuildSurface();
            if (VideoPlayer.Visibility == Visibility.Visible) ConfigureWatermarkOverlay();
        };
        VideoPlayer.MediaOpened += OnMediaOpened;
        VideoPlayer.MediaEnded += OnMediaEnded;
        _bgmPlayer.MediaOpened += OnBgmMediaOpened;
        _bgmPlayer.MediaEnded += OnBgmMediaEnded;
        _bgmPlayer.MediaFailed += (_, _) =>
        {
            // 재생 실패한 배경 음악은 조용히 건너뛴다.
            _bgmOpened = false;
            _bgmPlaying = false;
        };
    }

    private void OnBgmMediaOpened(object? sender, EventArgs e)
    {
        if (_unloaded || _bgmPath is null) return;
        _bgmOpened = true;
        if (_paused || _bgmEnded || _bgmPlaying) return;
        _bgmPlayer.Play();
        _bgmPlaying = true;
    }

    private void OnBgmMediaEnded(object? sender, EventArgs e)
    {
        if (_unloaded || _bgmPath is null) return;
        if (!_options.BackgroundMusicLoop)
        {
            _bgmPlaying = false;
            _bgmEnded = true;
            _bgmPlayer.Stop();
            return;
        }
        _bgmPlayer.Position = TimeSpan.Zero;
        if (_paused)
        {
            _bgmPlaying = false;
            return;
        }
        _bgmPlayer.Play();
        _bgmPlaying = true;
    }

    /// <summary>슬라이드·영상 템플릿에서 내부 오디오 자산을 배경 음악으로 재생한다.</summary>
    private void ConfigureBgmLayer()
    {
        if (_unloaded)
        {
            _bgmPath = null;
            _bgmOpened = false;
            _bgmPlaying = false;
            _bgmEnded = false;
            return;
        }

        var supportsBgm = _options.Template is Templates.Slideshow or Templates.Video;
        var path = _backgroundMusicEnabled && supportsBgm
            ? ProjectStore.ResolveMedia(_options.BackgroundMusic)
            : null;
        if (path is null)
        {
            _bgmPath = null;
            _bgmOpened = false;
            _bgmPlaying = false;
            _bgmEnded = false;
            _bgmPlayer.Stop();
            _bgmPlayer.Close();
            return;
        }

        _bgmPlayer.Volume = Math.Clamp(_options.BackgroundMusicVolume, 0, 1);
        // 영상의 음소거 옵션은 영상 트랙에만 적용하고 배경 음악은 별개로 재생한다.
        _bgmPlayer.IsMuted = false;
        if (!string.Equals(_bgmPath, path, StringComparison.OrdinalIgnoreCase))
        {
            _bgmPath = path;
            _bgmOpened = false;
            _bgmPlaying = false;
            _bgmEnded = false;
            _bgmPlayer.Open(new Uri(path, UriKind.Absolute));
            return;
        }
        if (_options.BackgroundMusicLoop && _bgmEnded)
        {
            _bgmEnded = false;
            _bgmPlayer.Position = TimeSpan.Zero;
            if (!_paused)
            {
                _bgmPlayer.Play();
                _bgmPlaying = true;
            }
            return;
        }
        if (!_paused && _bgmOpened && !_bgmEnded && !_bgmPlaying)
        {
            _bgmPlayer.Play();
            _bgmPlaying = true;
        }
    }

    private void OnMediaOpened(object sender, RoutedEventArgs e)
    {
        if (_unloaded) return;
        VideoPlayer.SpeedRatio = Math.Clamp(_options.PlaybackRate, 0.25, 4);
        VideoPlayer.Play();
    }

    private void OnMediaEnded(object sender, RoutedEventArgs e)
    {
        if (_unloaded || !_options.Loop) return;
        VideoPlayer.Position = TimeSpan.Zero;
        VideoPlayer.Play();
    }

    private void ConfigureVideoLayer()
    {
        var isVideo = _options.Template == Templates.Video;
        // MediaElement에는 동영상만 넘긴다. GIF는 Skia 레이어, 정적 이미지는 재생목록이 담당한다.
        var candidates = isVideo
            ? _options.MediaFiles
                .Where(a => VideoExtensions.Any(ext => a.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                .Select(ProjectStore.ResolveMedia)
                .Where(p => p is not null)
                .Select(p => p!)
                .ToList()
            : [];
        string? path = null;
        if (candidates.Count > 0)
        {
            // Math.Abs(int.MinValue)는 OverflowException을 던지므로 부호 없는 값으로 인덱스를 계산한다.
            var index = _options.Shuffle && candidates.Count > 1
                ? (int)((uint)string.Join('|', candidates).GetHashCode(StringComparison.Ordinal) % (uint)candidates.Count)
                : 0;
            path = candidates[index];
        }
        var useLayer = isVideo && path is not null;

        VideoPlayer.Visibility = useLayer ? Visibility.Visible : Visibility.Collapsed;
        if (!useLayer)
        {
            WatermarkOverlay.Visibility = Visibility.Collapsed;
            VideoPlayer.Stop();
            VideoPlayer.Source = null;
            return;
        }

        VideoPlayer.IsMuted = _options.Mute;
        VideoPlayer.SpeedRatio = Math.Clamp(_options.PlaybackRate, 0.25, 4);
        if (!string.Equals(VideoPlayer.Source?.OriginalString, path, StringComparison.OrdinalIgnoreCase))
        {
            // 재생은 MediaOpened에서 한 번만 시작한다. 여기서도 Play()를 부르면 처음부터 다시 재생된다.
            VideoPlayer.Source = new Uri(path!, UriKind.Absolute);
        }
        ConfigureWatermarkOverlay();
    }

    /// <summary>영상 레이어 위에도 워터마크가 보이도록 WPF 오버레이를 맞춘다. 일반 캔버스 재생에서는 렌더러가 그린다.</summary>
    private void ConfigureWatermarkOverlay()
    {
        var position = (_options.WatermarkPosition ?? string.Empty).Trim().ToLowerInvariant();
        var opacity = Math.Clamp(_options.WatermarkOpacity, 0, 1);
        var text = (_options.WatermarkText ?? string.Empty)
            .Replace('|', ' ')
            .ReplaceLineEndings(" ")
            .Trim();
        var imagePath = ProjectStore.ResolveMedia(_options.WatermarkImage);
        var hasImage = !string.IsNullOrWhiteSpace(imagePath) &&
                       System.IO.File.Exists(imagePath);
        var hasText = !string.IsNullOrWhiteSpace(text);
        if (position.Length == 0 || position == "none" || opacity <= 0.01 || (!hasText && !hasImage))
        {
            WatermarkOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        var isLeft = position.Contains("left", StringComparison.Ordinal);
        var isRight = position.Contains("right", StringComparison.Ordinal);
        var horizontal = isLeft ? HorizontalAlignment.Left
            : isRight ? HorizontalAlignment.Right
            : HorizontalAlignment.Center;
        var vertical = position.StartsWith("top", StringComparison.Ordinal) ? VerticalAlignment.Top
            : position.StartsWith("bottom", StringComparison.Ordinal) ? VerticalAlignment.Bottom
            : VerticalAlignment.Center;
        WatermarkStack.HorizontalAlignment = horizontal;
        WatermarkStack.VerticalAlignment = vertical;
        var margin = Math.Clamp(_options.WatermarkMargin, 0, 120) * Math.Max(ActualHeight, 1) / 1080;
        WatermarkStack.Margin = new Thickness(Math.Max(0, margin));
        WatermarkStack.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        WatermarkStack.RenderTransform = new System.Windows.Media.RotateTransform(
            Math.Clamp(_options.WatermarkRotation, -45, 45));
        WatermarkOverlay.Opacity = opacity;
        WatermarkOverlay.Visibility = Visibility.Visible;

        if (hasImage)
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(imagePath!, UriKind.Absolute);
                image.EndInit();
                image.Freeze();
                WatermarkImageControl.Source = image;
                WatermarkImageControl.MaxWidth = Math.Max(1, ActualWidth * Math.Clamp(_options.WatermarkImageScale, 0.05, 0.6));
                WatermarkImageControl.MaxHeight = Math.Max(1, ActualHeight * 0.5);
                WatermarkImageControl.HorizontalAlignment = horizontal;
                WatermarkImageControl.Visibility = Visibility.Visible;
            }
            catch
            {
                WatermarkImageControl.Source = null;
                WatermarkImageControl.Visibility = Visibility.Collapsed;
                hasImage = false;
            }
        }
        else
        {
            WatermarkImageControl.Source = null;
            WatermarkImageControl.Visibility = Visibility.Collapsed;
        }

        if (hasText)
        {
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (dpi <= 0) dpi = 1;
            var scale = Math.Clamp(ActualHeight * dpi / 1080, 0.25, 3.0);
            WatermarkTextBlock.Text = text;
            WatermarkTextBlock.FontSize = Math.Max(8,
                Math.Clamp(_options.WatermarkFontSize, 12, 96) * scale / dpi);
            var watermarkFont = string.IsNullOrWhiteSpace(_options.WatermarkFontFamily)
                ? _options.FontFamilyName
                : _options.WatermarkFontFamily;
            try { WatermarkTextBlock.FontFamily = new FontFamily(watermarkFont); } catch { }
            WatermarkTextBlock.FontWeight = _options.WatermarkBold ? FontWeights.Bold : FontWeights.Normal;
            WatermarkTextBlock.FontStyle = _options.WatermarkItalic ? FontStyles.Italic : FontStyles.Normal;
            WatermarkTextBlock.Foreground = ReadableBrush(_options.WatermarkColor, _options.BackgroundColor);
            WatermarkTextBlock.HorizontalAlignment = horizontal;
            WatermarkTextBlock.TextAlignment = isLeft ? TextAlignment.Left
                : isRight ? TextAlignment.Right
                : TextAlignment.Center;
            WatermarkTextBlock.Margin = new Thickness(0, hasImage ? Math.Max(4, margin / 2) : 0, 0, 0);
            WatermarkTextBlock.Effect = _options.WatermarkShadow
                ? new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 4,
                    ShadowDepth = 1,
                    Opacity = 0.8
                }
                : null;
            WatermarkTextBlock.Visibility = Visibility.Visible;
        }
        else
        {
            WatermarkTextBlock.Visibility = Visibility.Collapsed;
        }

        if (!hasText && !hasImage) WatermarkOverlay.Visibility = Visibility.Collapsed;
    }

    private static SolidColorBrush ReadableBrush(string? foregroundValue, string? backgroundValue)
    {
        var foreground = Windows.ColorPickerWindow.TryParse(foregroundValue ?? string.Empty, out var parsedForeground)
            ? parsedForeground
            : Colors.White;
        var background = Windows.ColorPickerWindow.TryParse(backgroundValue ?? string.Empty, out var parsedBackground)
            ? parsedBackground
            : Colors.Black;
        if (ContrastRatio(foreground, background) >= 3.0)
            return new SolidColorBrush(foreground);

        var target = ContrastRatio(Colors.White, background) >= ContrastRatio(Colors.Black, background)
            ? Colors.White
            : Colors.Black;
        for (var step = 1; step <= 20; step++)
        {
            var t = step / 20.0;
            var blended = Color.FromRgb(
                (byte)Math.Round(foreground.R + (target.R - foreground.R) * t),
                (byte)Math.Round(foreground.G + (target.G - foreground.G) * t),
                (byte)Math.Round(foreground.B + (target.B - foreground.B) * t));
            if (ContrastRatio(blended, background) >= 3.0) return new SolidColorBrush(blended);
        }
        return new SolidColorBrush(target);
    }

    private static double ContrastRatio(Color first, Color second)
    {
        var lighter = Math.Max(RelativeLuminance(first), RelativeLuminance(second));
        var darker = Math.Min(RelativeLuminance(first), RelativeLuminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(Color color)
    {
        static double Channel(byte value)
        {
            var scaled = value / 255.0;
            return scaled <= 0.03928 ? scaled / 12.92 : Math.Pow((scaled + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    private void RebuildSurface()
    {
        // PerMonitorV2 환경에서는 DIP가 아닌 실제 물리 픽셀로 버퍼를 만들어야 글자와 선이 흐려지지 않는다.
        var scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        _dpiScale = scale;
        var width = Math.Max(1, (int)Math.Ceiling(ActualWidth * scale));
        var height = Math.Max(1, (int)Math.Ceiling(ActualHeight * scale));
        if (_bitmap is not null && width == _pixelWidth && height == _pixelHeight) return;

        ReleaseSurface();
        _pixelWidth = width;
        _pixelHeight = height;
        _bitmap = new WriteableBitmap(width, height,
            (int)Math.Round(96 * scale), (int)Math.Round(96 * scale), PixelFormats.Pbgra32, null);
        FrameImage.Source = _bitmap;
        _lastFrame = 0;
        _engine.Reset();
    }

    private void ReleaseSurface()
    {
        FrameImage.Source = null;
        _bitmap = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        // UserControl에는 DpiChanged가 없으므로 배율 변경을 매 프레임 확인한다.
        if (Math.Abs(VisualTreeHelper.GetDpi(this).PixelsPerDip - _dpiScale) > 0.001)
        {
            _pixelWidth = 0;
            RebuildSurface();
        }
        if (_bitmap is null) return;
        var minimumInterval = 1000.0 / Math.Clamp(_options.MaxFps, 1, 240);
        var now = Environment.TickCount64;
        if (now - _lastFrame < minimumInterval - 1) return;
        _lastFrame = now;

        // WriteableBitmap은 Lock/Unlock 사이에만 back buffer에 쓸 수 있고,
        // Unlock 시점에 dirty 영역이 화면으로 전달된다.
        _bitmap.Lock();
        try
        {
            var info = new SKImageInfo(_pixelWidth, _pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var pixmap = new SKPixmap(info, _bitmap.BackBuffer, _bitmap.BackBufferStride);
            using var surface = SKSurface.Create(pixmap);
            if (surface is null)
            {
                // 생성 실패 시 갱신 신호라도 보내 검은 첫 프레임이 고정되지 않게 한다.
                _bitmap.AddDirtyRect(new System.Windows.Int32Rect(0, 0, _pixelWidth, _pixelHeight));
                return;
            }

            _engine.Render(surface.Canvas, _pixelWidth, _pixelHeight, _options, now);
            surface.Canvas.Flush();
            _bitmap.AddDirtyRect(new System.Windows.Int32Rect(0, 0, _pixelWidth, _pixelHeight));
        }
        finally
        {
            _bitmap.Unlock();
        }
    }
}
