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
    private bool _unloaded;
    private bool _paused;
    private double _dpiScale;
    private static readonly string[] VideoExtensions = [".mp4", ".wmv", ".avi", ".mkv", ".webm"];
    private SaverOptions _options = new();

    public SaverOptions Options
    {
        get => _options;
        set
        {
            _options = value;
            _lastFrame = 0;
            _engine.Reset();
            ConfigureVideoLayer();
        }
    }

    public void Refresh()
    {
        _lastFrame = 0;
        _engine.Reset();
        ConfigureVideoLayer();
    }

    /// <summary>다른 모달 창 뒤에서 렌더 루프와 동영상 재생을 멈춘다.</summary>
    public void Pause()
    {
        _paused = true;
        _timer.Stop();
        if (!_unloaded) VideoPlayer.Pause();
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
            ReleaseSurface();
            _engine.Dispose();
        };
        SizeChanged += (_, _) => RebuildSurface();
        VideoPlayer.MediaOpened += OnMediaOpened;
        VideoPlayer.MediaEnded += OnMediaEnded;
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
