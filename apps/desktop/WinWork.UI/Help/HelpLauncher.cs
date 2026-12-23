using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using WinWork.UI.Utils;
using WinWork.UI.Views;

namespace WinWork.UI.Help;

/// <summary>
/// Shared entry point for the in-app Documentation / Help window.
/// </summary>
public static class HelpLauncher
{
    private static HelpWindow? _openWindow;

    public static void Show(string? topicId = null)
    {
        try
        {
            if (_openWindow != null)
            {
                if (!_openWindow.IsVisible)
                    _openWindow.Show();
                _openWindow.Activate();
                _openWindow.NavigateToTopic(topicId);
                return;
            }

            _openWindow = new HelpWindow();
            _openWindow.Closed += (_, _) => _openWindow = null;
            _openWindow.Show();
            _openWindow.NavigateToTopic(topicId);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "HelpLauncher.Show");
        }
    }

    public static async void ExecuteAction(string action)
    {
        try
        {
            var key = action.Trim().TrimStart('/');
            switch (key.ToLowerInvariant())
            {
                case "open-spreadsheet":
                    await Services.SpreadsheetLauncher.CreateAndOpenAsync();
                    break;

                case "open-todo-list":
                    OpenBulkTodo();
                    break;

                case "open-settings-interface":
                    OpenSettings("Interface");
                    break;

                case "open-settings-sync":
                    OpenSettings("RemoteApi");
                    break;

                case "open-startup-log":
                    OpenStartupLog();
                    break;

                default:
                    FileLogger.Log($"HelpLauncher: unknown action '{action}'");
                    break;
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, $"HelpLauncher.ExecuteAction:{action}");
        }
    }

    private static void OpenBulkTodo()
    {
        var services = (Application.Current as App)?.Services;
        if (services == null) return;
        var scope = services.CreateScope();
        var win = scope.ServiceProvider.GetService<BulkTodoWindow>();
        if (win == null)
        {
            scope.Dispose();
            return;
        }
        win.Closed += (_, _) => scope.Dispose();
        win.Show();
        win.Activate();
    }

    private static void OpenSettings(string category)
    {
        var win = new SettingsWindow();
        win.Show();
        win.Activate();
        win.Loaded += (_, _) =>
        {
            try { win.NavigateToCategory(category); }
            catch { }
        };
        // If already loaded, navigate immediately
        if (win.IsLoaded)
        {
            try { win.NavigateToCategory(category); }
            catch { }
        }
    }

    private static void OpenStartupLog()
    {
        var logPath = StartupSessionLogger.LatestLogPath;
        var folder = StartupSessionLogger.LogDirectory;
        Directory.CreateDirectory(folder);
        if (File.Exists(logPath))
        {
            Process.Start(new ProcessStartInfo { FileName = logPath, UseShellExecute = true });
        }
        else
        {
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
    }
}
