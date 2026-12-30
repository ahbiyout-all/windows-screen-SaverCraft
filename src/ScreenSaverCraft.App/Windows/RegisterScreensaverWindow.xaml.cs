using ScreenSaverCraft.Core;
using System.Windows;

namespace ScreenSaverCraft.App.Windows;

/// <summary>
/// 화면 보호기 목록에 등록할 이름을 입력받고, 같은 프로젝트의 이전 등록본을 함께 정리할지 묻는다.
/// 입력하는 동안 실제로 만들어질 파일 이름을 미리 보여 주어 중복 이름을 피할 수 있게 한다.
/// </summary>
public partial class RegisterScreensaverWindow : Window
{
    private readonly int _previousCount;

    /// <summary>사용자가 입력한 이름(확장자 제외). 실제 파일 이름은 등록 직전에 다시 확인한다.</summary>
    public string DesiredName { get; private set; } = string.Empty;

    /// <summary>같은 프로젝트의 이전 등록본을 등록 성공 후 정리할지 여부.</summary>
    public bool CleanupPrevious => _previousCount > 0 && CleanupCheck.IsChecked == true;

    public RegisterScreensaverWindow(string projectName, int previousCount)
    {
        InitializeComponent();
        _previousCount = Math.Max(0, previousCount);

        NameInput.Text = string.IsNullOrWhiteSpace(projectName) ? "AhBiYout Screen SaverCraft" : projectName.Trim();
        if (_previousCount > 0)
        {
            CleanupCheck.Content = $"이전 등록본 {_previousCount}개도 함께 정리";
            CleanupCheck.Visibility = Visibility.Visible;
            CleanupCheck.IsChecked = true;
        }

        Loaded += (_, _) =>
        {
            NameInput.SelectAll();
            NameInput.Focus();
        };
        UpdatePreview();
    }

    private void NameInput_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        UpdatePreview();

    private void UpdatePreview()
    {
        if (PreviewText is null || ConfirmButton is null) return;
        var desired = NameInput.Text.Trim();
        var fileName = ScreensaverRegistration.CreateUniqueFileName(
            ScreensaverRegistration.SystemDirectory, desired);
        PreviewText.Text = desired.Length == 0
            ? "등록 파일 이름: 이름을 입력해 주세요."
            : $"등록 파일 이름: {fileName}";
        ConfirmButton.IsEnabled = desired.Length > 0;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        var desired = NameInput.Text.Trim();
        if (desired.Length == 0)
        {
            MessageBox.Show("등록할 이름을 입력해 주세요.", "AhBiYout Screen SaverCraft",
                MessageBoxButton.OK, MessageBoxImage.Information);
            NameInput.Focus();
            return;
        }

        DesiredName = desired;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
