using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace ScreenSaverCraft.App;

/// <summary>
/// Windows 화면 보호기 목록(System32)에 등록·제거할 때 관리자 권한이 필요하므로
/// 같은 실행 파일을 <c>runas</c>로 다시 띄워 작업만 수행하고 종료 코드로 결과를 받는다.
/// </summary>
internal static class ScreensaverElevation
{
    internal const string RegisterArgument = "--register-screensaver";
    internal const string UnregisterArgument = "--unregister-screensaver";

    /// <summary>등록 직후 같은 프로젝트의 이전 등록본을 지울 때 쓰는 인자 표식.</summary>
    internal const string RemoveArgument = "--remove";

    /// <summary>보조 프로세스가 실패했을 때 돌려주는 종료 코드.</summary>
    internal const int FailureExitCode = 1;

    /// <summary>ERROR_CANCELLED: 사용자가 UAC 확인 창에서 취소했다.</summary>
    private const int ErrorCancelled = 1223;

    public static bool TryRegister(string sourceScrPath, string fileName, out string error) =>
        TryRegister(sourceScrPath, fileName, Array.Empty<string>(), out error);

    /// <summary>
    /// 등록과 이전 등록본 정리를 한 번의 관리자 권한 요청으로 처리한다.
    /// 등록이 성공한 뒤에만 정리하므로 복사 실패로 기존 등록본을 잃지 않는다.
    /// </summary>
    public static bool TryRegister(
        string sourceScrPath, string fileName, IReadOnlyList<string> removeFileNames, out string error)
    {
        var arguments = $"{Quote(sourceScrPath)} {Quote(fileName)}";
        var candidates = removeFileNames
            .Where(name => !string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (candidates.Count > 0)
            arguments += " " + RemoveArgument + " " + string.Join(' ', candidates.Select(Quote));
        return TryRun(RegisterArgument, arguments, out error);
    }

    public static bool TryUnregister(IReadOnlyList<string> fileNames, out string error)
    {
        if (fileNames.Count == 0)
        {
            error = "제거할 화면보호기가 없습니다.";
            return false;
        }
        return TryRun(UnregisterArgument, string.Join(' ', fileNames.Select(Quote)), out error);
    }

    private static string Quote(string value) => $"\"{value.Replace("\"", string.Empty)}\"";

    /// <summary>
    /// 관리자 권한으로 다시 띄울 실행 파일을 고른다. 화면보호기(.scr)를 더블클릭해 편집기를 연 경우
    /// 셸 실행이 인자를 그대로 넘긴다고 보장할 수 없으므로 같은 폴더의 .exe를 우선 사용한다.
    /// </summary>
    private static string? ResolveHostExecutable()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(processPath) || !File.Exists(processPath)) return null;
        if (string.Equals(Path.GetExtension(processPath), ".scr", StringComparison.OrdinalIgnoreCase))
        {
            var directory = Path.GetDirectoryName(processPath);
            if (!string.IsNullOrEmpty(directory))
            {
                foreach (var name in new[] { "AhBiYout Screen SaverCraft.exe", "Windows Screen SaverCraft.exe" })
                {
                    var exe = Path.Combine(directory, name);
                    if (File.Exists(exe)) return exe;
                }
            }
        }
        return processPath;
    }

    private static bool TryRun(string argument, string extraArguments, out string error)
    {
        error = string.Empty;
        var exe = ResolveHostExecutable();
        if (exe is null)
        {
            error = "실행 파일 경로를 찾을 수 없습니다.";
            return false;
        }

        var arguments = string.IsNullOrEmpty(extraArguments) ? argument : $"{argument} {extraArguments}";
        try
        {
            var info = new ProcessStartInfo(exe, arguments)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory
            };
            using var process = Process.Start(info);
            if (process is null)
            {
                error = "관리자 권한 프로세스를 시작하지 못했습니다.";
                return false;
            }
            process.WaitForExit();
            if (process.ExitCode == 0) return true;
            error = "관리자 권한 작업이 실패했습니다. 오류 로그를 확인해 주세요.";
            return false;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            error = "관리자 권한 요청이 취소되었습니다.";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
