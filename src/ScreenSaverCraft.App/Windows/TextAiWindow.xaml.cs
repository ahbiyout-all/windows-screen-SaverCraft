using ScreenSaverCraft.App.Ai;
using System.Globalization;
using System.Windows;

namespace ScreenSaverCraft.App.Windows;

/// <summary>OpenAI 호환 텍스트 AI 엔드포인트·모델·키를 등록한다.</summary>
public partial class TextAiWindow : Window
{
    private string _savedKey = string.Empty;

    public TextAiWindow()
    {
        InitializeComponent();
        var (settings, warning) = TextAiSettingsStore.Load();
        _savedKey = settings.ApiKey;
        EnabledCheck.IsChecked = settings.Enabled;
        EndpointBox.Text = settings.Endpoint;
        ModelBox.Text = settings.Model;
        AuthHeaderBox.Text = settings.AuthHeader;
        AuthSchemeBox.Text = settings.AuthScheme;
        TemperatureBox.Text = settings.Temperature.ToString("0.##", CultureInfo.InvariantCulture);
        MaxTokensBox.Text = settings.MaxTokens.ToString(CultureInfo.InvariantCulture);
        SavedKeyText.Text = _savedKey.Length == 0
            ? "저장된 키 없음"
            : "저장된 키: " + settings.MaskedKey + " (새 키를 입력하면 교체됩니다)";
        WarningText.Text = warning ?? string.Empty;
    }

    private void ClearKey_Click(object sender, RoutedEventArgs e)
    {
        _savedKey = string.Empty;
        KeyBox.Clear();
        SavedKeyText.Text = "저장된 키 없음";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var endpoint = EndpointBox.Text.Trim();
        var model = ModelBox.Text.Trim();
        var key = KeyBox.Password.Length > 0 ? KeyBox.Password : _savedKey;
        var enabled = EnabledCheck.IsChecked == true;
        if (enabled && !TextAiSettings.IsValidEndpoint(endpoint))
        {
            Warn("엔드포인트는 http:// 또는 https://로 시작하는 전체 주소여야 합니다.");
            return;
        }
        if (enabled && model.Length == 0)
        {
            Warn("모델 이름을 입력해 주세요.");
            return;
        }
        if (enabled && key.Length == 0)
        {
            Warn("API 키를 입력해 주세요. 키가 필요 없는 서버라면 인증 헤더를 비우고 키 없이 저장할 수 없으므로, 서버가 허용하는 임의 값을 입력하세요.");
            return;
        }
        if (!double.TryParse(TemperatureBox.Text.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var temperature) || temperature is < 0 or > 2)
        {
            Warn("온도는 0~2 사이의 숫자로 입력해 주세요.");
            return;
        }
        if (!int.TryParse(MaxTokensBox.Text.Trim(), out var maxTokens) || maxTokens is < 256 or > 8192)
        {
            Warn("최대 토큰은 256~8192 사이의 정수로 입력해 주세요.");
            return;
        }

        var settings = new TextAiSettings
        {
            Enabled = enabled,
            Endpoint = endpoint,
            Model = model,
            ApiKey = key,
            AuthHeader = AuthHeaderBox.Text.Trim(),
            AuthScheme = AuthSchemeBox.Text.Trim(),
            Temperature = temperature,
            MaxTokens = maxTokens
        };
        try
        {
            TextAiSettingsStore.Save(settings);
        }
        catch (Exception ex)
        {
            Warn("설정을 저장하지 못했습니다: " + ex.Message);
            return;
        }
        DialogResult = true;
    }

    private void Warn(string message) => WarningText.Text = message;
}
