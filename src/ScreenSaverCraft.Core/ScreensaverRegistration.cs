using System;
using System.IO;

namespace ScreenSaverCraft.Core;

/// <summary>
/// Windows 화면 보호기 목록에 이 앱을 등록하거나 제거한다.
/// Windows 설정의 화면 보호기 콤보 상자는 시스템 폴더의 *.scr 파일을 나열하므로
/// 등록은 System32 폴더로의 복사를 뜻한다. 시스템 폴더에 쓰므로 관리자 권한이 필요하다.
/// </summary>
public static class ScreensaverRegistration
{
    /// <summary>화면 보호기 목록에 표시될 파일 이름.</summary>
    public const string FileName = "Windows Screen SaverCraft.scr";

    /// <summary>Windows 화면 보호기 목록에 표시되는 시스템 등록 경로.</summary>
    public static string SystemTargetPath => Path.Combine(Environment.SystemDirectory, FileName);

    /// <summary>시스템 폴더에 이 앱의 화면보호기가 등록되어 있는지 확인한다.</summary>
    public static bool IsRegistered() => IsRegistered(Environment.SystemDirectory);

    public static bool IsRegistered(string directory) => File.Exists(GetTargetPath(directory));

    /// <summary>현재 사용자의 시스템 폴더에 화면보호기를 등록한다(관리자 권한 필요).</summary>
    public static void Register(string sourceScrPath) => Register(sourceScrPath, Environment.SystemDirectory);

    /// <summary>
    /// 지정한 폴더에 화면보호기를 등록한다. 기존 등록본은 덮어쓴다.
    /// 복사가 끝난 뒤에만 대상 파일을 교체해, 중간 실패로 목록에 깨진 파일이 남지 않게 한다.
    /// </summary>
    public static void Register(string sourceScrPath, string directory)
    {
        var source = Path.GetFullPath(sourceScrPath);
        if (!File.Exists(source))
            throw new FileNotFoundException("등록할 화면보호기 파일을 찾을 수 없습니다.", source);

        var target = GetTargetPath(directory);
        if (string.Equals(source, Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;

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
    }

    /// <summary>현재 사용자의 시스템 폴더에서 등록을 제거한다(관리자 권한 필요).</summary>
    public static void Unregister() => Unregister(Environment.SystemDirectory);

    public static void Unregister(string directory)
    {
        var target = GetTargetPath(directory);
        if (File.Exists(target)) File.Delete(target);
    }

    public static string GetTargetPath(string directory) => Path.Combine(directory, FileName);

    /// <summary>레지스트리에 지정된 화면보호기 경로가 이 앱의 시스템 등록본인지 판단한다.</summary>
    public static bool IsRegisteredPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        // 제어판·테마 도구가 따옴표나 공백으로 감싸 쓰는 경우가 있다.
        var normalized = path.Trim().Trim('"').Trim();
        if (!Path.IsPathRooted(normalized)) return false;
        try
        {
            return string.Equals(Path.GetFullPath(normalized), Path.GetFullPath(SystemTargetPath),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
        catch (IOException) { return false; }
        catch (System.Security.SecurityException) { return false; }
    }
}
