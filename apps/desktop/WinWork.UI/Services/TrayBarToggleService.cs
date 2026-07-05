using System;
using System.Windows;
using WinWork.Core.Interfaces;

namespace WinWork.UI.Services;

/// <summary>
/// Bridges the tray menu to the App-level bar windows, marshaling every
/// call onto the WPF dispatcher (the tray runs on a WinForms message loop).
/// </summary>
public class TrayBarToggleService : ITrayBarToggleService
{
    public bool IsControlBarVisible => OnDispatcher(app => app.IsWidgetControlBarVisible);

    public bool IsDockBarVisible => OnDispatcher(app => app.IsDockBarVisible);

    public void ToggleControlBar() => OnDispatcher(app => { app.ToggleWidgetControlBar(); return true; });

    public void ToggleDockBar() => OnDispatcher(app => { app.ToggleDockBar(); return true; });

    private static bool OnDispatcher(Func<App, bool> action)
    {
        if (Application.Current is not App app)
            return false;

        return app.Dispatcher.CheckAccess()
            ? action(app)
            : app.Dispatcher.Invoke(() => action(app));
    }
}
