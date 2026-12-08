using ScreenSaverCraft.App.MediaAi;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace ScreenSaverCraft.App.Windows;

/// <summary>사용자 API 키를 DPAPI 암호화 저장소에 등록·관리하는 창.</summary>
public partial class ApiKeysWindow : Window
{
    private readonly ApiKeyStore _store = new();
    private List<ApiKeyEntry> _entries;
    private string? _editingId;
    private CancellationTokenSource? _checkCancellation;

    public ApiKeysWindow()
    {
        InitializeComponent();
        _entries = _store.Load(out var warning);
        ProviderCombo.ItemsSource = Enum.GetValues<MediaProviderKind>().Select(ApiKeyEntry.ProviderName).ToList();
        ProviderCombo.SelectedIndex = 0;
        StorageText.Text = "저장 위치: " + ApiKeyStore.KeyFilePath;
        if (!string.IsNullOrWhiteSpace(warning)) StatusText.Text = warning;
        Closed += (_, _) => _checkCancellation?.Cancel();
        RefreshList();
        ClearForm();
    }

    public int RegisteredKeyCount => _entries.Count;

    private void RefreshList(string? selectId = null)
    {
        KeyList.ItemsSource = _entries.OrderBy(e => e.Provider).ThenBy(e => e.DisplayName).ToList();
        if (selectId is not null)
            KeyList.SelectedItem = _entries.FirstOrDefault(e => e.Id == selectId);
    }

    private void KeyList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (KeyList.SelectedItem is not ApiKeyEntry entry) return;
        _editingId = entry.Id;
        ProviderCombo.SelectedIndex = (int)entry.Provider;
        LabelBox.Text = entry.Label;
        KeyBox.Password = string.Empty;
        KeyBox.ToolTip = "비어 있으면 기존 키를 유지합니다.";
        ModelBox.Text = entry.Model;
        EndpointBox.Text = entry.Endpoint;
        MethodCombo.SelectedIndex = entry.UsePost ? 1 : 0;
        AuthCombo.SelectedIndex = (int)entry.Auth;
        AuthHeaderBox.Text = entry.AuthHeader;
        ResponseCombo.SelectedIndex = (int)entry.ResponseMode;
        ResponsePathBox.Text = entry.ResponsePath;
        CustomKindCombo.SelectedIndex = entry.CustomKind == MediaKind.Image ? 0 : 1;
        SaveKeyButton.Content = "수정 저장";
        DeleteButton.IsEnabled = true;
        StatusText.Text = $"'{entry.DisplayName}' 키를 불러왔습니다. 키 값은 다시 입력하지 않아도 됩니다.";
    }

    private void Provider_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProviderCombo.SelectedIndex < 0) return;
        var provider = (MediaProviderKind)ProviderCombo.SelectedIndex;
        CustomPanel.Visibility = provider == MediaProviderKind.Custom ? Visibility.Visible : Visibility.Collapsed;
        var isCustomEdit = provider == MediaProviderKind.Custom &&
                           KeyList.SelectedItem is ApiKeyEntry current && current.Provider == provider;
        if (isCustomEdit) return;
        var sample = new ApiKeyEntry { Provider = provider };
        ModelBox.Text = sample.DefaultModel(MediaKind.Image);
    }

    private void SaveKey_Click(object sender, RoutedEventArgs e)
    {
        if (ProviderCombo.SelectedIndex < 0)
        {
            StatusText.Text = "제공자를 선택해 주세요.";
            return;
        }

        var existing = _entries.FirstOrDefault(item => item.Id == _editingId);
        var provider = (MediaProviderKind)ProviderCombo.SelectedIndex;
        var typedKey = KeyBox.Password.Trim();
        var key = typedKey.Length > 0 ? typedKey : existing?.Key ?? string.Empty;
        if (provider != MediaProviderKind.Custom && string.IsNullOrEmpty(key))
        {
            StatusText.Text = "API 키를 입력해 주세요.";
            KeyBox.Focus();
            return;
        }

        var entry = existing ?? new ApiKeyEntry { Id = Guid.NewGuid().ToString("N") };
        entry.Provider = provider;
        entry.Label = LabelBox.Text.Trim();
        entry.Key = key;
        entry.Model = ModelBox.Text.Trim();
        entry.Endpoint = EndpointBox.Text.Trim();
        entry.UsePost = MethodCombo.SelectedIndex == 1;
        entry.Auth = (MediaAuthMode)Math.Clamp(AuthCombo.SelectedIndex, 0, 3);
        entry.AuthHeader = AuthHeaderBox.Text.Trim();
        entry.ResponseMode = (MediaResponseMode)Math.Clamp(ResponseCombo.SelectedIndex, 0, 2);
        entry.ResponsePath = ResponsePathBox.Text.Trim();
        entry.CustomKind = CustomKindCombo.SelectedIndex == 1 ? MediaKind.Video : MediaKind.Image;

        if (provider == MediaProviderKind.Custom)
        {
            if (!entry.Endpoint.Contains("{prompt}", StringComparison.Ordinal))
            {
                StatusText.Text = "사용자 정의 엔드포인트에는 {prompt} 자리표시자가 필요합니다.";
                EndpointBox.Focus();
                return;
            }
            if (!Uri.TryCreate(entry.Endpoint.Replace("{prompt}", "test").Replace("{model}", "test"),
                    UriKind.Absolute, out var uri) ||
                !uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                StatusText.Text = "엔드포인트는 http:// 또는 https:// 주소여야 합니다.";
                EndpointBox.Focus();
                return;
            }
            if (entry.ResponseMode != MediaResponseMode.Raw && string.IsNullOrEmpty(entry.ResponsePath))
            {
                StatusText.Text = "응답 경로를 입력해 주세요. 예: data.0.b64_json";
                ResponsePathBox.Focus();
                return;
            }
        }

        try
        {
            if (existing is null) _entries.Add(entry);
            _store.Save(_entries);
            RefreshList(entry.Id);
            ClearForm();
            StatusText.Text = $"'{entry.DisplayName}' 키를 {(existing is null ? "등록" : "수정")}했습니다. (총 {_entries.Count}개)";
        }
        catch (Exception ex)
        {
            StatusText.Text = "키를 저장하지 못했습니다: " + ex.Message;
        }
    }

    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        var existing = _entries.FirstOrDefault(item => item.Id == _editingId);
        if (existing is null && string.IsNullOrWhiteSpace(KeyBox.Password))
        {
            StatusText.Text = "확인할 키를 선택하거나 입력해 주세요.";
            return;
        }

        _checkCancellation?.Cancel();
        var source = new CancellationTokenSource();
        _checkCancellation = source;
        SetBusy(true, "키를 확인하는 중입니다...");
        StatusText.Text = "키를 확인하는 중입니다...";
        try
        {
            var provider = (MediaProviderKind)ProviderCombo.SelectedIndex;
            var probe = existing ?? new ApiKeyEntry();
            probe.Provider = provider;
            probe.Label = LabelBox.Text.Trim();
            probe.Key = KeyBox.Password.Trim().Length > 0 ? KeyBox.Password.Trim() : probe.Key;
            probe.Model = ModelBox.Text.Trim();
            probe.Endpoint = EndpointBox.Text.Trim();
            probe.UsePost = MethodCombo.SelectedIndex == 1;
            probe.Auth = (MediaAuthMode)Math.Clamp(AuthCombo.SelectedIndex, 0, 3);
            probe.AuthHeader = AuthHeaderBox.Text.Trim();
            probe.ResponseMode = (MediaResponseMode)Math.Clamp(ResponseCombo.SelectedIndex, 0, 2);
            probe.ResponsePath = ResponsePathBox.Text.Trim();
            probe.CustomKind = CustomKindCombo.SelectedIndex == 1 ? MediaKind.Video : MediaKind.Image;

            var service = new MediaGenerationService(store: _store);
            var result = await service.CheckAsync(probe, source.Token).ConfigureAwait(true);
            StatusText.Text = $"{result.Provider}: {result.Message}";
            RefreshList(probe.Id);
        }
        catch (OperationCanceledException) when (source.Token.IsCancellationRequested)
        {
            // 창을 닫으며 취소한 경우에는 UI를 갱신하지 않는다.
        }
        catch (Exception ex)
        {
            StatusText.Text = "연결 확인 실패: " + ex.Message;
        }
        finally
        {
            source.Dispose();
            if (ReferenceEquals(_checkCancellation, source)) _checkCancellation = null;
            if (!source.IsCancellationRequested) SetBusy(false);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (KeyList.SelectedItem is not ApiKeyEntry entry) return;
        if (MessageBox.Show($"'{entry.DisplayName}' 키를 삭제하시겠습니까?", "API 키 관리",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _entries.Remove(entry);
        try
        {
            _store.Save(_entries);
            RefreshList();
            ClearForm();
            StatusText.Text = $"'{entry.DisplayName}' 키를 삭제했습니다. (총 {_entries.Count}개)";
        }
        catch (Exception ex)
        {
            _entries.Add(entry);
            StatusText.Text = "키를 삭제하지 못했습니다: " + ex.Message;
        }
    }

    private void ClearForm()
    {
        _editingId = null;
        KeyList.SelectedItem = null;
        LabelBox.Text = string.Empty;
        KeyBox.Password = string.Empty;
        KeyBox.ToolTip = "API 키";
        ModelBox.Text = string.Empty;
        EndpointBox.Text = string.Empty;
        MethodCombo.SelectedIndex = 0;
        AuthCombo.SelectedIndex = 0;
        AuthHeaderBox.Text = "X-API-Key";
        ResponseCombo.SelectedIndex = 0;
        ResponsePathBox.Text = "data.0.b64_json";
        CustomKindCombo.SelectedIndex = 0;
        ProviderCombo.SelectedIndex = 0;
        SaveKeyButton.Content = "추가 / 수정";
        DeleteButton.IsEnabled = false;
    }

    private void SetBusy(bool busy, string? message = null)
    {
        SaveKeyButton.IsEnabled = !busy;
        CheckButton.IsEnabled = !busy;
        DeleteButton.IsEnabled = !busy && KeyList.SelectedItem is not null;
        BusyOverlay.SetBusy(busy, message);
        Cursor = busy ? System.Windows.Input.Cursors.Wait : System.Windows.Input.Cursors.Arrow;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
