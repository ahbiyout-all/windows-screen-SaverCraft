using ScreenSaverCraft.App.MediaAi;
using ScreenSaverCraft.App.Options;
using ScreenSaverCraft.App.Rendering;
using ScreenSaverCraft.App.Resources;
using ScreenSaverCraft.Core;
using Microsoft.Win32;
using ScreenSaverCraft.App.Update;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using SkiaSharp;

namespace ScreenSaverCraft.App.Windows;

public partial class EditorWindow : Window
{
    // 실제 허용 범위(60~86400초) 안에서 자주 쓰는 값만 목록으로 제공하고 나머지는 직접 입력한다.
    private static readonly int[] IdlePresets = [60, 120, 180, 300, 600, 900, 1200, 1800, 3600, 7200, 14400, 86400];

    private ScreenSaverProject _project = ScreenSaverProject.CreateDefault();
    private string? _currentFilePath;
    private string? _exportedPath;
    private bool _dirty;
    private bool _loading = true;
    private bool _idleUpdating;
    private bool _idleInvalid;
    private bool _monitorUpdating;
    // 선택한 모니터의 개별 설정을 편집할 때 공통 설정(Options)은 _commonOptions에 보관한다.
    private string? _activeMonitorKey;
    private SaverOptions _commonOptions;
    private DispatcherTimer? _autoSaveTimer;
    private static readonly HttpClient UpdateClient = new() { Timeout = TimeSpan.FromSeconds(30) };
    private UpdateInfo? _availableUpdate;
    private bool _updateBusy;
    private bool _updating;

    public EditorWindow()
    {
        InitializeComponent();
        TemplateList.ItemsSource = TemplateCatalog.Items;
        IdleBox.ItemsSource = IdlePresets;
        _commonOptions = _project.Options;
        RebuildMonitorCombo(null);
        PreviewView.Options = _project.Options;
        OptionsPane.SetOptions(_project.Options);
        // 배경 음악 볼륨·파일·반복 변경은 렌더를 리셋하지 않고 오디오 설정만 즉시 반영한다.
        OptionsPane.OptionsChanged += () =>
        {
            MarkProjectChanged();
            PreviewView.RefreshBackgroundMusic();
        };
        // 미디어 목록은 OptionsPanel이 직접 수정하므로 변경 시 프리뷰에 소스 재설정을 알린다.
        OptionsPane.MediaChanged += () => PreviewView.Refresh();
        TemplateList.SelectedIndex = 0;
        NameBox.Text = _project.Name;
        SetIdleText(_project.IdleSeconds);
        // 언어 콤보 초기화
        var currentCulture = CultureInfo.CurrentUICulture.Name;
        foreach (ComboBoxItem item in LanguageCombo.Items)
        {
            if (item.Tag as string == currentCulture)
            {
                LanguageCombo.SelectedItem = item;
                break;
            }
        }
        _loading = false;
        UpdateStatus();
        Closing += EditorWindow_Closing;
        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _autoSaveTimer.Tick += (_, _) => AutoSaveDraft();
        _autoSaveTimer.Start();
        Loaded += (_, _) => TryRecoverDraft();
        AppVersionText.Text = "v" + UpdateService.FormatVersion(UpdateService.CurrentVersion());
        Loaded += async (_, _) => await AutoCheckForUpdatesAsync();
    }

    /// <summary>자동 저장된 초안이 있으면 상태 표시줄에 복구 항목을 보여 준다(자동화를 막지 않도록 모달 없음).</summary>
    private void TryRecoverDraft()
    {
        var when = DraftStore.LastWriteTime();
        if (when is null || DraftStore.Load() is null)
        {
            DraftText.Visibility = Visibility.Collapsed;
            return;
        }
        DraftText.Text = L("Editor.DraftReady", when.Value);
        DraftText.ToolTip = L("Editor.DraftTooltip");
        DraftText.Visibility = Visibility.Visible;
    }

    private void DraftText_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        var draft = DraftStore.Load();
        if (draft is null)
        {
            DraftText.Visibility = Visibility.Collapsed;
            return;
        }
        if (MessageBox.Show(L("Editor.DraftConfirm"),
                "AhBiYout Screen SaverCraft", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            DraftStore.Clear();
            DraftText.Visibility = Visibility.Collapsed;
            return;
        }
        LoadProjectIntoEditor(draft, null, L("Editor.DraftRecovered"), dirty: true);
        DraftText.Visibility = Visibility.Collapsed;
    }

    /// <summary>편집 중인 프로젝트를 주기적으로 초안에 남긴다. 실패해도 편집을 막지 않는다.</summary>
    private void AutoSaveDraft()
    {
        if (!_dirty) return;
        try
        {
            WithCommittedProject(project =>
            {
                project.CaptureCurrentTemplateOptions();
                DraftStore.Save(project);
            });
        }
        catch
        {
            // 자동 저장 실패는 다음 주기에 다시 시도한다.
        }
    }

    private void LoadProjectIntoEditor(ScreenSaverProject project, string? path, string status, bool dirty)
    {
        _project = project;
        ResetActiveMonitor();
        _currentFilePath = path;
        _exportedPath = null;
        var index = TemplateCatalog.Items.ToList().FindIndex(item => item.Id == _project.Options.Template);
        _loading = true;
        try
        {
            NameBox.Text = _project.Name;
            SetIdleText(_project.IdleSeconds);
            TemplateList.SelectedIndex = index;
            OptionsPane.SetOptions(_project.Options);
            PreviewView.Options = _project.Options;
        }
        finally
        {
            _loading = false;
        }
        PreviewView.Refresh();
        _dirty = dirty;
        UpdateStatus(status);
    }

    private void EditorWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_updating)
        {
            _autoSaveTimer?.Stop();
            return;
        }
        if (!ConfirmDiscard(L("Editor.ConfirmExit")))
        {
            e.Cancel = true;
            return;
        }
        _autoSaveTimer?.Stop();
        DraftStore.Clear();
        Application.Current.Shutdown();
    }

    /// <summary>
    /// WPF 기본 툴바 오버플로 단추와 팝업 배경은 밝은 회색이라 다크 테마에서 혼자 도드라진다.
    /// 툴바 템플릿이 만들어진 뒤 단추 스타일과 팝업 배경을 테마 색으로 바꾼다.
    /// </summary>
    private void MainToolBar_Loaded(object sender, RoutedEventArgs e)
    {
        MainToolBar.ApplyTemplate();
        if (MainToolBar.Template.FindName("OverflowButton", MainToolBar) is ToggleButton overflow)
        {
            overflow.Style = (Style)FindResource("ThemedToolBarOverflowButtonStyle");
        }
        if (MainToolBar.Template.FindName("OverflowPopup", MainToolBar) is Popup popup)
        {
            ThemeOverflowPopup(popup);
            // 팝업 내용은 처음 열 때 실제 비주얼 트리가 만들어진다. 열릴 때 한 번 더 맞춘다.
            popup.Opened += (_, _) => ThemeOverflowPopup(popup);
        }
    }

    private void ThemeOverflowPopup(Popup popup)
    {
        if (popup.Child is Decorator { Child: Border border })
        {
            border.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            border.BorderThickness = new Thickness(1);
        }
    }

    /// <summary>하단 푸터의 블로그·소속사·GitHub 링크를 기본 브라우저로 연다.</summary>
    private void Footer_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.BrowserError", ex.Message), "AhBiYout Screen SaverCraft",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        e.Handled = true;
    }

    /// <summary>저장하지 않은 변경을 버리는 작업 전에 공통으로 확인한다.</summary>
    private bool ConfirmDiscard(string action)
    {
        if (!_dirty) return true;
        return MessageBox.Show(L("Editor.UnsavedChanges", action), "AhBiYout Screen SaverCraft",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    private static string L(string key, params object[] args)
    {
        var text = LocalizationManager.GetString(key);
        return args.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, args);
    }

    /// <summary>프로젝트가 바뀌면 이전에 내보낸 .scr은 더 이상 현재 설정과 일치하지 않는다.</summary>
    private void MarkProjectChanged()
    {
        CommitActiveOptions();
        _dirty = true;
        _exportedPath = null;
        // 렌더 엔진이 옵션 시그니처를 직접 감지하므로 매 입력마다 리셋하지 않는다.
        // 리셋은 프로젝트를 통째로 바꾸는 적용 지점에서 한 번만 수행한다.
    }

    /// <summary>현재 편집 중인 옵션을 선택한 모니터의 개별 설정으로 반영한다.</summary>
    private void CommitActiveOptions()
    {
        if (_activeMonitorKey is null) return;
        var clone = _project.Options.Clone();
        clone.LockOnExit = _commonOptions.LockOnExit;
        clone.MaxFps = _commonOptions.MaxFps;
        _project.SetMonitorOptions(_activeMonitorKey, clone);
    }

    /// <summary>저장·내보내기·테스트 직전에 편집 중인 모니터 설정을 확정하고 공통 설정이 담긴 프로젝트로 작업한다.</summary>
    private T WithCommittedProject<T>(Func<ScreenSaverProject, T> action)
    {
        CommitActiveOptions();
        if (_activeMonitorKey is null) return action(_project);
        var active = _project.Options;
        _project.Options = _commonOptions;
        try { return action(_project); }
        finally { _project.Options = active; }
    }

    private void WithCommittedProject(Action<ScreenSaverProject> action) =>
        WithCommittedProject(project => { action(project); return 0; });

    private void RebuildMonitorCombo(string? selectedKey)
    {
        _monitorUpdating = true;
        try
        {
            MonitorCombo.Items.Clear();
            MonitorCombo.Items.Add(new ComboBoxItem
            {
                Content = LocalizationManager.GetString("MonitorCommon"),
                Tag = null
            });
            var index = 0;
            foreach (var monitor in DisplayMonitors.Current())
            {
                var customized = _project.HasMonitorOptions(monitor.Key);
                var displayName = string.Format(CultureInfo.CurrentCulture,
                    LocalizationManager.GetString("MonitorItem"), index + 1) +
                    $" ({monitor.Label})" +
                    (monitor.IsPrimary ? " · " + LocalizationManager.GetString("MonitorPrimary") : string.Empty);
                MonitorCombo.Items.Add(new ComboBoxItem
                {
                    Content = customized ? displayName + " ★" : displayName,
                    Tag = monitor.Key
                });
                index++;
            }
            var selectedIndex = 0;
            if (selectedKey is not null)
            {
                for (var i = 1; i < MonitorCombo.Items.Count; i++)
                {
                    if (string.Equals((MonitorCombo.Items[i] as ComboBoxItem)?.Tag as string,
                            selectedKey, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = i;
                        break;
                    }
                }
            }
            MonitorCombo.SelectedIndex = selectedIndex;
        }
        finally { _monitorUpdating = false; }
    }

    private void ResetActiveMonitor()
    {
        _activeMonitorKey = null;
        _commonOptions = _project.Options;
        RebuildMonitorCombo(null);
    }

    private void ApplyActiveOptionsToEditor()
    {
        _loading = true;
        try
        {
            var index = TemplateCatalog.Items.ToList().FindIndex(t => t.Id == _project.Options.Template);
            if (index >= 0) TemplateList.SelectedIndex = index;
            OptionsPane.SetOptions(_project.Options);
            PreviewView.Options = _project.Options;
        }
        finally { _loading = false; }
        PreviewView.Refresh();
    }

    private void Monitor_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _monitorUpdating) return;
        CommitActiveOptions();
        var key = (MonitorCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        if (string.IsNullOrEmpty(key))
        {
            if (_activeMonitorKey is null) { RebuildMonitorCombo(null); return; }
            _activeMonitorKey = null;
            _project.Options = _commonOptions;
        }
        else
        {
            if (string.Equals(_activeMonitorKey, key, StringComparison.OrdinalIgnoreCase))
            {
                RebuildMonitorCombo(key);
                return;
            }
            if (_activeMonitorKey is null) _commonOptions = _project.Options;
            _activeMonitorKey = key;
            _project.Options = _project.GetMonitorOptions(key);
        }
        ApplyActiveOptionsToEditor();
        RebuildMonitorCombo(_activeMonitorKey);
        UpdateStatus(_activeMonitorKey is null
            ? L("Editor.MonitorCommonHint")
            : L("Editor.MonitorSpecificHint", key ?? string.Empty));
    }

    private void MonitorReset_Click(object sender, RoutedEventArgs e)
    {
        if (_activeMonitorKey is null)
        {
            UpdateStatus(L("Editor.StatusMonitorCommon"));
            return;
        }
        _project.RemoveMonitorOptions(_activeMonitorKey);
        _activeMonitorKey = null;
        _project.Options = _commonOptions;
        ApplyActiveOptionsToEditor();
        RebuildMonitorCombo(null);
        MarkProjectChanged();
        UpdateStatus(L("Editor.StatusMonitorReset"));
    }

    private void SetIdleText(int seconds)
    {
        _idleUpdating = true;
        IdleBox.Text = seconds.ToString(CultureInfo.InvariantCulture);
        _idleUpdating = false;
        _idleInvalid = false;
    }

    private bool EnsureIdleValid()
    {
        if (!_idleInvalid) return true;
        MessageBox.Show(L("Editor.IdleValidation"),
            "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
        SetIdleText(_project.IdleSeconds);
        return false;
    }

    private void Template_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TemplateList.SelectedItem is not TemplateInfo info) return;
        // 이전 템플릿 값은 스냅샷으로 저장하고, 대상 템플릿의 저장본(없으면 기본값)을 적용한다.
        // 모니터 개별 설정을 편집 중이라면 공통 설정의 템플릿 스냅샷을 바탕으로 가져온 뒤
        // 그 결과만 해당 모니터의 개별 설정에 저장해 공통 스냅샷을 오염시키지 않는다.
        if (_activeMonitorKey is null)
        {
            if (!_project.ApplyTemplateOptions(info.Id)) return;
        }
        else
        {
            var active = _project.Options;
            SaverOptions applied;
            _project.Options = _commonOptions;
            try
            {
                if (!_project.ApplyTemplateOptions(info.Id)) return;
                applied = _project.Options.Clone();
            }
            finally { _project.Options = active; }
            _project.Options = applied;
            CommitActiveOptions();
        }
        OptionsPane.SetOptions(_project.Options);
        PreviewView.Options = _project.Options;
        PreviewView.Refresh();
        MarkProjectChanged();
    }

    private void Randomize_Click(object sender, RoutedEventArgs e)
    {
        var changed = OptionsPane.RandomizeOptions();
        UpdateStatus(changed == 0
            ? L("Editor.RandomizeNone")
            : L("Editor.Randomized", changed));
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        var changed = OptionsPane.ResetDefaultOptions();
        UpdateStatus(changed == 0
            ? L("Editor.DefaultsAlready")
            : L("Editor.DefaultsRestored", changed));
    }

    private void Name_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        _project.Name = NameBox.Text;
        MarkProjectChanged();
    }

    /// <summary>ComboBox에서 항목을 고르거나 직접 입력한 값을 프로젝트에 반영한다.</summary>
    private bool TryApplyIdle()
    {
        if (int.TryParse(IdleBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) &&
            seconds is >= 60 and <= 86400)
        {
            if (_project.IdleSeconds != seconds)
            {
                _project.IdleSeconds = seconds;
                MarkProjectChanged();
            }
            _idleInvalid = false;
            return true;
        }
        _idleInvalid = true;
        return false;
    }

    private void Idle_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _idleUpdating) return;
        TryApplyIdle();
    }

    private void Idle_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        TryApplyIdle();
        EnsureIdleValid();
    }

    private void Language_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var selected = LanguageCombo.SelectedItem as ComboBoxItem;
        var tag = selected?.Tag as string;
        if (string.IsNullOrWhiteSpace(tag)) return;
        ApplyLanguage(tag);
    }

    private void Language_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var selected = LanguageCombo.SelectedItem as ComboBoxItem;
        var tag = selected?.Tag as string;
        if (string.IsNullOrWhiteSpace(tag)) return;
        ApplyLanguage(tag);
    }

    private void ApplyLanguage(string cultureName)
    {
        try
        {
            LocalizationManager.CurrentCulture = new CultureInfo(cultureName);
            AppLanguageStore.SaveId(cultureName);
            RebuildMonitorCombo(_activeMonitorKey);
            UpdateStatus(L("Editor.LanguageChanged", cultureName));
        }
        catch { /* 언어 변경 실패는 무시한다. */ }
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard(L("Editor.ConfirmNewProject"))) return;
        DraftStore.Clear();
        _project = ScreenSaverProject.CreateDefault();
        ResetActiveMonitor();
        _currentFilePath = null;
        _exportedPath = null;
        NameBox.Text = _project.Name;
        SetIdleText(_project.IdleSeconds);
        TemplateList.SelectedIndex = 0;
        OptionsPane.SetOptions(_project.Options);
        PreviewView.Options = _project.Options;
        _dirty = false;
        UpdateStatus(L("Editor.ProjectCreated"));
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = L("Editor.ProjectFilter", ProjectStore.FileExtension)
        };
        if (dialog.ShowDialog() != true) return;
        if (!ConfirmDiscard(L("Editor.ConfirmOpenProject"))) return;
        try
        {
            _project = ProjectStore.Load(dialog.FileName);
            ResetActiveMonitor();
            _currentFilePath = dialog.FileName;
            _exportedPath = null;
            var index = TemplateCatalog.Items.ToList().FindIndex(t => t.Id == _project.Options.Template);
            _loading = true;
            try
            {
                NameBox.Text = _project.Name;
                SetIdleText(_project.IdleSeconds);
                // 목록에 없는 템플릿을 0번으로 바꾸면 열기 즉시 프로젝트가 손상된다.
                TemplateList.SelectedIndex = index;
                OptionsPane.SetOptions(_project.Options);
                PreviewView.Options = _project.Options;
            }
            finally { _loading = false; }
            PreviewView.Refresh();
            _dirty = false;
            DraftStore.Clear();
            UpdateStatus(index < 0
                ? L("Editor.ProjectOpenedUnknownTemplate", Path.GetFileName(dialog.FileName))
                : L("Editor.ProjectOpened", Path.GetFileName(dialog.FileName)));
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.OpenError", ex.Message), L("Editor.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureIdleValid()) return;
        var path = _currentFilePath;
        if (string.IsNullOrEmpty(path))
        {
            var dialog = new SaveFileDialog
            {
                Filter = L("Editor.ProjectSaveFilter", ProjectStore.FileExtension),
                FileName = SafeFileName(_project.Name) + ProjectStore.FileExtension
            };
            if (dialog.ShowDialog() != true) return;
            path = dialog.FileName;
        }
        try
        {
            WithCommittedProject(project => ProjectStore.Save(project, path));
            _currentFilePath = path;
            _dirty = false;
            DraftStore.Clear();
            UpdateStatus(L("Editor.ProjectSavedTo", Path.GetFileName(path)));
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.SaveError", ex.Message), L("Editor.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // 기본 화면보호기 설정 갱신은 별도 단계다. 실패해도 사용자가 선택한 파일은 이미 저장되었다.
        try
        {
            ProjectStore.EnsureDirectories();
            File.Copy(path, RuntimeProjectLoader.ActiveProjectPath, overwrite: true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.SaveSettingsWarning", ex.Message),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AiGenerate_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new AiGenerateWindow { Owner = this };
        bool? accepted;
        // 모달 동안 편집기 미리보기와 동영상 재생을 멈춰 CPU/디코더 경합을 줄인다.
        PreviewView.Pause();
        try { accepted = dialog.ShowDialog(); }
        finally { PreviewView.Resume(); }
        if (accepted != true || dialog.GeneratedProject is null) return;
        if (!ConfirmDiscard(L("Editor.ConfirmGeneratedProject")))
        {
            dialog.ReleaseGeneratedAssets();
            return;
        }

        var project = dialog.GeneratedProject;
        var assets = dialog.GeneratedAssets.ToList();
        MediaApplyResult? mediaApplied = null;
        var mediaWarning = string.Empty;
        if (assets.Count > 0)
        {
            mediaApplied = MediaProjectApplier.Apply(project, assets, dialog.GenerationPrompt);
            if (mediaApplied.AddedCount == 0)
            {
                // 미디어를 붙이지 못해도 AI가 만든 텍스트 프로젝트는 버리지 않는다.
                dialog.ReleaseGeneratedAssets();
                mediaApplied = null;
                mediaWarning = L("Editor.MediaWarning");
            }
        }

        _project = project;
        ResetActiveMonitor();
        _project.CaptureCurrentTemplateOptions();
        _currentFilePath = null;
        _exportedPath = null;
        var templateId = mediaApplied?.Template ?? _project.Options.Template;
        var presetId = mediaApplied?.PresetId ?? TemplatePresetCatalog.IdFromName(_project.Name);
        var index = TemplateCatalog.Items.ToList().FindIndex(t => t.Id == templateId);
        _loading = true;
        try
        {
            NameBox.Text = _project.Name;
            SetIdleText(_project.IdleSeconds);
            // 알 수 없는 템플릿이면 0번으로 덮어쓰지 않고 생성된 값을 유지한다.
            TemplateList.SelectedIndex = index;
            OptionsPane.SetOptions(_project.Options, presetId);
            PreviewView.Options = _project.Options;
        }
        finally { _loading = false; }
        PreviewView.Refresh();
        _dirty = true;
        DraftStore.Clear();
        var baseStatus = dialog.UsedFallback
            ? L("Editor.AiPresetFallback")
            : L("Editor.AiProjectGenerated");
        var mediaStatus = mediaApplied is null
            ? mediaWarning
            : L("Editor.AiMediaAdded", mediaApplied.AddedCount, mediaApplied.Summary);
        UpdateStatus((index < 0
            ? baseStatus + L("Editor.AiUnknownTemplateKept")
            : baseStatus) + mediaStatus);
    }

    private void AiStatus_Click(object sender, RoutedEventArgs e)
    {
        new AiStatusWindow { Owner = this }.ShowDialog();
    }

    private void ApiKeys_Click(object sender, RoutedEventArgs e)
    {
        new ApiKeysWindow { Owner = this }.ShowDialog();
    }

    private void MediaGenerate_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new MediaGenerateWindow { Owner = this };
        bool? accepted;
        PreviewView.Pause();
        try { accepted = dialog.ShowDialog(); }
        finally { PreviewView.Resume(); }
        if (accepted != true) return;

        var assets = dialog.GeneratedAssets.ToList();
        if (assets.Count == 0) return;
        var applied = MediaProjectApplier.Apply(_project, assets, dialog.GenerationPrompt);
        if (applied.AddedCount == 0)
        {
            UpdateStatus(L("Editor.AiMediaUnsafe"));
            return;
        }

        var index = TemplateCatalog.Items.ToList().FindIndex(t => t.Id == applied.Template);
        _loading = true;
        try
        {
            if (index >= 0) TemplateList.SelectedIndex = index;
            OptionsPane.SetOptions(_project.Options, applied.PresetId);
            PreviewView.Options = _project.Options;
        }
        finally { _loading = false; }
        PreviewView.Refresh();
        MarkProjectChanged();
        UpdateStatus(L("Editor.AiMediaApplied", applied.AddedCount, applied.Summary));
    }

    /// <summary>하루에 한 번만 새 버전을 조용히 확인한다.</summary>
    private async Task AutoCheckForUpdatesAsync()
    {
        if (!UpdateService.ShouldAutoCheck(UpdateService.LastCheckPath, DateTimeOffset.Now, TimeSpan.FromHours(24)))
            return;
        await CheckForUpdatesAsync(manual: false);
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (_updateBusy) return;
        _updateBusy = true;
        UpdateButton.IsEnabled = false;
        UpdateButton.Content = L("Editor.UpdateChecking");
        try
        {
            var info = await UpdateService.CheckAsync(UpdateClient, UpdateService.CurrentVersion(),
                CancellationToken.None);
            UpdateService.RecordCheck(UpdateService.LastCheckPath, DateTimeOffset.Now, info?.Version);
            _availableUpdate = info;
            if (info is null)
            {
                UpdateButton.Content = L("Editor.UpdateCheckButton");
                if (manual) UpdateStatus(L("Editor.UpdateLatest"));
            }
            else
            {
                UpdateButton.Content = L("Editor.UpdateAvailableButton", info.Version);
                UpdateStatus(L("Editor.UpdateAvailableStatus", info.Version));
            }
        }
        catch (Exception ex)
        {
            UpdateButton.Content = L("Editor.UpdateCheckButton");
            if (manual) UpdateStatus(L("Editor.UpdateCheckFailed", ex.Message));
        }
        finally
        {
            UpdateButton.IsEnabled = true;
            _updateBusy = false;
        }
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_updateBusy) return;
        if (_availableUpdate is null)
        {
            await CheckForUpdatesAsync(manual: true);
            return;
        }
        var info = _availableUpdate;
        if (_dirty && MessageBox.Show(L("Editor.UpdateUnsavedConfirm"),
                "AhBiYout Screen SaverCraft", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        if (MessageBox.Show(L("Editor.UpdateConfirm", info.Version),
                "AhBiYout Screen SaverCraft", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _updateBusy = true;
        UpdateButton.IsEnabled = false;
        try
        {
            var directory = Path.Combine(Path.GetTempPath(), "wssc-update");
            var progress = new Progress<double>(value => StatusText.Text = L("Editor.UpdateDownloading", value));
            var setup = await UpdateService.DownloadAsync(UpdateClient, info, directory, progress,
                CancellationToken.None);
            StatusText.Text = L("Editor.UpdateLaunching");
            // 편집기는 설치를 맡기고 종료한다. 설치 스크립트가 종료 코드를 로그로 남기고
            // 실패해도 앱을 다시 띄워 사용자가 빈 화면을 보지 않게 한다.
            var scriptPath = Path.Combine(directory, UpdateService.UpdateLauncherFileName);
            var installLog = Path.Combine(directory, UpdateService.UpdateInstallLogFileName);
            var script = UpdateService.BuildUpdateLauncherScript(
                setup,
                UpdateService.ResolveRelaunchExecutable(),
                installLog,
                UpdateService.UpdateLogPath);
            File.WriteAllText(scriptPath, script, new System.Text.UTF8Encoding(true));
            UpdateService.AppendUpdateLog(UpdateService.UpdateLogPath,
                L("Editor.UpdateInstallStartLog", info.Version, Path.GetFileName(setup)));
            Process.Start(UpdateService.CreateUpdateLauncherStartInfo(scriptPath));
            _updating = true;
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            UpdateButton.IsEnabled = true;
            _updateBusy = false;
            UpdateService.AppendUpdateLog(UpdateService.UpdateLogPath,
                L("Editor.UpdatePrepareFailedLog", ex.Message));
            MessageBox.Show(L("Editor.UpdateInstallFailed", ex.Message),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void TemplateExport_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = L("Editor.TemplateJsonFilter"),
            FileName = SafeFileName(_project.Name) + "-template.json",
            Title = L("Editor.TemplateExportTitle")
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var json = _project.Options.ToJson();
            File.WriteAllText(dialog.FileName, json, System.Text.Encoding.UTF8);
            UpdateStatus(L("Editor.TemplateExported", dialog.SafeFileName));
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.TemplateExportFailed", ex.Message),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void TemplateImport_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = L("Editor.TemplateJsonFilter"),
            Title = L("Editor.TemplateImportTitle")
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var json = File.ReadAllText(dialog.FileName, System.Text.Encoding.UTF8);
            var imported = SaverOptions.FromJson(json);
            // 템플릿 ID는 현재 프로젝트 템플릿을 유지한다.
            imported.Template = _project.Options.Template;
            _project.Options = imported;
            OptionsPane.SetOptions(_project.Options);
            PreviewView.Options = _project.Options;
            PreviewView.Refresh();
            MarkProjectChanged();
            UpdateStatus(L("Editor.TemplateImported"));
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.TemplateImportFailed", ex.Message),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void RecordGif_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = LocalizationManager.GetString("RecordGif.Filter"),
            FileName = SafeFileName(_project.Name) + "-preview.gif",
            Title = LocalizationManager.GetString("RecordGif.Title")
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            UpdateStatus(LocalizationManager.GetString("RecordGif.Status.Start"));
            RecordGifButton.IsEnabled = false;

            var options = _project.Options;
            var outputPath = dialog.FileName;
            var gifBytes = await Task.Run(() =>
            {
                var frames = new List<GifFrame>();
                const int frameCount = 45; // 약 1.5초 분량
                const int frameIntervalMs = 66; // 약 15fps (파일 크기/속도 균형)
                var engine = new RenderEngine();

                try
                {
                    for (var i = 0; i < frameCount; i++)
                    {
                        using var bmp = engine.RenderToBitmap(640, 360, options, i * frameIntervalMs);
                        var pixels = bmp.Bytes;
                        // SkiaSharp BGRA8888 -> RGBA
                        var rgba = new byte[pixels.Length];
                        for (var p = 0; p < pixels.Length; p += 4)
                        {
                            rgba[p] = pixels[p + 2];     // R
                            rgba[p + 1] = pixels[p + 1]; // G
                            rgba[p + 2] = pixels[p];     // B
                            rgba[p + 3] = pixels[p + 3]; // A
                        }
                        frames.Add(new GifFrame(bmp.Width, bmp.Height, rgba, frameIntervalMs / 1000.0));
                    }
                }
                finally
                {
                    engine.Dispose();
                }

                return GifEncoder.Encode(frames);
            });

            File.WriteAllBytes(outputPath, gifBytes);
            UpdateStatus(string.Format(CultureInfo.CurrentCulture,
                LocalizationManager.GetString("RecordGif.Status.Done"),
                System.IO.Path.GetFileName(outputPath)));
        }
        catch (Exception ex)
        {
            MessageBox.Show(string.Format(CultureInfo.CurrentCulture,
                    LocalizationManager.GetString("RecordGif.Error"), ex.Message),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            RecordGifButton.IsEnabled = true;
        }
    }


    private async void RecordMp4_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = LocalizationManager.GetString("RecordMp4.Filter"),
            FileName = SafeFileName(_project.Name) + "-preview.mp4",
            Title = LocalizationManager.GetString("RecordMp4.Title")
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            UpdateStatus(LocalizationManager.GetString("RecordMp4.Status.Start"));
            RecordMp4Button.IsEnabled = false;
            RecordGifButton.IsEnabled = false;

            var options = _project.Options;
            var outputPath = dialog.FileName;
            var mp4Bytes = await Task.Run(() =>
            {
                var frames = new List<GifFrame>();
                const int frameCount = 90; // 약 3초 분량
                const int frameIntervalMs = 33; // 약 30fps
                var engine = new RenderEngine();

                try
                {
                    for (var i = 0; i < frameCount; i++)
                    {
                        using var bmp = engine.RenderToBitmap(640, 360, options, i * frameIntervalMs);
                        var pixels = bmp.Bytes;
                        // SkiaSharp BGRA8888 -> RGBA
                        var rgba = new byte[pixels.Length];
                        for (var p = 0; p < pixels.Length; p += 4)
                        {
                            rgba[p] = pixels[p + 2];     // R
                            rgba[p + 1] = pixels[p + 1]; // G
                            rgba[p + 2] = pixels[p];     // B
                            rgba[p + 3] = pixels[p + 3]; // A
                        }
                        frames.Add(new GifFrame(bmp.Width, bmp.Height, rgba, frameIntervalMs / 1000.0));
                    }
                }
                finally
                {
                    engine.Dispose();
                }

                return Mp4Encoder.Encode(frames, fps: 30, bitrate: 2_000_000);
            });

            File.WriteAllBytes(outputPath, mp4Bytes);
            UpdateStatus(string.Format(CultureInfo.CurrentCulture,
                LocalizationManager.GetString("RecordMp4.Status.Done"),
                System.IO.Path.GetFileName(outputPath)));
        }
        catch (Exception ex)
        {
            MessageBox.Show(string.Format(CultureInfo.CurrentCulture,
                    LocalizationManager.GetString("RecordMp4.Error"), ex.Message),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            RecordMp4Button.IsEnabled = true;
            RecordGifButton.IsEnabled = true;
        }
    }
    private void Playlist_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new PlaylistWindow(_project) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _project.PlaylistTemplates = dialog.PlaylistTemplates.ToList();
        _project.PlaylistSeconds = dialog.PlaylistSeconds;
        _project.PlaylistShuffle = dialog.PlaylistShuffle;
        MarkProjectChanged();
        UpdateStatus(_project.PlaylistTemplates.Count > 1
            ? L("Editor.PlaylistActive", _project.PlaylistTemplates.Count, _project.PlaylistSeconds)
            : L("Editor.PlaylistInactive"));
    }

    private void Test_Click(object sender, RoutedEventArgs e)
    {
        // 전체화면 테스트에서는 실제 작업 세션을 잠그지 않는다.
        // 연결된 모니터마다 개별 템플릿/옵션을 적용해 띄운다.
        WithCommittedProject(project =>
            new RuntimeSession(project, shutdownOnClose: false, allowLock: false).Start());
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = L("Editor.ScrFilter"),
            FileName = SafeFileName(_project.Name) + ".scr"
        };
        if (dialog.ShowDialog() != true) return;

        var runtime = FindRuntimeBinary();
        if (runtime is null)
        {
            MessageBox.Show(L("Editor.RuntimeScrMissingExport"),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Information);
            var picker = new OpenFileDialog { Filter = L("Editor.RuntimeScrPicker") };
            if (picker.ShowDialog() != true) return;
            runtime = picker.FileName;
        }
        if (ScrPacker.HasEmbeddedPackage(runtime))
        {
            MessageBox.Show(L("Editor.ScrAlreadyConfigured"),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var package = WithCommittedProject(ProjectStore.CreatePackage);
            ScrPacker.Pack(runtime, package, dialog.FileName);
            _exportedPath = dialog.FileName;
            UpdateStatus(L("Editor.ScrExported", Path.GetFileName(dialog.FileName)));
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.ExportFailed", ex.Message), L("Editor.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureIdleValid()) return;
        var path = _exportedPath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            var picker = new OpenFileDialog { Filter = L("Editor.ScreensaverFilter") };
            if (picker.ShowDialog() != true) return;
            path = picker.FileName;
        }
        try
        {
            ScreensaverInstaller.Apply(path, _project.IdleSeconds);
            _exportedPath = path;
            UpdateStatus();
            MessageBox.Show(L("Editor.ScreensaverApplied"), "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.ApplyFailed", ex.Message), L("Editor.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(L("Editor.UnapplyConfirm"), "AhBiYout Screen SaverCraft",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            ScreensaverInstaller.Remove();
            UpdateStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.UnapplyFailed", ex.Message), L("Editor.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }

    /// <summary>현재 디자인을 Windows 화면 보호기 목록(System32)에 새 이름으로 등록하고 바로 적용한다.</summary>
    private void Register_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureIdleValid()) return;

        var runtime = ResolveRuntimeForPackaging();
        if (runtime is null) return;

        // 이 프로젝트로 만든 기존 등록본을 찾아, 등록 후 한 번의 UAC 요청으로 함께 정리할 수 있게 한다.
        var previous = ScreensaverRegistration.GetRegisteredFilesForProject(
            ScreensaverRegistration.SystemDirectory, _project.ProjectId, _project.Name);
        var dialog = new RegisterScreensaverWindow(_project.Name, previous.Count) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        // 대화상자를 연 뒤에도 다른 등록본이 생겼을 수 있으므로 실제 파일 이름은 이 시점에 다시 만든다.
        var fileName = ScreensaverRegistration.CreateUniqueFileName(
            ScreensaverRegistration.SystemDirectory, dialog.DesiredName);
        var cleanup = dialog.CleanupPrevious
            ? ScreensaverRegistration.GetCleanupFileNames(
                ScreensaverRegistration.SystemDirectory, _project.ProjectId, _project.Name, fileName)
            : new List<string>();

        // 현재 프로젝트 설정을 담은 .scr을 임시로 만든 뒤 관리자 권한으로 시스템 폴더에 복사한다.
        var staging = Path.Combine(Path.GetTempPath(), $"wssc-register-{Guid.NewGuid():N}.scr");
        try
        {
            ScrPacker.Pack(runtime, WithCommittedProject(ProjectStore.CreatePackage), staging);
            if (!ScreensaverElevation.TryRegister(staging, fileName, cleanup, out var error))
            {
                MessageBox.Show(L("Editor.RegisterFailed", error),
                    "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var target = ScreensaverRegistration.GetTargetPath(
                ScreensaverRegistration.SystemDirectory, fileName);
            ScreensaverInstaller.Apply(target, _project.IdleSeconds);
            var cleanupText = cleanup.Count > 0
                ? L("Editor.RegisterCleaned", cleanup.Count)
                : string.Empty;
            UpdateStatus(L("Editor.RegisteredStatus", fileName));
            MessageBox.Show(
                L("Editor.RegisteredAppliedMessage", fileName, cleanupText),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(L("Editor.RegisterError", ex.Message), L("Editor.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            try { if (File.Exists(staging)) File.Delete(staging); } catch { /* 임시 파일 정리 실패는 무시 */ }
        }
    }

    /// <summary>Windows 화면 보호기 목록에 등록한 이 앱의 항목을 목록 창에서 제거한다.</summary>
    private void Unregister_Click(object sender, RoutedEventArgs e)
    {
        new RegisteredScreensaversWindow { Owner = this }.ShowDialog();
        UpdateStatus();
    }

    private void RegistrationText_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        Unregister_Click(sender, e);
    }

    /// <summary>등록·내보내기에 쓸, 설정이 아직 들어가지 않은 기본 런타임 .scr을 찾는다.</summary>
    private static string? ResolveRuntimeForPackaging()
    {
        var runtime = FindRuntimeBinary();
        if (runtime is null)
        {
            MessageBox.Show(L("Editor.RuntimeScrMissing"),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Information);
            var picker = new OpenFileDialog { Filter = L("Editor.RuntimeScrPicker") };
            if (picker.ShowDialog() != true) return null;
            runtime = picker.FileName;
        }
        if (ScrPacker.HasEmbeddedPackage(runtime))
        {
            MessageBox.Show(L("Editor.ScrAlreadyConfigured"),
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        return runtime;
    }

    private void UpdateStatus(string? message = null)
    {
        var status = ScreensaverInstaller.GetStatus();
        var appliedPath = status.ScreenSaverPath?.Trim().Trim('"').Trim();
        var isOurs = appliedPath is not null && (
            string.Equals(appliedPath, _exportedPath, StringComparison.OrdinalIgnoreCase) ||
            ScreensaverRegistration.IsRegisteredPath(appliedPath) ||
            appliedPath.StartsWith(AppContext.BaseDirectory.TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
        var idleText = status.IdleFromFallback
            ? L("Editor.IdleFallback", status.IdleSeconds)
            : L("Editor.IdleSeconds", status.IdleSeconds);
        var installed = status.Active && appliedPath is not null
            ? isOurs
                ? L("Editor.StatusApplied", Path.GetFileName(appliedPath), idleText)
                : L("Editor.StatusOtherApplied", Path.GetFileName(appliedPath), idleText)
            : L("Editor.StatusNotApplied");
        StatusText.Text = string.IsNullOrEmpty(message) ? installed : $"{message}  |  {installed}";
        var registeredCount = ScreensaverRegistration.GetRegisteredFiles(ScreensaverRegistration.SystemDirectory).Count;
        RegistrationText.Text = registeredCount switch
        {
            0 => L("Editor.StatusRegisteredNone"),
            1 => L("Editor.StatusRegisteredOne"),
            _ => L("Editor.StatusRegisteredMany", registeredCount)
        };
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var result = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(result) ? "AhBiYout Screen SaverCraft" : result;
    }

    private static string? FindRuntimeBinary()
    {
        string[] candidates =
        [
            // publish.ps1과 설치본이 만드는 실제 파일명을 우선 확인한다.
            Path.Combine(AppContext.BaseDirectory, "publish", "AhBiYout Screen SaverCraft.scr"),
            Path.Combine(AppContext.BaseDirectory, "AhBiYout Screen SaverCraft.scr"),
            // 구 명칭 폴더에서 업그레이드 중이거나 예전 경로를 가리킬 때를 위한 폴백.
            Path.Combine(AppContext.BaseDirectory, "publish", "Windows Screen SaverCraft.scr"),
            Path.Combine(AppContext.BaseDirectory, "Windows Screen SaverCraft.scr")
        ];
        return candidates.FirstOrDefault(File.Exists);
    }
}
