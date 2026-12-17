using ScreenSaverCraft.App.Ai;
using ScreenSaverCraft.App.MediaAi;
using ScreenSaverCraft.App.Options;
using ScreenSaverCraft.Core;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ScreenSaverCraft.App.Windows;

public partial class AiGenerateWindow : Window
{
    private const int StillImageCount = 1;
    private const int MotionFrameCount = 6;
    private const double MotionFrameDelaySeconds = 0.3;
    private const int MediaMaxWidth = 768;
    private const int MediaMaxHeight = 432;

    private readonly IAiProjectGenerator _generator;
    private readonly IMediaGenerationService _mediaService;
    private readonly IGifGenerationService _gifService;
    private readonly AiDirectoryMonitor? _monitor;
    private AiGenerationResult? _result;
    private AiGenerateRequest? _request;
    private AiGenerationResult? _previousResult;
    private AiGenerateRequest? _previousRequest;
    private CancellationTokenSource? _requestCancellation;
    private readonly List<MediaGeneratedAsset> _generatedAssets = [];
    private List<MediaGeneratedAsset>? _previousAssets;
    private string _mediaPrompt = string.Empty;
    private string _mediaMessage = string.Empty;
    private string? _previousMediaPrompt;
    private string? _previousMediaMessage;

    public AiGenerateWindow() : this(new RotatingAiGenerator())
    {
    }

    internal AiGenerateWindow(
        IAiProjectGenerator generator,
        IMediaGenerationService? mediaService = null,
        IGifGenerationService? gifService = null)
    {
        InitializeComponent();
        _generator = generator;
        _mediaService = mediaService ?? new KeylessImageGenerationService();
        _gifService = gifService ?? new GifGenerationService(_mediaService);
        // 분위기 목록도 프리셋 팔레트의 실제 키에서 가져온다(중복 정의 시 조용한 '자동' 폴백 방지).
        MoodCombo.ItemsSource = PresetProjectGenerator.MoodNames;
        MoodCombo.SelectedIndex = 0;
        _monitor = AiDirectoryMonitor.Current;
        RefreshModelList();
        PromptBox.TextChanged += (_, _) => RefreshModelList();
        MoodCombo.SelectionChanged += (_, _) => RefreshModelList();
        if (_monitor is not null)
        {
            _monitor.Updated += Monitor_Updated;
            // 상태 창에서 차단·해제·설정을 바꾸면 돌아온 생성 창도 바로 사유를 갱신한다.
            _monitor.Catalog.SettingsChanged += Catalog_SettingsChanged;
        }
        // 창을 닫으면 진행 중인 AI 요청을 취소한다.
        // CTS dispose는 요청의 finally에서 해서 취소 도중 토큰을 사용하는 경쟁을 피한다.
        Closed += (_, _) =>
        {
            _requestCancellation?.Cancel();
            // 되돌리기 스냅샷은 적용 대상이 아니므로 항상 정리한다.
            // 현재 자산은 '편집기에 적용'으로 넘어간 경우에만 편집기가 소유한다.
            DeleteAssets(_previousAssets);
            if (DialogResult != true) DeleteAssets(_generatedAssets);
            if (_monitor is not null)
            {
                _monitor.Updated -= Monitor_Updated;
                _monitor.Catalog.SettingsChanged -= Catalog_SettingsChanged;
            }
        };
    }

    private void TextAiSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new TextAiWindow { Owner = this };
        if (dialog.ShowDialog() != true) return;
        AiProviderCatalog.Current?.SetCustomProvider(TextAiSettingsStore.Current.ToProvider());
        RefreshModelList();
    }

    private void Monitor_Updated(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(new Action(RefreshModelList));

    private void Catalog_SettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(new Action(RefreshModelList));

    private void RefreshModelList()
    {
        var providers = _generator.Providers;
        var custom = providers.Where(p => p.Id is "custom" or TextAiSettings.ProviderId).ToList();
        var freeProviders = providers.Where(p => p.Id != "custom" && p.Id != TextAiSettings.ProviderId).ToList();
        ModelListText.Text = custom.Count > 0
            ? "사용자 지정 엔드포인트만 사용합니다: " +
              string.Join(", ", custom.Select(p => $"{p.DisplayName} (모델: {p.Model})")) +
              "\n실패하면 다음 모델이 없어 기본 프리셋으로 대체됩니다."
            : "등록된 무료 모델 " + freeProviders.Count + "개: " +
              string.Join(" → ", freeProviders.Select(p => p.DisplayName)) +
              "\n지금까지 연결 확인됨 " +
              AiStatusTracker.Snapshot(providers).Count(s => s.State == AiModelState.Available && !s.IsStale) +
              "개 · 자동 점검에서 발견한 모델과 종료된 모델은 상태 메뉴에서 확인할 수 있습니다.";

        if (custom.Count > 0)
        {
            var selected = custom[0];
            AssignedModelText.Text =
                $"자동 배정 결과: 사용자 지정 모델 '{selected.DisplayName}' 강제 사용\n" +
                $"모델 ID: {selected.Model}\n역할: {selected.EffectiveProfile.Role} · {selected.EffectiveProfile.Automation}";
        }
        else if (providers.Count == 0)
        {
            AssignedModelText.Text = "자동 배정 가능한 무료 모델이 없습니다. 규칙 프리셋으로 대체됩니다.";
        }
        else
        {
            var request = RequestFromControls();
            var available = providers.Where(p => !AiStatusTracker.ShouldSkipForGeneration(p.Id)).ToArray();
            if (available.Length == 0) available = providers.ToArray();
            var catalog = AiProviderCatalog.Current;
            var statuses = AiStatusTracker.Snapshot(providers).ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
            var ranked = AiProviderRouter.Rank(
                available,
                request,
                id => catalog?.GetHealth(id) ?? AiModelHealth.Empty,
                id => statuses.TryGetValue(id, out var item) ? item : null!);
            var assigned = ranked.FirstOrDefault();
            if (assigned is null)
            {
                AssignedModelText.Text = "자동 배정 가능한 무료 모델이 없습니다.";
            }
            else
            {
                var req = assigned.Requirements;
                var profile = assigned.Provider.EffectiveProfile;
                var templateName = TemplateCatalog.Get(req.Template).Name;
                var preset = TemplatePresetCatalog.Get(req.Template, req.PresetId)
                    ?? TemplatePresetCatalog.Default(req.Template);
                AssignedModelText.Text =
                    $"자동 배정 1순위: {assigned.Provider.DisplayName}\n" +
                    $"역할: {profile.Role} · {profile.Automation} · {profile.Style}\n" +
                    $"선정 이유: {string.Join(", ", assigned.Reasons)}\n" +
                    $"요구 분석(예비): {templateName} · {preset.Name} · {req.Mood} · {string.Join(", ", req.Needs)}\n" +
                    $"실패 시 {Math.Max(0, ranked.Count - 1)}개 모델로 자동 전환";
            }
        }

        // 왜 목록에 없는지, 한도로 잠시 회피 중인지 생성 요청 전에 바로 보여 준다.
        ModelReasonText.Text = AiStatusTracker.DescribeUnavailable(providers);
    }

    private AiGenerateRequest RequestFromControls() => new()
    {
        Prompt = PromptBox?.Text.Trim() ?? string.Empty,
        Mood = MoodCombo?.Text ?? "자동",
        CustomText = CustomTextBox?.Text.Trim() ?? string.Empty,
        UseAi = UseAiCheck?.IsChecked == true
    };

    /// <summary>적용을 누르면 생성된 프로젝트가 여기에 담긴다.</summary>
    public ScreenSaverProject? GeneratedProject => _result?.Project;

    public bool UsedFallback => _result?.UsedFallback ?? false;

    public string GenerationMessage => _result?.Message ?? string.Empty;

    /// <summary>적용을 누르면 새로 만들어진 미디어 자산 이름이 여기에 담긴다.</summary>
    internal IReadOnlyList<MediaGeneratedAsset> GeneratedAssets => _generatedAssets;

    internal string GenerationPrompt => _mediaPrompt;

    /// <summary>편집기가 적용 확인을 취소했을 때 이 창이 가져온 자산을 되돌린다.</summary>
    internal void ReleaseGeneratedAssets()
    {
        DeleteAssets(_generatedAssets);
        DeleteAssets(_previousAssets);
        _generatedAssets.Clear();
        _previousAssets = null;
    }

    private static void DeleteAssets(IEnumerable<MediaGeneratedAsset>? assets)
    {
        if (assets is null) return;
        foreach (var asset in assets)
        {
            try { ProjectStore.DeleteMedia(asset.AssetName); }
            catch { /* 정리 실패는 생성 결과에 영향을 주지 않는다. */ }
        }
    }

    private static string BuildMediaPrompt(AiGenerateRequest request, AiGenerationResult result)
    {
        var parts = new List<string> { request.Prompt.Trim() };
        if (!string.IsNullOrWhiteSpace(request.Mood)) parts.Add(request.Mood.Trim() + " 분위기");
        if (!string.IsNullOrWhiteSpace(result.Description)) parts.Add(result.Description.Trim());
        return string.Join(", ", parts);
    }

    private async Task GenerateMediaAsync(CancellationToken token)
    {
        IProgress<string> progress = new Progress<string>(value =>
        {
            if (!token.IsCancellationRequested)
            {
                StatusText.Text = value;
                BusyOverlay.Message = value;
            }
        });
        try
        {
            MediaGenerationResult mediaResult;
            if (MediaKindCombo.SelectedIndex == 1)
            {
                mediaResult = await _gifService.ComposeAsync(
                    new GifGenerateRequest(GifFrameSource.SingleImageMotion, _mediaPrompt, "auto", "",
                        MotionFrameCount, MotionFrameDelaySeconds, MediaMaxWidth, MediaMaxHeight, 5),
                    progress, token).ConfigureAwait(true);
            }
            else
            {
                mediaResult = await _mediaService.GenerateAsync(
                    new MediaGenerateRequest(MediaKind.Image, _mediaPrompt, "auto", null,
                        StillImageCount, 5), progress, token).ConfigureAwait(true);
            }
            _generatedAssets.AddRange(mediaResult.Assets);
            _mediaMessage = mediaResult.AnySuccess
                ? mediaResult.Message
                : "미디어 생성 건너뜀: " + mediaResult.Message;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 미디어 실패가 텍스트 프로젝트 생성 결과를 지우지 않도록 한다.
            _mediaMessage = "미디어 생성 건너뜀: " + ex.Message;
        }
    }

    private async void Generate_Click(object sender, RoutedEventArgs e)
    {
        var prompt = PromptBox.Text.Trim();
        if (prompt.Length == 0)
        {
            MessageBox.Show("어떤 화면보호기를 만들지 입력해 주세요.", "AI 자동 제작",
                MessageBoxButton.OK, MessageBoxImage.Information);
            PromptBox.Focus();
            return;
        }

        _requestCancellation?.Cancel();
        var requestSource = new CancellationTokenSource();
        _requestCancellation = requestSource;
        var token = requestSource.Token;

        SetBusy(true, "무료 AI 모델에 요청 중입니다. 잠시만 기다려 주세요...");
        // 네트워크가 느릴 때 멈춰 보이지 않도록 요청 중임을 먼저 표시한다.
        ResultPanel.Visibility = Visibility.Visible;
        StatusText.Text = "무료 AI 모델에 요청 중입니다. 잠시만 기다려 주세요...";
        ResultName.Text = "-";
        ResultTemplate.Text = "-";
        ResultDescription.Text = "-";
        ResultOptions.Text = "-";
        ResultChanges.Text = "-";
        ResultSource.Text = "-";
        ResultFailures.Text = "-";
        ResultMedia.Text = "-";
        try
        {
            var request = RequestFromControls();
            _request = request;
            var generated = await _generator.GenerateAsync(request, token).ConfigureAwait(true);
            if (token.IsCancellationRequested) return; // 창이 닫히는 동안 완료된 경우
            // 새 결과가 성공했을 때만 이전 결과를 보관해 실패 후에도 되돌릴 수 있게 한다.
            if (_result is not null)
            {
                var staleAssets = _previousAssets;
                _previousResult = _result;
                _previousRequest = _request;
                _previousAssets = [.. _generatedAssets];
                _previousMediaPrompt = _mediaPrompt;
                _previousMediaMessage = _mediaMessage;
                // 되돌리기는 한 단계만 지원하므로 더 오래된 스냅샷은 여기서 정리한다.
                DeleteAssets(staleAssets);
            }
            _result = generated;
            _generatedAssets.Clear();
            _mediaPrompt = BuildMediaPrompt(request, generated);
            _mediaMessage = string.Empty;
            if (AttachMediaCheck.IsChecked == true)
                await GenerateMediaAsync(token).ConfigureAwait(true);
            ApplyButton.IsEnabled = true;
            ShowResult();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // 창을 닫아 요청을 취소한 경우에는 UI를 갱신하지 않는다.
            return;
        }
        catch (Exception ex)
        {
            if (token.IsCancellationRequested) return;
            _result = null;
            DeleteAssets(_generatedAssets);
            _generatedAssets.Clear();
            _mediaMessage = string.Empty;
            ApplyButton.IsEnabled = false;
            ResultPanel.Visibility = Visibility.Visible;
            StatusText.Text = ex is AiServiceException serviceError
                ? $"생성에 실패했습니다: {serviceError.Message}"
                : "생성에 실패했습니다. 잠시 후 다시 시도해 주세요.";
            ResultName.Text = "-";
            ResultTemplate.Text = "-";
            ResultDescription.Text = "-";
            ResultOptions.Text = "-";
            ResultChanges.Text = "-";
            ResultSource.Text = "-";
            ResultFailures.Text = "-";
            ResultMedia.Text = "-";
            UndoButton.IsEnabled = _previousResult is not null;
        }
        finally
        {
            requestSource.Dispose();
            if (ReferenceEquals(_requestCancellation, requestSource))
            {
                _requestCancellation = null;
                if (!token.IsCancellationRequested) SetBusy(false);
            }
        }
    }

    private void ShowResult()
    {
        if (_result is null) return;
        // AI가 만든 텍스트 옵션은 건드리지 않고, 표시용 사본에만 생성 미디어를 연결한다.
        var options = _result.Project.Options.Clone();
        var displayTemplate = options.Template;
        var mediaApplied = false;
        if (_generatedAssets.Count > 0)
        {
            var applied = MediaProjectApplier.Apply(options, _generatedAssets, _mediaPrompt);
            if (applied.AddedCount > 0)
            {
                displayTemplate = applied.Template;
                mediaApplied = true;
            }
        }
        ResultPanel.Visibility = Visibility.Visible;
        // 표시된 뒤 한 번만 렌더 구성을 갱신한다. Collapsed 상태에서는 실제 크기가 0이라 비트맵이 1×1이 된다.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                ResultPreview.Options = options;
                ResultPreview.Refresh();
            }
            catch
            {
                // 미리보기 실패가 생성 결과 전체를 막지 않도록 한다.
                ResultPreview.Visibility = Visibility.Collapsed;
            }
        }), DispatcherPriority.Render);

        StatusText.Text = _result.Message;
        ResultSource.Text = _result.Source == GenerationSource.Preset
            ? "출처: 규칙 프리셋 (네트워크 응답 없음)"
            : $"출처: AI 응답 ({_result.Provider ?? "무료 모델"})";
        ResultFailures.Text = FormatFailures(_result.Failures);
        ResultMedia.Text = _generatedAssets.Count > 0
            ? $"첨부 미디어 {_generatedAssets.Count}개: {_mediaMessage}"
            : (_mediaMessage.Length > 0 ? _mediaMessage : "미디어 첨부 없음");
        ResultName.Text = _result.Project.Name;
        ResultTemplate.Text = TemplateCatalog.Get(displayTemplate).Name;
        // 규칙 프리셋은 AI 응답이 아니므로 AI가 설명한 것처럼 표시하지 않는다.
        var explanation = _result.Explanation
            ?? (_request is not null ? AiPromptAnalyzer.Describe(_request, _result.Project) : string.Empty);
        if (_result.Source == GenerationSource.Preset)
        {
            ResultDescription.Text = _result.Description ?? explanation;
        }
        else if (string.IsNullOrWhiteSpace(_result.Description))
        {
            ResultDescription.Text = "계산 근거(AI 설명 없음): " + explanation;
        }
        else
        {
            ResultDescription.Text = _result.Description + "\n계산 근거: " + explanation;
        }
        // 미디어가 템플릿을 바꾼 경우 표시 옵션도 실제 적용본(사본) 기준으로 맞춘다.
        ResultOptions.Text = BuildOptionSummary(options, mediaApplied ? null : _result.Changes);
        ResultChanges.Text = AiProjectValidator.DescribeChanges(_result.Changes);
        UndoButton.IsEnabled = _previousResult is not null;
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_previousResult is null) return;
        DeleteAssets(_generatedAssets);
        _generatedAssets.Clear();
        _generatedAssets.AddRange(_previousAssets ?? []);
        _mediaPrompt = _previousMediaPrompt ?? string.Empty;
        _mediaMessage = _previousMediaMessage ?? string.Empty;
        _result = _previousResult;
        _request = _previousRequest;
        _previousResult = null;
        _previousRequest = null;
        _previousAssets = null;
        _previousMediaPrompt = null;
        _previousMediaMessage = null;
        ApplyButton.IsEnabled = true;
        ShowResult();
    }

    private static string FormatFailures(IReadOnlyList<AiFailureEvent>? failures)
    {
        if (failures is null || failures.Count == 0) return "자동 전환 기록 없음";
        var shown = failures.Take(4).Select((failure, index) =>
            $"{index + 1}. {failure.Provider} — {failure.Detail}");
        var text = string.Join(" → ", shown);
        return failures.Count > 4 ? $"자동 전환: {text} 외 {failures.Count - 4}건" : "자동 전환: " + text;
    }

    private static string BuildOptionSummary(SaverOptions options, IReadOnlyList<OptionChange>? changes)
    {
        var order = new[]
        {
            OptionChangeStatus.Accepted, OptionChangeStatus.Adjusted, OptionChangeStatus.Normalized,
            OptionChangeStatus.UserOverridden, OptionChangeStatus.Rejected, OptionChangeStatus.Blocked
        };
        if (changes is { Count: > 0 })
        {
            var lines = new List<string>();
            foreach (var status in order)
            {
                var items = changes.Where(c => c.Status == status).ToList();
                if (items.Count == 0) continue;
                var shown = items.Take(4).Select(change =>
                {
                    var raw = status == OptionChangeStatus.Blocked ? "AI 응답에 포함됨" : change.Raw;
                    return $"{change.Label}: {raw} → {change.Final}";
                });
                var extra = items.Count > 4 ? $" 외 {items.Count - 4}건" : string.Empty;
                lines.Add($"[{items[0].StatusText}] {string.Join(" / ", shown)}{extra}");
            }
            return string.Join("\n", lines);
        }

        // 변경 기록이 없는 프리셋/외부 프로젝트는 편집기와 같은 기준(스키마 보정 적용)으로 차이를 계산한다.
        var defaults = ScreenSaverProject.CreateDefault(options.Template).Options;
        AiProjectValidator.NormalizeOptions(defaults, options.Template);
        var diff = new List<string>();
        foreach (var field in OptionSchema.For(options.Template))
        {
            if (field.Key is "LockOnExit" or "MediaFiles" || field.Type == FieldType.MediaList) continue;
            var property = typeof(SaverOptions).GetProperty(field.Key);
            if (property is null) continue;
            var current = property.GetValue(options);
            if (Equals(current, property.GetValue(defaults))) continue;
            var text = current is bool flag ? (flag ? "예" : "아니오") : current?.ToString() ?? "-";
            diff.Add($"{field.Label}: {text}");
        }
        return diff.Count == 0 ? "기본 옵션" : string.Join("\n", diff);
    }

    private void SetBusy(bool busy, string? message = null)
    {
        GenerateButton.IsEnabled = !busy;
        ApplyButton.IsEnabled = !busy && _result is not null;
        BusyOverlay.SetBusy(busy, message);
        Cursor = busy ? System.Windows.Input.Cursors.Wait : System.Windows.Input.Cursors.Arrow;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_result is null) return;
        DialogResult = true;
        Close();
    }

    private void ModelStatus_Click(object sender, RoutedEventArgs e)
    {
        new AiStatusWindow { Owner = this }.ShowDialog();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
