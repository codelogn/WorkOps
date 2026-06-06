using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace WinWork.UI.Utils;

/// <summary>
/// Applies a display mode to a widget window.
/// Modes: "Topmost" (default) | "Normal" | "Desktop" (pinned behind desktop icons).
/// </summary>
public static class WidgetDisplayMode
{
    #region Win32

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private const int GWL_EXSTYLE    = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW  = 0x00040000;

    #endregion

    /// <summary>
    /// Normalizes a raw mode string to one of the three canonical values.
    /// Defaults to "Topmost" for unrecognized input.
    /// </summary>
    public static string Parse(string? raw) =>
        (raw?.Trim() ?? string.Empty).ToUpperInvariant() switch
        {
            "DESKTOP" => "Desktop",
            "NORMAL"  => "Normal",
            _         => "Topmost",
        };

    /// <summary>
    /// Applies the display mode to <paramref name="window"/> after it has been shown
    /// (i.e., its HWND exists). Safe to call from the UI thread.
    /// </summary>
    public static void Apply(Window window, string mode)
    {
        if (window == null) return;
        var canonical = Parse(mode);

        try
        {
            switch (canonical)
            {
                case "Normal":
                    ApplyNormal(window);
                    break;
                case "Desktop":
                    ApplyDesktop(window);
                    break;
                default: // "Topmost"
                    ApplyTopmost(window);
                    break;
            }
        }
        catch (Exception ex)
        {
            // Never let mode application crash the widget — fall back to Normal
            FileLogger.LogException(ex, $"WidgetDisplayMode.Apply({canonical}) failed, falling back to Normal");
            try { ApplyNormal(window); } catch { }
        }
    }

    private static void ApplyTopmost(Window window)
    {
        window.Topmost = true;
        window.ShowInTaskbar = false;
    }

    private static void ApplyNormal(Window window)
    {
        window.Topmost = false;
        window.ShowInTaskbar = true;
    }

    private static void ApplyDesktop(Window window)
    {
        // Find the WorkerW window that sits behind desktop icons.
        // If not found, fall back to Normal mode so the widget still shows.
        var workerW = GetDesktopWorkerW();
        if (workerW == IntPtr.Zero)
        {
            ApplyNormal(window);
            return;
        }

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            ApplyNormal(window);
            return;
        }

        // Parent the widget window to the desktop WorkerW so it renders behind icons
        SetParent(hwnd, workerW);
        window.Topmost = false;
        window.ShowInTaskbar = false;

        // Hide from Alt-Tab
        var style = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, (style | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW);
    }

    /// <summary>
    /// Locates the WorkerW window that hosts the desktop wallpaper layer.
    /// Returns IntPtr.Zero if it cannot be found (e.g., third-party shells).
    /// </summary>
    private static IntPtr GetDesktopWorkerW()
    {
        try
        {
            // The trick: send 0x052C to Progman, which forces it to spawn a WorkerW,
            // then walk children to find it.
            var progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return IntPtr.Zero;

            // Walk WorkerW siblings until we find one that has a SHELLDLL_DefView child
            IntPtr workerW = IntPtr.Zero;
            IntPtr current = IntPtr.Zero;

            while (true)
            {
                current = FindWindowEx(IntPtr.Zero, current, "WorkerW", null);
                if (current == IntPtr.Zero) break;

                var shellView = FindWindowEx(current, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (shellView != IntPtr.Zero)
                {
                    // The sibling WorkerW after this one is the one we want
                    workerW = FindWindowEx(IntPtr.Zero, current, "WorkerW", null);
                    break;
                }
            }

            return workerW;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }
}
