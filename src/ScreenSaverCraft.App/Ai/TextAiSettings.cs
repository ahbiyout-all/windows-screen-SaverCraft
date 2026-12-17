using ScreenSaverCraft.Core;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScreenSaverCraft.App.Ai;

/// <summary>
/// 사용자가 등록한 OpenAI 호환 텍스트 AI 설정.
/// API 키는 메모리에만 두고 디스크에는 DPAPI로 암호화해 저장한다.
/// </summary>
internal sealed class TextAiSettings
{
    public const string ProviderId = "text-custom";

    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string AuthHeader { get; set; } = "Authorization";
    public string AuthScheme { get; set; } = "Bearer";
    public double Temperature { get; set; } = 0.2;
    public int MaxTokens { get; set; } = 2048;

    [JsonIgnore]
    public string MaskedKey => string.IsNullOrEmpty(ApiKey)
        ? string.Empty
        : ApiKey.Length <= 4
            ? new string('•', 4)
            : ApiKey[..4] + new string('•', Math.Min(8, ApiKey.Length - 4));

    [JsonIgnore]
    public bool IsConfigured =>
        Enabled && IsValidEndpoint(Endpoint) && !string.IsNullOrWhiteSpace(Model) &&
        !string.IsNullOrWhiteSpace(ApiKey);

    public static bool IsValidEndpoint(string? endpoint) =>
        Uri.TryCreate(endpoint?.Trim(), UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    /// <summary>설정이 유효할 때만 회전 목록에 넣을 제공자를 만든다.</summary>
    public AiProvider? ToProvider()
    {
        if (!IsConfigured) return null;
        var model = Model.Trim();
        return new AiProvider(ProviderId, Endpoint.Trim(), model,
            "사용자 텍스트 AI (" + model + ")",
            new AiProviderProfile("사용자 지정", "OpenAI 호환 엔드포인트", AiPromptStyle.Balanced,
                Math.Clamp(Temperature, 0, 2), Math.Clamp(MaxTokens, 256, 8192)),
            ApiKey: ApiKey,
            AuthHeader: string.IsNullOrWhiteSpace(AuthHeader) ? "Authorization" : AuthHeader.Trim(),
            AuthScheme: AuthScheme?.Trim() ?? string.Empty);
    }

    public TextAiSettings Clone() => (TextAiSettings)MemberwiseClone();
}

/// <summary>텍스트 AI 설정을 DPAPI(현재 사용자)로 암호화해 저장한다.</summary>
internal static class TextAiSettingsStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("WindowsScreenSaverCraft.TextAi.v1");
    private static TextAiSettings? _current;

    public static string FilePath => Path.Combine(ProjectStore.AppDataRoot, "text-ai.bin");

    /// <summary>마지막으로 읽은 설정. 바꾸면 <see cref="Reload"/>를 호출한다.</summary>
    public static TextAiSettings Current => _current ??= Load().Settings;

    public static (TextAiSettings Settings, string? Warning) Load(string? filePath = null)
    {
        var path = filePath ?? FilePath;
        if (!File.Exists(path)) return (new TextAiSettings(), null);
        try
        {
            var protectedBytes = File.ReadAllBytes(path);
            var plain = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
            var settings = JsonSerializer.Deserialize<TextAiSettings>(plain) ?? new TextAiSettings();
            return (settings, null);
        }
        catch (CryptographicException)
        {
            return (new TextAiSettings(),
                "텍스트 AI 설정을 이 Windows 계정에서 복호화할 수 없습니다. 다시 입력해 주세요.");
        }
        catch (JsonException)
        {
            return (new TextAiSettings(), "텍스트 AI 설정 파일이 손상되었습니다. 다시 입력해 주세요.");
        }
        catch (IOException ex)
        {
            return (new TextAiSettings(), "텍스트 AI 설정을 읽지 못했습니다: " + ex.Message);
        }
    }

    public static void Save(TextAiSettings settings, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var path = filePath ?? FilePath;
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var plain = JsonSerializer.SerializeToUtf8Bytes(settings);
        var protectedBytes = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, protectedBytes);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            catch
            {
                // 다음 저장 때 덮어쓴다.
            }
        }
        _current = settings.Clone();
    }

    public static void Clear(string? filePath = null)
    {
        var path = filePath ?? FilePath;
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // 삭제하지 못해도 다음 저장 때 덮어쓴다.
        }
        _current = null;
    }

    public static void Reload() => _current = null;
}
