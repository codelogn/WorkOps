using System;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Toolkit.Uwp.Notifications;
using WinWork.UI;
using WinWork.UI.Utils;

namespace WinWork.UI.Notifications;

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
[Guid("7A938BA7-4671-4CDD-97D8-6F8861F8A6D2")]
public sealed class ToastNotificationActivator : NotificationActivator
{
    public override void OnActivated(string arguments, NotificationUserInput userInput, string appUserModelId)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                if (Application.Current?.MainWindow is MainWindow mainWindow)
                {
                    if (!mainWindow.IsVisible)
                    {
                        mainWindow.Show();
                    }

                    if (mainWindow.WindowState == WindowState.Minimized)
                    {
                        mainWindow.WindowState = WindowState.Normal;
                    }

                    mainWindow.Activate();
                    mainWindow.Topmost = true;
                    mainWindow.Topmost = false;
                    mainWindow.Focus();
                }
            });
        }
        catch (Exception ex)
        {
            try
            {
                FileLogger.LogException(ex, "Toast activation handler failed");
            }
            catch
            {
                System.Diagnostics.Debug.WriteLine($"Toast activation handler failed: {ex}");
            }
        }
    }
}
