using Microsoft.Win32;
using ScreenSaverCraft.App.MediaAi;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ScreenSaverCraft.App.Windows;

/// <summary>등록된 키로 이미지/영상/GIF를 생성하고 결과 자산을 편집기에 넘기는 창.</summary>
public partial class MediaGenerateWindow : Window
{
    private readonly ApiKeyStore _store = new();
    private readonly IMediaGenerationService _service;
    private readonly IGifGenerationService _gifService;
    private readonly List<string> _photoPaths = [];
    private MediaGenerationResult? _result;
    private CancellationTokenSource? _requestCancellation;

    public MediaGenerateWindow() : this(new MediaGenerationService())
    {
    }

    internal MediaGenerateWindow(IMediaGenerationService service, IGifGenerationService? gifService = null)
    {
        InitializeComponent();
        _service = service;
        _gifService = gifService ?? new GifGenerationService(service, new WpfVideoFrameExtractor());
        Closed += (_, _) => _requestCancellation?.Cancel();
        // 초기 선택 이벤트가 InitializeComponent 중에 필드를 건드리지 않도록 등록을 뒤로 미룬다.
        KindCombo.SelectionChanged += Kind_SelectionChanged;
        GifSourceCombo.SelectionChanged += GifSource_SelectionChanged;
        RefreshKeys();
    }

    /// <summary>적용 버튼을 누르면 새로 만들어진 프로젝트 자산 이름이 여기에 담긴다.</summary>
    public IReadOnlyList<string> GeneratedAssetNames =>
        _result?.Assets.Select(asset => asset.AssetName).ToList() ?? [];

    internal IReadOnlyList<MediaGeneratedAsset> GeneratedAssets =>
        _result?.Assets ?? [];

    public string GenerationMessage => _result?.Message ?? string.Empty;

    /// <summary>생성 결과에 담긴 프롬프트를 전환·재생 옵션 추천에 다시 사용한다.</summary>
    public string GenerationPrompt => _result?.Assets.FirstOrDefault()?.Prompt ?? string.Empty;

    private void RefreshKeys(string? selectedId = null)
    {
        var previous = selectedId ?? (KeyCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        var items = new List<ComboBoxItem>
        {
            new() { Content = "자동 (모든 키)", Tag = null }
        };
        foreach (var entry in _store.Load(out var warning))
        {
            items.Add(new ComboBoxItem
            {
                Content = $"{entry.DisplayName} ({entry.MaskedKey})",
                Tag = entry.Id
            });
            if (!string.IsNullOrWhiteSpace(warning)) StatusText.Text = warning;
        }
        KeyCombo.ItemsSource = items;
        KeyCombo.SelectedIndex = previous is null
            ? 0
            : Math.Max(0, items.FindIndex(item => Equals(item.Tag, previous)));
    }

    private int SelectedKindIndex => KindCombo.SelectedIndex;
    private bool IsGif => SelectedKindIndex == 2;
    private MediaKind SelectedKind => SelectedKindIndex == 1 ? MediaKind.Video : MediaKind.Image;

    private void Kind_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var video = SelectedKindIndex == 1;
        var gif = IsGif;
        ImageOptions.Visibility = video || gif ? Visibility.Collapsed : Visibility.Visible;
        VideoOptions.Visibility = video ? Visibility.Visible : Visibility.Collapsed;
        GifOptions.Visibility = gif ? Visibility.Visible : Visibility.Collapsed;
        if (!string.IsNullOrWhiteSpace(StatusText.Text) && _result is null)
            StatusText.Text = gif
                ? "GIF는 프레임을 순서대로 합쳐 애니메이션으로 만듭니다."
                : video
                    ? "영상은 키당 1개를 생성합니다. 길이는 제공자에 따라 조정될 수 있습니다."
                    : "이미지는 선택한 개수만큼 순서대로 생성합니다.";
    }

    private void GifSource_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        PhotoRow.Visibility = GifSourceCombo.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Generate_Click(object sender, RoutedEventArgs e)
    {
        var prompt = PromptBox.Text.Trim();
        var gifPhotos = IsGif && GifSourceCombo.SelectedIndex == 2;
        if (prompt.Length == 0 && !gifPhotos)
        {
            MessageBox.Show("어떤 미디어를 만들지 입력해 주세요.", "AI 미디어 생성",
                MessageBoxButton.OK, MessageBoxImage.Information);
            PromptBox.Focus();
            return;
        }
        if (gifPhotos && _photoPaths.Count < GifLimits.MinFrames)
        {
            MessageBox.Show($"GIF 프레임용 사진을 {GifLimits.MinFrames}장 이상 선택해 주세요.", "AI 미디어 생성",
                MessageBoxButton.OK, MessageBoxImage.Information);
            PickPhotosButton.Focus();
            return;
        }

        _requestCancellation?.Cancel();
        var source = new CancellationTokenSource();
        _requestCancellation = source;
        var token = source.Token;
        var progress = new Progress<string>(text =>
        {
            StatusText.Text = text;
            BusyOverlay.Message = text;
        });

        _result = null;
        ApplyButton.IsEnabled = false;
        ResultList.ItemsSource = null;
        AttemptsText.Text = "-";
        SetBusy(true, IsGif ? "GIF 프레임을 준비합니다..." : "등록된 키에 요청 중입니다. 잠시만 기다려 주세요...");
        StatusText.Text = IsGif ? "GIF 프레임을 준비합니다..." : "등록된 키에 요청 중입니다. 잠시만 기다려 주세요...";
        try
        {
            var selectedId = (KeyCombo.SelectedItem as ComboBoxItem)?.Tag as string;
            var provider = string.IsNullOrEmpty(selectedId) ? "auto" : selectedId;
            if (IsGif)
            {
                int.TryParse((GifFrameCombo.SelectedItem as ComboBoxItem)?.Content?.ToString(), out var frames);
                double.TryParse(GifDelayBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var delay);
                int.TryParse(GifVideoDurationBox.Text, out var videoDuration);
                var (maxWidth, maxHeight) = ParseGifSize();
                var request = new GifGenerateRequest(
                    (GifFrameSource)Math.Max(0, GifSourceCombo.SelectedIndex),
                    gifPhotos ? "사진으로 만든 애니메이션" : prompt,
                    provider,
                    ModelBox.Text.Trim(),
                    frames > 0 ? frames : 3,
                    delay > 0 ? delay : 0.2,
                    maxWidth,
                    maxHeight,
                    videoDuration > 0 ? videoDuration : 5,
                    gifPhotos ? _photoPaths : null);
                _result = await _gifService.ComposeAsync(request, progress, token).ConfigureAwait(true);
            }
            else
            {
                int.TryParse(DurationBox.Text, out var duration);
                var request = new MediaGenerateRequest(
                    SelectedKind,
                    prompt,
                    provider,
                    ModelBox.Text.Trim(),
                    CountCombo.SelectedIndex + 1,
                    duration > 0 ? duration : 5);
                _result = await _service.GenerateAsync(request, progress, token).ConfigureAwait(true);
            }
            if (token.IsCancellationRequested) return;
            StatusText.Text = _result.Message;
            AttemptsText.Text = FormatAttempts(_result);
            ResultList.ItemsSource = _result.Assets;
            ApplyButton.IsEnabled = _result.AnySuccess;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // 창을 닫아 요청을 취소한 경우에는 UI를 갱신하지 않는다.
        }
        catch (Exception ex)
        {
            if (token.IsCancellationRequested) return;
            StatusText.Text = "생성에 실패했습니다: " + ex.Message;
            AttemptsText.Text = "-";
            ResultList.ItemsSource = null;
        }
        finally
        {
            source.Dispose();
            if (ReferenceEquals(_requestCancellation, source)) _requestCancellation = null;
            if (!token.IsCancellationRequested) SetBusy(false);
        }
    }

    private (int Width, int Height) ParseGifSize()
    {
        var text = (GifSizeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "480 x 360";
        var parts = text.Split('x', StringSplitOptions.TrimEntries);
        return parts.Length == 2 &&
               int.TryParse(parts[0], out var width) &&
               int.TryParse(parts[1], out var height)
            ? (width, height)
            : (480, 360);
    }

    private void PickPhotos_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "GIF 프레임용 사진 선택",
            Multiselect = true,
            Filter = "이미지 파일|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif|모든 파일|*.*"
        };
        if (dialog.ShowDialog() != true) return;
        _photoPaths.Clear();
        _photoPaths.AddRange(dialog.FileNames);
        PhotoStatusText.Text = $"{_photoPaths.Count}장 선택: " +
            string.Join(", ", _photoPaths.Take(2).Select(Path.GetFileName)) +
            (_photoPaths.Count > 2 ? " ..." : string.Empty);
    }

    private static string FormatAttempts(MediaGenerationResult result)
    {
        if (result.Attempts.Count == 0) return "자동 전환 기록 없음";
        var shown = result.Attempts.Take(6).Select(attempt =>
            $"{attempt.Provider} {(attempt.Ok ? "성공" : "실패")}: {attempt.Message}");
        var text = string.Join("\n", shown);
        return result.Attempts.Count > 6 ? $"{text}\n외 {result.Attempts.Count - 6}건" : text;
    }

    private void Keys_Click(object sender, RoutedEventArgs e)
    {
        new ApiKeysWindow { Owner = this }.ShowDialog();
        RefreshKeys();
    }

    private void SetBusy(bool busy, string? message = null)
    {
        GenerateButton.IsEnabled = !busy;
        KeysButton.IsEnabled = !busy;
        PickPhotosButton.IsEnabled = !busy;
        ApplyButton.IsEnabled = !busy && _result?.AnySuccess == true;
        BusyOverlay.SetBusy(busy, message);
        Cursor = busy ? System.Windows.Input.Cursors.Wait : System.Windows.Input.Cursors.Arrow;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_result?.AnySuccess != true) return;
        DialogResult = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
