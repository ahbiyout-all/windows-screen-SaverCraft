using System.Text;
using System.Text.Json;

namespace ScreenSaverCraft.Core;

/// <summary>
/// 편집 중인 프로젝트를 주기적으로 임시 저장하고, 비정상 종료 뒤 복구할 수 있게 한다.
/// 미디어 자산은 이미 <see cref="ProjectStore.MediaDirectory"/>에 있으므로 설정 JSON만 저장한다.
/// </summary>
public static class DraftStore
{
    public const int MaxDraftBytes = 8 * 1024 * 1024;

    public static string DefaultPath => Path.Combine(ProjectStore.AppDataRoot, "autosave.ssproj.json");

    /// <summary>초안을 원자적으로 저장한다. 저장 도중 종료되어도 이전 초안이 남는다.</summary>
    public static void Save(ScreenSaverProject project, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        var target = Path.GetFullPath(path ?? DefaultPath);
        var directory = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var json = JsonSerializer.Serialize(project, ScreenSaverProject.JsonOptions);
        if (Encoding.UTF8.GetByteCount(json) > MaxDraftBytes)
            throw new InvalidDataException("자동 저장 초안이 너무 큽니다.");

        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, target, overwrite: true);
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
    }

    /// <summary>초안을 읽고 프로젝트 규칙으로 정규화한다. 없거나 손상되었으면 null.</summary>
    public static ScreenSaverProject? Load(string? path = null)
    {
        var target = path ?? DefaultPath;
        if (!File.Exists(target)) return null;
        try
        {
            var info = new FileInfo(target);
            if (info.Length <= 0 || info.Length > MaxDraftBytes) return null;
            var json = File.ReadAllText(target, Encoding.UTF8);
            var project = JsonSerializer.Deserialize<ScreenSaverProject>(json, ScreenSaverProject.JsonOptions);
            return project is null ? null : ProjectStore.Normalize(project);
        }
        catch
        {
            return null;
        }
    }

    public static DateTime? LastWriteTime(string? path = null)
    {
        var target = path ?? DefaultPath;
        return File.Exists(target) ? File.GetLastWriteTime(target) : null;
    }

    public static void Clear(string? path = null)
    {
        var target = path ?? DefaultPath;
        try
        {
            if (File.Exists(target)) File.Delete(target);
        }
        catch
        {
            // 삭제하지 못해도 다음 저장 때 덮어쓴다.
        }
    }
}
