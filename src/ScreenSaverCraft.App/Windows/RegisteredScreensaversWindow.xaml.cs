using ScreenSaverCraft.Core;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace ScreenSaverCraft.App.Windows;

/// <summary>
/// 이 앱이 Windows 화면 보호기 목록(System32)에 등록한 항목을 검색·정렬하고,
/// 적용하거나 골라 제거하는 창. Windows 기본 화면보호기와 다른 앱의 파일은 다루지 않는다.
/// </summary>
public partial class RegisteredScreensaversWindow : Window
{
    private readonly ObservableCollection<RegisteredItem> _allItems = [];
    private readonly ICollectionView _view;
    private readonly string _directory = ScreensaverRegistration.SystemDirectory;

    public RegisteredScreensaversWindow()
    {
        InitializeComponent();
        _view = CollectionViewSource.GetDefaultView(_allItems);
        _view.Filter = FilterItem;
        RegisteredList.ItemsSource = _view;
        ApplySort();
        LoadItems();
    }

    private void LoadItems()
    {
        var appliedPath = ScreensaverInstaller.GetStatus().ScreenSaverPath;
        _allItems.Clear();
        foreach (var file in ScreensaverRegistration.GetRegisteredFiles(_directory))
        {
            // 설정 요약의 미디어는 풀지 않고 표시·적용에 필요한 값만 읽는다.
            var summary = ProjectStore.TryReadPackageSummary(file.FullPath);
            var item = new RegisteredItem
            {
                FileName = file.FileName,
                FullPath = file.FullPath,
                SizeBytes = file.SizeBytes,
                LastWriteTimeUtc = file.LastWriteTimeUtc,
                ProjectName = summary?.Name ?? string.Empty,
                ProjectVersion = summary?.Version ?? string.Empty,
                IdleSeconds = summary?.IdleSeconds ?? 600,
                IsApplied = SamePath(file.FullPath, appliedPath)
            };
            item.PropertyChanged += Item_PropertyChanged;
            _allItems.Add(item);
        }

        _view.Refresh();
        RefreshSummary();
    }

    private bool FilterItem(object item)
    {
        if (item is not RegisteredItem registered) return false;
        var query = SearchBox.Text.Trim();
        if (query.Length == 0) return true;
        return registered.FileName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               registered.ProjectName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               registered.Details.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               registered.AppliedText.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void ApplySort()
    {
        _view.SortDescriptions.Clear();
        switch (SortBox.SelectedIndex)
        {
            case 1:
                _view.SortDescriptions.Add(new SortDescription(
                    nameof(RegisteredItem.LastWriteTimeUtc), ListSortDirection.Descending));
                break;
            case 2:
                _view.SortDescriptions.Add(new SortDescription(
                    nameof(RegisteredItem.LastWriteTimeUtc), ListSortDirection.Ascending));
                break;
            case 3:
                _view.SortDescriptions.Add(new SortDescription(
                    nameof(RegisteredItem.SizeBytes), ListSortDirection.Descending));
                break;
            default:
                _view.SortDescriptions.Add(new SortDescription(
                    nameof(RegisteredItem.FileName), ListSortDirection.Ascending));
                break;
        }
    }

    private void RefreshSummary()
    {
        var visible = _view.Cast<RegisteredItem>().ToList();
        var total = _allItems.Count;
        var selected = _allItems.Count(item => item.IsSelected);
        if (total == 0)
        {
            SummaryText.Text = "등록된 항목이 없습니다.";
            EmptyText.Text = "등록된 화면 보호기가 없습니다.";
        }
        else if (visible.Count != total)
        {
            SummaryText.Text = $"등록된 항목 {total}개 · 표시 {visible.Count}개" +
                               (selected > 0 ? $" · 선택 {selected}개" : string.Empty);
            EmptyText.Text = "검색 조건에 맞는 항목이 없습니다.";
        }
        else
        {
            SummaryText.Text = $"등록된 항목 {total}개" +
                               (selected > 0 ? $" · 선택 {selected}개" : string.Empty);
            EmptyText.Text = "등록된 화면 보호기가 없습니다.";
        }

        EmptyText.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SelectAllButton.Content = visible.Count > 0 && visible.All(item => item.IsSelected)
            ? "모두 해제"
            : "모두 선택";
        ApplySelectedButton.IsEnabled = selected == 1;
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_view is null) return;
        _view.Refresh();
        RefreshSummary();
    }

    private void Sort_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_view is null) return;
        ApplySort();
        RefreshSummary();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => LoadItems();

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        var visible = _view.Cast<RegisteredItem>().ToList();
        var select = !visible.All(item => item.IsSelected);
        foreach (var item in visible) item.IsSelected = select;
        RefreshSummary();
    }

    private void ApplySelected_Click(object sender, RoutedEventArgs e) =>
        ApplyItems(_allItems.Where(item => item.IsSelected).ToList());

    private void RegisteredList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (RegisteredList.SelectedItem is RegisteredItem item) ApplyItems([item]);
    }

    private void ApplyItems(IReadOnlyList<RegisteredItem> items)
    {
        if (items.Count == 0)
        {
            MessageBox.Show("적용할 화면 보호기를 먼저 체크해 주세요.", "AhBiYout Screen SaverCraft",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (items.Count > 1)
        {
            MessageBox.Show("한 번에 하나의 화면 보호기만 적용할 수 있습니다.", "AhBiYout Screen SaverCraft",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var item = items[0];
        if (!File.Exists(item.FullPath))
        {
            LoadItems();
            MessageBox.Show($"'{item.FileName}' 파일을 찾을 수 없습니다. 목록을 새로 고쳤습니다.",
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            ScreensaverInstaller.Apply(item.FullPath, item.IdleSeconds);
            LoadItems();
            MessageBox.Show(
                $"'{item.FileName}'을(를) 화면 보호기로 적용했습니다. 대기 시간은 {item.IdleSeconds}초입니다.\n\n" +
                "Windows 설정 > 개인 설정 > 잠금 화면 > 화면 보호기에서 확인할 수 있습니다.",
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"화면 보호기를 적용하지 못했습니다.\n\n{ex.Message}", "AhBiYout Screen SaverCraft",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("control.exe", "desk.cpl,,@screensaver")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Windows 화면 보호기 설정을 열지 못했습니다.\n\n{ex.Message}",
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = _allItems.Where(item => item.IsSelected).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("제거할 화면 보호기를 먼저 체크해 주세요.", "AhBiYout Screen SaverCraft",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var appliedSelected = selected.Any(item => item.IsApplied);
        var message = selected.Count == 1
            ? $"'{selected[0].FileName}'을(를) Windows 화면 보호기 목록에서 제거할까요?\n등록된 파일도 함께 삭제됩니다."
            : $"선택한 {selected.Count}개 항목을 Windows 화면 보호기 목록에서 제거할까요?\n등록된 파일도 함께 삭제됩니다.";
        if (appliedSelected)
            message += "\n현재 적용 중인 화면보호기라면 화면보호기 설정도 함께 해제됩니다.";
        if (MessageBox.Show(message, "AhBiYout Screen SaverCraft",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        if (!ScreensaverElevation.TryUnregister(
                selected.Select(item => item.FileName).ToList(), out var error))
        {
            // 일부만 지워졌을 수 있으므로 목록을 다시 읽어 실제 상태를 보여준다.
            LoadItems();
            MessageBox.Show($"화면 보호기를 제거하지 못했습니다.\n\n{error}", "AhBiYout Screen SaverCraft",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 제거한 항목이 현재 적용 중이었다면 화면보호기 설정도 해제한다.
        if (appliedSelected) ScreensaverInstaller.Remove();
        LoadItems();
        MessageBox.Show($"{selected.Count}개 항목을 Windows 화면 보호기 목록에서 제거했습니다.",
            "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RegisteredItem.IsSelected)) RefreshSummary();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private static bool SamePath(string fullPath, string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return false;
        var normalized = candidate.Trim().Trim('"').Trim();
        try
        {
            return string.Equals(Path.GetFullPath(fullPath), Path.GetFullPath(normalized),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
        catch (IOException) { return false; }
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1024 * 1024 => $"{bytes / 1024.0 / 1024.0:0.0} MB",
        >= 1024 => $"{bytes / 1024.0:0.0} KB",
        _ => $"{bytes} B"
    };

    private sealed class RegisteredItem : INotifyPropertyChanged
    {
        private bool _isSelected;

        public required string FileName { get; init; }
        public required string FullPath { get; init; }
        public required long SizeBytes { get; init; }
        public required DateTime LastWriteTimeUtc { get; init; }
        public required string ProjectName { get; init; }
        public required string ProjectVersion { get; init; }
        public required int IdleSeconds { get; init; }
        public bool IsApplied { get; init; }
        public string AppliedText => IsApplied ? "현재 적용 중" : string.Empty;

        public string Details
        {
            get
            {
                var manifest = string.IsNullOrWhiteSpace(ProjectName)
                    ? string.Empty
                    : string.IsNullOrWhiteSpace(ProjectVersion)
                        ? $"{ProjectName} · "
                        : $"{ProjectName} v{ProjectVersion} · ";
                return $"{manifest}{FormatSize(SizeBytes)} · {LastWriteTimeUtc.ToLocalTime():yyyy-MM-dd HH:mm} · " +
                       $"대기 {IdleSeconds}초";
            }
        }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
