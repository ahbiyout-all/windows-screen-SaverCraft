using ScreenSaverCraft.App.Ai;
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Win32;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ScreenSaverCraft.App.Windows;

/// <summary>키 없는 무료 AI 모델 목록, 자동 점검 설정, 건강도와 차단 상태를 보여주는 창.</summary>
public partial class AiStatusWindow : Window
{
    private readonly RotatingAiGenerator _generator;
    private readonly AiDirectoryMonitor? _monitor;
    private CancellationTokenSource? _cancellation;
    private CancellationTokenSource? _autoCancellation;
    private bool _checking;
    private bool _autoChecking;
    private bool _sortDescending;
    private bool _ready;

    public AiStatusWindow() : this(new RotatingAiGenerator())
    {
    }

    internal AiStatusWindow(RotatingAiGenerator generator, AiDirectoryMonitor? monitor = null)
    {
        InitializeComponent();
        _generator = generator;
        _monitor = monitor ?? AiDirectoryMonitor.Current;
        DirectorySourcesList.ItemsSource = AiProvider.KeylessDirectorySources;
        AutoCheckButton.IsEnabled = _monitor is not null;
        if (_monitor is not null)
        {
            _monitor.Updated += Monitor_Updated;
            _monitor.Catalog.SettingsChanged += Catalog_SettingsChanged;
        }
        LoadSettings();
        Refresh();
        _ready = true;
        Closed += (_, _) =>
        {
            _cancellation?.Cancel();
            _autoCancellation?.Cancel();
            if (_monitor is not null)
            {
                _monitor.Updated -= Monitor_Updated;
                _monitor.Catalog.SettingsChanged -= Catalog_SettingsChanged;
            }
        };
    }

    private void Monitor_Updated(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(new Action(Refresh));

    private void Catalog_SettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(new Action(() => { LoadSettings(); Refresh(); }));

    private void Refresh()
    {
        // 실제 요청에 쓰이는 목록과 종료·차단 모델을 함께 넘겨 이유가 보이게 한다.
        var items = AiStatusTracker.Snapshot(_generator.Providers, _monitor?.Catalog.All)
            .Select(item =>
            {
                var health = _monitor?.Health(item.Id);
                var total = health is null
                    ? 0
                    : health.Successes + health.Failures + health.QualityPasses + health.QualityFailures;
                return total == 0 || health is null
                    ? item
                    : item with { Detail = item.Detail + $" | 건강도 {health.Score}점" };
            })
            .ToArray();
        // 검색은 ID·모델·표시 이름을 함께 보고, 차단 모델은 선택적으로 숨긴다.
        var query = SearchBox.Text.Trim();
        var visible = items.Where(item =>
            (query.Length == 0 ||
             item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             item.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             item.Model.Contains(query, StringComparison.OrdinalIgnoreCase)) &&
            !(HideBlockedCheck.IsChecked == true && item.IsBlocked)).ToArray();
        StatusList.ItemsSource = OrderModels(visible, SortCombo.SelectedIndex, _sortDescending);
        FilterSummaryText.Text = $"표시 {visible.Length}/{items.Length}개";
        HistoryList.ItemsSource = _monitor?.Events.Select(e => e.Text).ToArray() ?? [];
        AutoStatusText.Text = BuildAutoText();
        SettingsStatusText.Text = BuildSettingsText();
        var active = items.Where(item => item.IsActive).ToList();
        if (active.Count == 0)
        {
            SummaryText.Text = "사용자 지정 엔드포인트만 사용 중입니다. 기본 무료 모델은 사용되지 않습니다.";
            return;
        }
        var current = active.FirstOrDefault(item => item.IsLastGenerated)?.DisplayName ?? "없음(프리셋 사용 포함)";
        // 오래된 확인 결과를 '사용 가능'으로 합산하면 실제 현재 가용성보다 높게 보인다.
        var freshAvailable = active.Count(item => item.State == AiModelState.Available && !item.IsStale);
        var staleAvailable = active.Count(item => item.State == AiModelState.Available && item.IsStale);
        var staleText = staleAvailable == 0 ? string.Empty : $"  |  오래된 확인 {staleAvailable}개";
        var blocked = items.Count(item => item.IsBlocked);
        var blockText = blocked == 0 ? string.Empty : $"  |  차단 {blocked}개";
        SummaryText.Text =
            $"사용 중 {active.Count}개  |  사용 가능 {freshAvailable}개{staleText}{blockText}  |  최근 생성 모델: {current}";
        var failures = AiStatusTracker.SnapshotFailures();
        FailureText.Text = failures.Count == 0
            ? "자동 전환 기록 없음"
            : "최근 전환: " + string.Join(" → ", failures.TakeLast(3).Select(f =>
                $"{f.Provider} — {f.Detail}"));
    }

    /// <summary>즐겨찾기 모델을 항상 먼저 보여주고, 선택한 기준으로 정렬한다.</summary>
    private IReadOnlyList<AiModelStatus> OrderModels(
        IReadOnlyList<AiModelStatus> items, int sortIndex, bool descending)
    {
        var comparer = Comparer<AiModelStatus>.Create((left, right) =>
        {
            if (left.IsFavorite != right.IsFavorite) return left.IsFavorite ? -1 : 1;
            int result;
            switch (sortIndex)
            {
                case 1:
                    var leftScore = _monitor?.Health(left.Id).Score ?? 0;
                    var rightScore = _monitor?.Health(right.Id).Score ?? 0;
                    result = leftScore.CompareTo(rightScore);
                    break;
                case 2:
                    result = StateRank(left.State).CompareTo(StateRank(right.State));
                    break;
                default:
                    result = StringComparer.OrdinalIgnoreCase.Compare(left.DisplayName, right.DisplayName);
                    break;
            }
            if (result == 0) result = StringComparer.OrdinalIgnoreCase.Compare(left.Id, right.Id);
            return descending ? -result : result;
        });
        return items.OrderBy(item => item, comparer).ToArray();
    }

    private static int StateRank(AiModelState state) => state switch
    {
        AiModelState.Available => 0,
        AiModelState.Checking => 1,
        AiModelState.RateLimited => 2,
        AiModelState.InvalidResponse => 3,
        AiModelState.Failed => 4,
        AiModelState.Inactive => 5,
        _ => 6
    };

    private void ModelFilter_Changed(object sender, TextChangedEventArgs e)
    {
        if (_ready) Refresh();
    }

    private void ModelFilter_Click(object sender, RoutedEventArgs e)
    {
        if (_ready) Refresh();
    }

    private void ModelSort_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_ready) Refresh();
    }

    private void SortDirection_Click(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _sortDescending = !_sortDescending;
        SortDirectionButton.Content = _sortDescending ? "↓" : "↑";
        Refresh();
    }

    private void FavoriteToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_monitor is null || sender is not Button button || button.Tag is not string id) return;
        var status = button.DataContext as AiModelStatus;
        _monitor.Catalog.ToggleFavorite(id, status?.DisplayName, !(status?.IsFavorite ?? false));
        Refresh();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();

    private async void CheckAll_Click(object sender, RoutedEventArgs e)
    {
        if (_checking) return;
        _checking = true;
        SetBusy(true, "전체 연결 확인 중입니다. 모델마다 최소 요청을 보내고 있습니다...");
        var source = new CancellationTokenSource();
        _cancellation = source;
        try
        {
            foreach (var provider in _generator.Providers)
            {
                if (source.IsCancellationRequested) break;
                BusyOverlay.Message = $"{provider.DisplayName} 확인 중입니다...";
                await _generator.CheckAsync(provider, source.Token).ConfigureAwait(true);
                Refresh();
            }
        }
        catch (OperationCanceledException)
        {
            // 창을 닫아 취소한 경우 상태 갱신만 하고 종료한다.
        }
        finally
        {
            source.Dispose();
            if (ReferenceEquals(_cancellation, source)) _cancellation = null;
            _checking = false;
            SetBusy(false);
            Refresh();
        }
    }

    private async void AutoCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_monitor is null || _autoChecking) return;
        _autoChecking = true;
        SetBusy(true, "자동 점검 중입니다. 모델 상태와 새 무료 모델을 확인하고 있습니다...");
        var source = new CancellationTokenSource();
        _autoCancellation = source;
        try
        {
            await _monitor.RunCycleAsync(source.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // 창을 닫아 취소한 경우 상태 갱신만 하고 종료한다.
        }
        catch (Exception ex)
        {
            AutoStatusText.Text = $"자동 점검 실패: {ex.Message}";
        }
        finally
        {
            source.Dispose();
            if (ReferenceEquals(_autoCancellation, source)) _autoCancellation = null;
            _autoChecking = false;
            SetBusy(false);
            Refresh();
        }
    }

    private void LoadSettings()
    {
        if (_monitor is null)
        {
            IntervalBox.IsEnabled = false;
            AutoRegisterCheck.IsEnabled = false;
            MaxAutoBox.IsEnabled = false;
            ApplySettingsButton.IsEnabled = false;
            SettingsStatusText.Text = "설정: 자동 점검 서비스가 없어 변경할 수 없습니다.";
            return;
        }
        var settings = _monitor.Settings;
        IntervalBox.Text = Math.Max(1, Math.Round(settings.CheckInterval.TotalMinutes))
            .ToString(CultureInfo.InvariantCulture);
        MaxAutoBox.Text = settings.MaxAutoProviders.ToString(CultureInfo.InvariantCulture);
        AutoRegisterCheck.IsChecked = settings.AutoRegister;
        SettingsStatusText.Text = BuildSettingsText();
    }

    private void ApplySettings_Click(object sender, RoutedEventArgs e)
    {
        if (_monitor is null) return;
        if (!int.TryParse(IntervalBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes) ||
            minutes is < 1 or > 10080 ||
            !int.TryParse(MaxAutoBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var maximum) ||
            maximum is < 4 or > AiProviderCatalog.MaxDiscoveredProviders)
        {
            SettingsStatusText.Text = "설정 오류: 주기는 1~10080분, 최대 등록은 4~32개로 입력하세요.";
            return;
        }
        _monitor.Catalog.UpdateSettings(TimeSpan.FromMinutes(minutes),
            AutoRegisterCheck.IsChecked == true, maximum);
        LoadSettings();
        Refresh();
    }

    private void BlockToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_monitor is not null && sender is Button button && button.Tag is string id)
        {
            var status = button.DataContext as AiModelStatus;
            if (status?.IsBlocked == true) _monitor.Catalog.Unblock(id, status.DisplayName);
            else _monitor.Catalog.Block(id, status?.DisplayName);
            Refresh();
        }
    }

    private string BuildAutoText()
    {
        if (_monitor is null)
            return "자동 점검: 사용 중이 아닙니다.";
        var last = _monitor.LastCheck is { } time
            ? time.LocalDateTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
            : "아직 없음";
        var minutes = Math.Max(1, Math.Round(_monitor.EffectiveInterval.TotalMinutes));
        var baseMinutes = Math.Max(1, Math.Round(_monitor.Interval.TotalMinutes));
        var budget = minutes == baseMinutes
            ? string.Empty
            : $" (설정 {baseMinutes}분 · 연속 실패로 완화)";
        return $"자동 점검: {minutes}분마다{budget}  |  마지막: {last}  |  자동 등록 {_monitor.DiscoveredCount}개  |  " +
               $"종료 제외 {_monitor.RetiredCount}개  |  차단 {_monitor.BlockedCount}개" +
               $"  |  요청 예산 {_monitor.Budget.ScalePercent}%";
    }

    private string BuildSettingsText()
    {
        if (_monitor is null)
            return "설정: 자동 점검 서비스가 없어 변경할 수 없습니다.";
        var settings = _monitor.Settings;
        var scores = _monitor.Catalog.All.Select(p => _monitor.Health(p.Id))
            .Where(h => h.Successes + h.Failures + h.QualityPasses + h.QualityFailures > 0)
            .ToArray();
        var health = scores.Length == 0
            ? "미측정"
            : Math.Round(scores.Average(h => h.Score), 0).ToString(CultureInfo.InvariantCulture) + "점";
        return $"설정: 자동 등록 {(settings.AutoRegister ? "사용" : "중지")} · 상한 {settings.MaxAutoProviders}개  |  " +
               $"평균 건강도 {health}  |  이벤트 {_monitor.Events.Count}건";
    }

    private void SetBusy(bool busy, string? message = null)
    {
        CheckAllButton.IsEnabled = !busy;
        AutoCheckButton.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
        BusyOverlay.SetBusy(busy, message);
        Cursor = busy ? Cursors.Wait : Cursors.Arrow;
    }

    private void ExportDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        // 파일 경로는 사용자가 직접 고른다. AI 응답이나 자동 수집 값으로 경로를 정하지 않는다.
        var dialog = new SaveFileDialog
        {
            Title = "무료 AI 진단 정보 저장",
            Filter = "텍스트 파일 (*.txt)|*.txt",
            FileName = "wssc-ai-diagnostics-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            System.IO.File.WriteAllText(dialog.FileName,
                AiDiagnostics.Build(_monitor ?? new AiDirectoryMonitor(
                    new RotatingAiGenerator(), new AiProviderCatalog())),
                new System.Text.UTF8Encoding(false));
            SettingsStatusText.Text = "진단 정보를 저장했습니다 (프롬프트·키·생성 결과 제외).";
        }
        catch (Exception ex)
        {
            SettingsStatusText.Text = "진단 정보 저장 실패: " + ex.Message;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
