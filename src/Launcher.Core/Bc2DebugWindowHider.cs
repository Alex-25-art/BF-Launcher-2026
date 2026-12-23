using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Launcher.Core;

internal static class Bc2DebugWindowHider
{
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    public static int HideAll()
    {
        var hidden = 0;
        try
        {
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd)) return true;
                var cls = new StringBuilder(64);
                if (GetClassName(hWnd, cls, cls.Capacity) == 0 || cls.ToString() != "ConsoleWindowClass") return true;
                var title = new StringBuilder(256);
                if (GetWindowText(hWnd, title, title.Capacity) == 0) return true;
                if (!title.ToString().StartsWith("Debug Window", StringComparison.OrdinalIgnoreCase)) return true;
                ShowWindow(hWnd, 0);
                hidden++;
                return true;
            }, IntPtr.Zero);
        }
        catch
        {
        }
        return hidden;
    }
}
