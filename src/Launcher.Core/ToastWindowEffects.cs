using System;
using System.Runtime.InteropServices;

namespace Launcher.Core;

public static class ToastWindowEffects
{
    public const int GwlExStyle = -20;
    public const int WsExTransparent = 0x00000020;
    public const int WsExToolWindow = 0x00000080;
    public const int WsExNoActivate = 0x08000000;
    public const int PassThroughExStyle = WsExTransparent | WsExToolWindow | WsExNoActivate;
    public const uint WmNcHitTest = 0x0084;
    public const int HtTransparent = -1;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;

    public delegate IntPtr SubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, UIntPtr uIdSubclass, UIntPtr dwRefData);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, UIntPtr uIdSubclass, UIntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, UIntPtr uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    public static int WithPassThrough(int exStyle) => exStyle | PassThroughExStyle;

    public static bool IsPassThrough(int exStyle) => (exStyle & PassThroughExStyle) == PassThroughExStyle;

    public static bool ApplyNoActivate(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero || !OperatingSystem.IsWindows()) return false;
        try
        {
            var current = GetWindowLongPtr(hWnd, GwlExStyle).ToInt64();
            var updated = WithPassThrough(unchecked((int)current));
            if (updated != unchecked((int)current))
                SetWindowLongPtr(hWnd, GwlExStyle, new IntPtr(updated));
            return SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0,
                SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
        }
        catch
        {
            return false;
        }
    }

    public static IntPtr HitTestSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, UIntPtr uIdSubclass, UIntPtr dwRefData)
    {
        if (uMsg == WmNcHitTest) return new IntPtr(HtTransparent);
        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    public static bool InstallHitTestBypass(IntPtr hWnd, SubclassProc proc, UIntPtr id)
    {
        if (hWnd == IntPtr.Zero || !OperatingSystem.IsWindows()) return false;
        try
        {
            return SetWindowSubclass(hWnd, proc, id, UIntPtr.Zero);
        }
        catch
        {
            return false;
        }
    }

    public static bool RemoveHitTestBypass(IntPtr hWnd, SubclassProc proc, UIntPtr id)
    {
        if (hWnd == IntPtr.Zero || !OperatingSystem.IsWindows()) return false;
        try
        {
            return RemoveWindowSubclass(hWnd, proc, id);
        }
        catch
        {
            return false;
        }
    }
}
