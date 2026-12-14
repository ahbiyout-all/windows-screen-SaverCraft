using ScreenSaverCraft.Core;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;

namespace ScreenSaverCraft.App.Windows;

/// <summary>이 앱이 Windows 화면 보호기 목록(System32)에 등록한 항목을 골라 제거하는 창.</summary>
public partial class RegisteredScreensaversWindow : Window
{
    private readonly ObservableCollection<RegisteredItem> _items = [];
    private readonly string _directory = ScreensaverRegistration.SystemDirectory;

    public RegisteredScreensaversWindow()
    {
        InitializeComponent();
        RegisteredList.ItemsSource = _items;
        LoadItems();
    }

    private void LoadItems()
    {
        var appliedPath = ScreensaverInstaller.GetStatus().ScreenSaverPath;
        _items.Clear();
        foreach (var file in ScreensaverRegistration.GetRegisteredFiles(_directory))
        {
            _items.Add(new RegisteredItem
            {
                FileName = file.FileName,
                FullPath = file.FullPath,
                Details = $"{FormatSize(file.SizeBytes)} · {file.LastWriteTimeUtc.ToLocalTime():yyyy-MM-dd HH:mm}",
                IsApplied = SamePath(file.FullPath, appliedPath)
            });
        }

        SummaryText.Text = _items.Count == 0 ? "등록된 항목이 없습니다." : $"등록된 항목 {_items.Count}개";
        EmptyText.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items) item.IsSelected = true;
    }

    private void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = _items.Where(item => item.IsSelected).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("제거할 화면 보호기를 먼저 체크해 주세요.", "Windows Screen SaverCraft",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var appliedSelected = selected.Any(item => item.IsApplied);
        var message = selected.Count == 1
            ? $"'{selected[0].FileName}'을(를) Windows 화면 보호기 목록에서 제거할까요?\n등록된 파일도 함께 삭제됩니다."
            : $"선택한 {selected.Count}개 항목을 Windows 화면 보호기 목록에서 제거할까요?\n등록된 파일도 함께 삭제됩니다.";
        if (appliedSelected)
            message += "\n현재 적용 중인 화면보호기라면 화면보호기 설정도 함께 해제됩니다.";
        if (MessageBox.Show(message, "Windows Screen SaverCraft",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        if (!ScreensaverElevation.TryUnregister(
                selected.Select(item => item.FileName).ToList(), out var error))
        {
            // 일부만 지워졌을 수 있으므로 목록을 다시 읽어 실제 상태를 보여준다.
            LoadItems();
            MessageBox.Show($"화면 보호기를 제거하지 못했습니다.\n\n{error}", "Windows Screen SaverCraft",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 제거한 항목이 현재 적용 중이었다면 화면보호기 설정도 해제한다.
        if (appliedSelected) ScreensaverInstaller.Remove();
        LoadItems();
        MessageBox.Show($"{selected.Count}개 항목을 Windows 화면 보호기 목록에서 제거했습니다.",
            "Windows Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Information);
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
        public required string Details { get; init; }
        public bool IsApplied { get; init; }
        public string AppliedText => IsApplied ? "현재 적용 중" : string.Empty;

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
