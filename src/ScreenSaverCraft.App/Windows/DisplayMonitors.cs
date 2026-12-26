using System.Runtime.InteropServices;

namespace ScreenSaverCraft.App.Windows;

/// <summary>물리 모니터 하나의 표시 영역과 식별자.</summary>
/// <param name="Key">표시 장치 이름(예: \\.\DISPLAY1). 모니터별 설정의 키로 쓴다.</param>
public sealed record DisplayMonitor(
    string Key,
    string Label,
    int Left,
    int Top,
    int Width,
    int Height,
    bool IsPrimary)
{
    public bool HasBounds(int left, int top, int width, int height) =>
        Left == left && Top == top && Width == width && Height == height;
}

/// <summary>Win32 EnumDisplayMonitors로 연결된 모니터 목록을 조회한다.</summary>
public static class DisplayMonitors
{
    /// <summary>현재 연결된 모니터 목록. 조회에 실패하면 가상 화면 전체를 하나의 모니터로 돌려준다.</summary>
    public static IReadOnlyList<DisplayMonitor> Current()
    {
        var list = new List<DisplayMonitor>();
        try
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                (IntPtr hMonitor, IntPtr hdcMonitor, ref RECT monitorRect, IntPtr dwData) =>
            {
                var info = new MONITORINFOEX { cbSize = (uint)Marshal.SizeOf<MONITORINFOEX>() };
                if (!GetMonitorInfo(hMonitor, ref info)) return true;
                var key = (info.szDevice ?? string.Empty).Trim().ToUpperInvariant();
                if (key.Length == 0 || key.Length > 128) return true;
                var width = info.rcMonitor.Right - info.rcMonitor.Left;
                var height = info.rcMonitor.Bottom - info.rcMonitor.Top;
                if (width <= 0 || height <= 0) return true;
                var primary = (info.dwFlags & MONITORINFOF_PRIMARY) != 0;
                list.Add(new DisplayMonitor(key, $"{key} · {width}×{height}",
                    info.rcMonitor.Left, info.rcMonitor.Top, width, height, primary));
                return true;
            }, IntPtr.Zero);
        }
        catch
        {
            // 표시 설정 변경 직간의 일시적 실패는 가상 화면 fallback으로 넘긴다.
        }

        if (list.Count > 0) return list;

        var x = GetSystemMetrics(SM_XVIRTUALSCREEN);
        var y = GetSystemMetrics(SM_YVIRTUALSCREEN);
        var w = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        var h = GetSystemMetrics(SM_CYVIRTUALSCREEN);
        if (w <= 0 || h <= 0)
        {
            x = 0;
            y = 0;
            w = GetSystemMetrics(SM_CXSCREEN);
            h = GetSystemMetrics(SM_CYSCREEN);
        }
        return [new DisplayMonitor("VIRTUAL", $"VIRTUAL · {w}×{h}", x, y, w, h, true)];
    }

    private const uint MONITORINFOF_PRIMARY = 0x00000001;
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor,
        ref RECT lprcMonitor, IntPtr dwData);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip,
        MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
}
