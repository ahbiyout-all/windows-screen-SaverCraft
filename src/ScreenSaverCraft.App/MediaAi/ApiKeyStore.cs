using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScreenSaverCraft.Core;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>
/// 사용자 API 키를 Windows DPAPI(현재 사용자)로 암호화해 로컬에 보관한다.
/// 평문은 디스크에 쓰지 않으며, 다른 Windows 계정이나 다른 PC에서는 복호화할 수 없다.
/// </summary>
internal sealed class ApiKeyStore : IApiKeyStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("WindowsScreenSaverCraft.MediaKeys.v1");
    private readonly string _filePath;

    public ApiKeyStore(string? filePath = null) => _filePath = filePath ?? KeyFilePath;

    public static string KeyFilePath => Path.Combine(ProjectStore.AppDataRoot, "media-keys.bin");

    public List<ApiKeyEntry> Load(out string? warning)
    {
        warning = null;
        if (!File.Exists(_filePath)) return [];

        try
        {
            var protectedBytes = File.ReadAllBytes(_filePath);
            var plain = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
            var entries = JsonSerializer.Deserialize<List<ApiKeyEntry>>(plain);
            return entries ?? [];
        }
        catch (CryptographicException)
        {
            warning = "키 파일을 이 Windows 사용자 계정에서 복호화할 수 없습니다. 키를 다시 등록해 주세요.";
            return [];
        }
        catch (JsonException)
        {
            warning = "키 파일 형식이 손상되었습니다. 키를 다시 등록해 주세요.";
            return [];
        }
        catch (IOException ex)
        {
            warning = "키 파일을 읽지 못했습니다: " + ex.Message;
            return [];
        }
    }

    public void Save(IReadOnlyList<ApiKeyEntry> entries)
    {
        ProjectStore.EnsureDirectories();
        var plain = JsonSerializer.SerializeToUtf8Bytes(entries);
        var protectedBytes = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
        var temp = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, protectedBytes);
            File.Move(temp, _filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
