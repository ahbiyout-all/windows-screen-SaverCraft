using ScreenSaverCraft.App.Options;
using ScreenSaverCraft.Core;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace ScreenSaverCraft.App.Windows;

/// <summary>여러 템플릿을 일정 간격으로 순환하는 재생목록을 편집한다.</summary>
public partial class PlaylistWindow : Window
{
    private readonly ObservableCollection<TemplateInfo> _available = [];
    private readonly ObservableCollection<TemplateInfo> _playlist = [];

    public int PlaylistSeconds { get; private set; } = 30;
    public bool PlaylistShuffle { get; private set; }
    public IReadOnlyList<string> PlaylistTemplates => _playlist.Select(item => item.Id).ToArray();

    public PlaylistWindow(ScreenSaverProject project)
    {
        InitializeComponent();
        ArgumentNullException.ThrowIfNull(project);
        var selected = (project.PlaylistTemplates ?? [])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var info in TemplateCatalog.Items)
            (selected.Contains(info.Id) ? _playlist : _available).Add(info);
        AvailableList.ItemsSource = _available;
        PlaylistList.ItemsSource = _playlist;
        IntervalBox.Text = Math.Clamp(project.PlaylistSeconds, 5, 3600).ToString();
        ShuffleCheck.IsChecked = project.PlaylistShuffle;
    }

    private void Add_Click(object sender, RoutedEventArgs e) => Move(AvailableList, _available, _playlist);

    private void Remove_Click(object sender, RoutedEventArgs e) => Move(PlaylistList, _playlist, _available);

    private void AvailableList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        Move(AvailableList, _available, _playlist);

    private void PlaylistList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        Move(PlaylistList, _playlist, _available);

    private static void Move(ListBox source, ObservableCollection<TemplateInfo> from,
        ObservableCollection<TemplateInfo> to)
    {
        if (source.SelectedItem is not TemplateInfo info) return;
        from.Remove(info);
        to.Add(info);
    }

    private void Up_Click(object sender, RoutedEventArgs e) => Reorder(-1);

    private void Down_Click(object sender, RoutedEventArgs e) => Reorder(1);

    private void Reorder(int offset)
    {
        if (PlaylistList.SelectedItem is not TemplateInfo info) return;
        var index = _playlist.IndexOf(info);
        var target = index + offset;
        if (target < 0 || target >= _playlist.Count) return;
        _playlist.Move(index, target);
        PlaylistList.SelectedItem = info;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(IntervalBox.Text.Trim(), out var seconds) || seconds is < 5 or > 3600)
        {
            MessageBox.Show("전환 간격은 5~3600초 사이의 숫자로 입력해 주세요.",
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
            IntervalBox.Focus();
            return;
        }
        PlaylistSeconds = seconds;
        PlaylistShuffle = ShuffleCheck.IsChecked == true;
        DialogResult = true;
    }
}
