using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WinWork.UI.Utils;

/// <summary>
/// Applies the Windows 11 Mica system backdrop to a window. Unlike WPF's
/// <c>AllowsTransparency</c>, this keeps the native title bar and non-client chrome — DWM
/// composites the backdrop behind the client area, and the window only needs to stop painting
/// an opaque background itself for it to show through.
///
/// A window that never sets any pane's opacity below 1.0 still gets the backdrop applied; it
/// simply never becomes visible, since fully-opaque content on top hides it completely. That
/// keeps "does this window look transparent" entirely a function of per-pane appearance
/// (<see cref="WinWork.Core.Utils.ResolvedTerminalAppearance.Opacity"/>), not a window-level toggle.
/// </summary>
public static class DwmBackdrop
{
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMSBT_MAINWINDOW = 2;   // Mica

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>
    /// Enables Mica behind <paramref name="window"/>. Call once the window's HWND exists
    /// (e.g. from <c>SourceInitialized</c>). No-ops safely on Windows 10 or older Windows 11
    /// builds that predate the system-backdrop API, leaving the window's normal opaque
    /// background in place.
    /// </summary>
    public static void TryEnableMica(Window window)
    {
        if (Environment.OSVersion.Version.Build < 22000) return;

        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            int backdrop = DWMSBT_MAINWINDOW;
            int hr = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
            if (hr == 0)
                window.Background = Brushes.Transparent;
        }
        catch { /* an opaque window is a perfectly good fallback */ }
    }
}
