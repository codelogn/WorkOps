using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using WinWork.UI.Services;

namespace WinWork.UI.Utils;

/// <summary>
/// One-liner helper to attach window-state tracking to any Window.
/// Resolves WindowStateService from the app's DI container.
/// </summary>
public static class WindowTracking
{
    /// <summary>
    /// Attaches position/size/state persistence to <paramref name="window"/> using
    /// <paramref name="key"/> as the stable identifier (e.g. "ToDo", "Notes").
    /// Safe to call in the window constructor — resolution happens lazily.
    /// </summary>
    public static void Track(Window window, string key)
    {
        if (window == null || string.IsNullOrWhiteSpace(key)) return;

        try
        {
            var svc = (App.Current as App)?.Services?.GetService<WindowStateService>();
            svc?.Track(window, key);
        }
        catch { /* don't let tracking failure prevent the window from opening */ }
    }
}
