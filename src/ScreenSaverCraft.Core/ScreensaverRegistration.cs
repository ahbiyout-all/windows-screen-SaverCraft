using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ScreenSaverCraft.Core;

/// <summary>시스템 폴더에 등록된 이 앱의 화면보호기 한 건.</summary>
public sealed record RegisteredScreensaver(string FileName, string FullPath, long SizeBytes, DateTime LastWriteTimeUtc);

/// <summary>
/// Windows 화면 보호기 목록에 이 앱을 등록하거나 제거한다.
/// Windows 설정의 화면 보호기 콤보 상자는 시스템 폴더의 *.scr 파일을 나열하므로
/// 등록은 System32 폴더로의 복사를 뜻한다. 시스템 폴더에 쓰므로 관리자 권한이 필요하다.
/// </summary>
public static class ScreensaverRegistration
{
    /// <summary>기본 등록 파일 이름. 구 명칭 등록본도 패키지 표식으로 함께 인식한다.</summary>
    public const string FileName = "AhBiYout Screen SaverCraft.scr";

    private const string Extension = ".scr";
    private const string DefaultBaseName = "AhBiYout Screen SaverCraft";
    private const int MaxBaseNameLength = 60;

    // Windows에 기본 포함된 화면보호기. 목록에 표시하거나 제거 대상으로 삼지 않는다.
    private static readonly string[] BuiltInFileNames =
    [
        "Mystify.scr",
        "Bubbles.scr",
        "Photoscreensaver.scr",
        "Ribbons.scr",
        "scrnsave.scr",
        "ssText3d.scr"
    ];

    private static readonly HashSet<string> BuiltIns =
        new(BuiltInFileNames, StringComparer.OrdinalIgnoreCase);

    public static string SystemDirectory => Environment.SystemDirectory;

    /// <summary>기본 이름 등록본의 시스템 폴더 경로.</summary>
    public static string SystemTargetPath => Path.Combine(SystemDirectory, FileName);

    /// <summary>Windows 기본 화면보호기 이름인지 확인한다.</summary>
    public static bool IsBuiltIn(string fileName) => BuiltIns.Contains(Path.GetFileName(fileName));

    /// <summary>
    /// 등록에 사용할 새 파일 이름을 만든다. 프로젝트 이름을 기본으로 하고,
    /// 같은 이름이 이미 있으면 "이름 (2).scr"처럼 번호를 붙여 기존 등록본을 덮어쓰지 않는다.
    /// </summary>
    public static string CreateUniqueFileName(string directory, string? desiredName)
    {
        var baseName = SanitizeBaseName(desiredName);
        var candidate = baseName + Extension;
        for (var index = 2; File.Exists(Path.Combine(directory, candidate)) || IsBuiltIn(candidate); index++)
        {
            if (index > 999)
            {
                // 번호가 모두 찼다면 시간을 붙여 충돌 가능성을 사실상 없앤다.
                return $"{baseName} {DateTime.Now:yyyyMMdd-HHmmss}{Extension}";
            }
            candidate = $"{baseName} ({index}){Extension}";
        }
        return candidate;
    }

    /// <summary>현재 사용자의 시스템 폴더에 이 앱의 화면보호기가 등록되어 있는지 확인한다.</summary>
    public static bool IsRegistered() => IsRegistered(SystemDirectory);

    public static bool IsRegistered(string directory) => GetRegisteredFiles(directory).Count > 0;

    /// <summary>이 앱이 등록한 화면보호기만 나열한다. Windows 기본 화면보호기는 제외한다.</summary>
    public static IReadOnlyList<RegisteredScreensaver> GetRegisteredFiles(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            return Array.Empty<RegisteredScreensaver>();

        var files = new List<RegisteredScreensaver>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*" + Extension))
            {
                var name = Path.GetFileName(path);
                if (IsBuiltIn(name) || !ScrPacker.HasEmbeddedPackage(path)) continue;
                try
                {
                    var info = new FileInfo(path);
                    files.Add(new RegisteredScreensaver(name, path, info.Length, info.LastWriteTimeUtc));
                }
                catch (IOException) { /* 다른 프로세스가 잠근 파일은 건너뛴다. */ }
                catch (UnauthorizedAccessException) { /* 접근 불가 항목은 건너뛴다. */ }
            }
        }
        catch (DirectoryNotFoundException) { return Array.Empty<RegisteredScreensaver>(); }
        catch (UnauthorizedAccessException) { return Array.Empty<RegisteredScreensaver>(); }
        catch (IOException) { return Array.Empty<RegisteredScreensaver>(); }

        files.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(left.FileName, right.FileName));
        return files;
    }

    /// <summary>이 앱이 등록한 화면보호기 중 지정한 프로젝트에서 만든 항목만 돌려준다.</summary>
    public static IReadOnlyList<RegisteredScreensaver> GetRegisteredFilesForProject(
        string directory, string? projectId, string? projectName)
    {
        var files = GetRegisteredFiles(directory);
        if (files.Count == 0) return files;

        var id = projectId?.Trim() ?? string.Empty;
        var name = projectName?.Trim() ?? string.Empty;
        if (id.Length == 0 && name.Length == 0) return Array.Empty<RegisteredScreensaver>();

        var matched = new List<RegisteredScreensaver>();
        foreach (var file in files)
        {
            var summary = ProjectStore.TryReadPackageSummary(file.FullPath);
            if (summary is null) continue;
            if (summary.HasProjectId)
            {
                if (id.Length > 0 && string.Equals(summary.ProjectId, id, StringComparison.OrdinalIgnoreCase))
                    matched.Add(file);
            }
            else if (name.Length > 0 && string.Equals(summary.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                // 1.32.0 이하 패키지는 프로젝트 식별자가 없어 이름이 같은 항목을 같은 프로젝트로 본다.
                matched.Add(file);
            }
        }
        return matched;
    }

    /// <summary>
    /// 등록 직후 정리할 같은 프로젝트의 이전 등록본 이름을 돌려준다. 방금 등록할 이름은 제외한다.
    /// </summary>
    public static IReadOnlyList<string> GetCleanupFileNames(
        string directory, string? projectId, string? projectName, string? keepFileName)
    {
        var keep = keepFileName?.Trim() ?? string.Empty;
        return GetRegisteredFilesForProject(directory, projectId, projectName)
            .Select(file => file.FileName)
            .Where(name => keep.Length == 0 || !string.Equals(name, keep, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>현재 사용자의 시스템 폴더에 화면보호기를 새 이름으로 등록한다(관리자 권한 필요).</summary>
    public static string Register(string sourceScrPath) =>
        Register(sourceScrPath, SystemDirectory, CreateUniqueFileName(SystemDirectory, Path.GetFileNameWithoutExtension(sourceScrPath)));

    /// <summary>
    /// 지정한 폴더에 화면보호기를 지정한 이름으로 등록한다.
    /// 복사가 끝난 뒤에만 대상 파일을 교체해, 중간 실패로 목록에 깨진 파일이 남지 않게 한다.
    /// </summary>
    public static string Register(string sourceScrPath, string directory, string fileName)
    {
        var source = Path.GetFullPath(sourceScrPath);
        if (!File.Exists(source))
            throw new FileNotFoundException("등록할 화면보호기 파일을 찾을 수 없습니다.", source);

        var name = ValidateFileName(fileName);
        var target = Path.Combine(directory, name);
        if (string.Equals(source, Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return target;

        Directory.CreateDirectory(directory);
        var staging = target + ".new";
        try
        {
            File.Copy(source, staging, overwrite: true);
            File.Move(staging, target, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(staging)) File.Delete(staging); } catch { /* 임시 파일 정리 실패는 무시 */ }
        }
        return target;
    }

    /// <summary>
    /// 이 앱이 만든 화면보호기만 삭제한다. 이름이 Windows 기본 화면보호기이거나
    /// 파일 끝에 이 앱의 패키지 표식이 없으면 삭제하지 않는다.
    /// </summary>
    public static bool TryDelete(string directory, string fileName)
    {
        var name = ValidateFileName(fileName);
        var target = Path.Combine(directory, name);
        if (!File.Exists(target)) return false;
        if (!ScrPacker.HasEmbeddedPackage(target)) return false;
        File.Delete(target);
        return true;
    }

    public static string GetTargetPath(string directory, string fileName) => Path.Combine(directory, fileName);

    /// <summary>레지스트리에 지정된 화면보호기 경로가 이 앱이 시스템 폴더에 등록한 것인지 판단한다.</summary>
    public static bool IsRegisteredPath(string? path) => IsRegisteredPath(path, SystemDirectory);

    public static bool IsRegisteredPath(string? path, string directory)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        // 제어판·테마 도구가 따옴표나 공백으로 감싸 쓰는 경우가 있다.
        var normalized = path.Trim().Trim('"').Trim();
        // \\?\ 확장 경로 표기도 일반 경로로 바꿔 비교한다.
        if (normalized.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            normalized = @"\\" + normalized[8..];
        else if (normalized.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[4..];
        if (!Path.IsPathRooted(normalized)) return false;

        try
        {
            var full = Path.GetFullPath(normalized);
            var parent = Path.GetDirectoryName(full);
            var root = Path.GetFullPath(directory);
            if (!string.Equals(
                    parent?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase))
                return false;
            return !IsBuiltIn(Path.GetFileName(full)) && ScrPacker.HasEmbeddedPackage(full);
        }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
        catch (IOException) { return false; }
        catch (System.Security.SecurityException) { return false; }
    }

    private static string ValidateFileName(string fileName)
    {
        var name = Path.GetFileName(fileName);
        if (!string.Equals(name, fileName, StringComparison.Ordinal) ||
            !name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("화면보호기 파일 이름이 올바르지 않습니다.", nameof(fileName));
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("화면보호기 파일 이름에 사용할 수 없는 문자가 있습니다.", nameof(fileName));
        if (IsBuiltIn(name))
            throw new InvalidOperationException("Windows 기본 화면보호기 이름은 사용할 수 없습니다.");
        return name;
    }

    private static string SanitizeBaseName(string? desiredName)
    {
        var trimmed = (desiredName ?? string.Empty).Trim();
        // 대화상자에서 확장자까지 입력해도 "이름.scr.scr"이 되지 않게 한다.
        if (trimmed.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^Extension.Length];
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder();
        foreach (var ch in trimmed)
            builder.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);

        var result = builder.ToString().Trim().TrimEnd('.', ' ').TrimStart('.', ' ');
        if (result.Length == 0) result = DefaultBaseName;
        if (result.Length > MaxBaseNameLength) result = result[..MaxBaseNameLength].TrimEnd('.', ' ');
        return result.Length == 0 ? DefaultBaseName : result;
    }
}
