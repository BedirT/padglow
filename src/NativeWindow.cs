using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Padglow;

/// <summary>Window style tweaks for the flyout and pop-ups.</summary>
internal static class NativeWindow
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;  // keeps it out of Alt+Tab and the taskbar
    private const long WS_EX_NOACTIVATE = 0x08000000;  // never steals focus (from a game, for example)

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    private const long WS_EX_TRANSPARENT = 0x00000020; // mouse clicks pass through to the window below

    public static void MakeToolWindow(Window window, bool noActivate, bool clickThrough = false)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        long style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW;
        if (noActivate) style |= WS_EX_NOACTIVATE;
        if (clickThrough) style |= WS_EX_TRANSPARENT;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style));
    }
}
