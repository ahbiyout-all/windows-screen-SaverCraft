using ScreenSaverCraft.Core;
using System.IO;
using System.Text.Json;

namespace ScreenSaverCraft.App.Themes;

/// <summary>선택한 앱 테마를 사용자 폴더의 작은 JSON 파일에 저장한다.</summary>
internal static class AppThemeStore
{
    private static string Path => System.IO.Path.Combine(ProjectStore.AppDataRoot, "app-theme.json");

    private sealed class StoredTheme
    {
        public string ThemeId { get; set; } = AppThemeCatalog.DarkId;
    }

    public static string LoadId()
    {
        try
        {
            if (!File.Exists(Path)) return AppThemeCatalog.DarkId;
            var stored = JsonSerializer.Deserialize<StoredTheme>(File.ReadAllText(Path));
            return AppThemeCatalog.Find(stored?.ThemeId).Id;
        }
        catch
        {
            return AppThemeCatalog.DarkId;
        }
    }

    public static void SaveId(string id)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            var stored = new StoredTheme { ThemeId = AppThemeCatalog.Find(id).Id };
            File.WriteAllText(Path, JsonSerializer.Serialize(stored));
        }
        catch
        {
            // 테마 저장 실패가 편집기 사용을 막지 않는다. 다음 실행에서는 다크로 시작한다.
        }
    }
}
