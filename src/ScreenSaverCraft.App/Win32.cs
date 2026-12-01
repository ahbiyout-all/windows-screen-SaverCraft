using System.Runtime.InteropServices;

namespace ScreenSaverCraft.App;

internal static class Win32
{
    private const int GWL_STYLE = -16;
    private const long WS_CHILD = 0x40000000L;
    private const long WS_VISIBLE = 0x10000000L;
    private const long WS_POPUP = 0x80000000L;
    private const long WS_CAPTION = 0x00C00000L;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr child, IntPtr parent);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool MoveWindow(IntPtr hwnd, int x, int y, int width, int height, bool repaint);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);

    internal static bool TryGetClientSize(IntPtr hwnd, out int width, out int height)
    {
        width = height = 0;
        if (!GetClientRect(hwnd, out var rect)) return false;
        width = Math.Max(1, rect.Right - rect.Left);
        height = Math.Max(1, rect.Bottom - rect.Top);
        return true;
    }

    internal static void ResizeChild(IntPtr child, int width, int height) =>
        MoveWindow(child, 0, 0, width, height, true);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetParent(IntPtr hwnd);

    [DllImport("user32.dll")]
    internal static extern bool IsWindow(IntPtr hwnd);

    /// <summary>미리보기 창을 부모에 자식으로 붙인다. 실패하면 false를 반환한다.</summary>
    public static bool EmbedInto(IntPtr child, IntPtr parent)
    {
        if (child == IntPtr.Zero || parent == IntPtr.Zero) return false;

        var style = GetWindowLong(child, GWL_STYLE);
        var newStyle = (style & unchecked((int)~(WS_POPUP | WS_CAPTION))) | unchecked((int)(WS_CHILD | WS_VISIBLE));
        // SetWindowLong은 이전 스타일을 반환하므로 반환값 0으로 실패를 판정할 수 없다.
        // 아래에서 부모와 스타일을 되읽어 실제 임베드 성공 여부를 확정한다.
        SetWindowLong(child, GWL_STYLE, newStyle);
        SetParent(child, parent);

        // SetParent는 이전 부모가 없었을 때도 NULL을 반환할 수 있으므로 실제 부모로 확인한다.
        if (GetParent(child) != parent || ((uint)GetWindowLong(child, GWL_STYLE) & WS_CHILD) == 0)
            return false;

        if (TryGetClientSize(parent, out var width, out var height))
            MoveWindow(child, 0, 0, width, height, true);
        return true;
    }
}
