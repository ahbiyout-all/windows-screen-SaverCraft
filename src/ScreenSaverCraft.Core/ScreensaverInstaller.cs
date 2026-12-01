using Microsoft.Win32;
using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace ScreenSaverCraft.Core;

/// <summary>현재 설정. IdleFromFallback은 레지스트리에 값이 없어 600초를 대신 표시한 경우다.</summary>
public sealed record InstallStatus(bool Active, string? ScreenSaverPath, int IdleSeconds, bool IdleFromFallback = false);

/// <summary>현재 사용자의 화면보호기 설정을 읽고 쓴다.</summary>
public static class ScreensaverInstaller
{
    private const string DesktopKey = @"Control Panel\Desktop";
    private const string ScrnsaveExe = "SCRNSAVE.EXE";
    private const uint SpiSetScreenSaveActive = 0x0011;
    // SPI_SETSCREENSAVETIMEOUT = 0x000F. 0x0012는 SPI_GETGRIDGRANULARITY여서 session 값이 갱신되지 않았다.
    private const uint SpiSetScreenSaveTimeOut = 0x000F;
    private const uint SpifUpdateIniFile = 0x01;
    private const uint SpifSendChange = 0x02;

    public static InstallStatus GetStatus()
    {
        using var key = Registry.CurrentUser.OpenSubKey(DesktopKey, writable: false);
        var path = Convert.ToString(key?.GetValue(ScrnsaveExe), CultureInfo.InvariantCulture);
        var active = Convert.ToString(key?.GetValue("ScreenSaveActive"), CultureInfo.InvariantCulture) == "1";
        var timeout = Convert.ToString(key?.GetValue("ScreenSaveTimeOut"), CultureInfo.InvariantCulture);
        var hasIdle = int.TryParse(timeout, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed);
        return new InstallStatus(active, path, hasIdle ? parsed : 600, !hasIdle);
    }

    public static void Apply(string scrPath, int idleSeconds)
    {
        var fullPath = Path.GetFullPath(scrPath);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("화면보호기 파일을 찾을 수 없습니다.", fullPath);

        using var key = Registry.CurrentUser.OpenSubKey(DesktopKey, writable: true)
            ?? throw new InvalidOperationException("화면보호기 설정 레지스트리를 열 수 없습니다.");
        key.SetValue(ScrnsaveExe, fullPath, RegistryValueKind.String);
        key.SetValue("ScreenSaveActive", "1", RegistryValueKind.String);
        var idle = Math.Clamp(idleSeconds, 60, 86400);
        key.SetValue("ScreenSaveTimeOut", idle.ToString(CultureInfo.InvariantCulture), RegistryValueKind.String);
        // 레지스트리만 쓰면 현재 세션의 유효값과 제어판 표시가 갱신되지 않을 수 있다.
        // 원격/비대화형 세션에서는 SPI가 실패할 수 있으므로 영속 설정(레지스트리)은 유지한다.
        var flags = SpifUpdateIniFile | SpifSendChange;
        SystemParametersInfo(SpiSetScreenSaveActive, 1, IntPtr.Zero, flags);
        SystemParametersInfo(SpiSetScreenSaveTimeOut, (uint)idle, IntPtr.Zero, flags);
        BroadcastSettingChange();
    }

    /// <summary>
    /// 설치 제거용: 현재 지정된 화면보호기가 이 앱 설치 폴더에 있을 때만 해제한다.
    /// 사용자가 직접 지정한 다른 화면보호기는 건드리지 않는다.
    /// </summary>
    public static void RemoveIfOwned(string appDirectory)
    {
        // Control Panel/테마 도구가 경로를 따옴표나 공백으로 감싸 쓰는 경우가 있다.
        var path = GetStatus().ScreenSaverPath?.Trim().Trim('"').Trim();
        if (string.IsNullOrWhiteSpace(path)) return;
        // \\?\ 확장 경로 표기(긴 경로 우회 도구 등)도 일반 경로로 바꿔 비교한다.
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            path = @"\\" + path[8..];
        else if (path.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            path = path[4..];
        if (!Path.IsPathRooted(path)) return;

        string full;
        string root;
        try
        {
            full = Path.GetFullPath(path);
            root = Path.GetFullPath(appDirectory).TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        }
        catch (ArgumentException) { return; }
        catch (NotSupportedException) { return; }
        // PathTooLongException은 IOException 파생이라 위에서 잡히지 않는다.
        catch (IOException) { return; }
        catch (System.Security.SecurityException) { return; }

        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) Remove();
    }

    public static void Remove()
    {
        using var key = Registry.CurrentUser.OpenSubKey(DesktopKey, writable: true);
        if (key is null) return;
        key.SetValue("ScreenSaveActive", "0", RegistryValueKind.String);
        key.DeleteValue(ScrnsaveExe, throwOnMissingValue: false);
        // Apply와 마찬가지로 SPI 실패(비대화형 세션 등)는 레지스트리 변경을 무효화하지 않는다.
        SystemParametersInfo(SpiSetScreenSaveActive, 0, IntPtr.Zero, SpifUpdateIniFile | SpifSendChange);
        BroadcastSettingChange();
    }

    private static void BroadcastSettingChange()
    {
        SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Control Panel\\Desktop",
            0x0002, 2000, out _);
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam,
        uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
}
