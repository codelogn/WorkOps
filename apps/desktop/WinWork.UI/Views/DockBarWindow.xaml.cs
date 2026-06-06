using System;
using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views;

/// <summary>
/// Floating horizontal dock bar — a "toolbar" alternative to the left edge dock.
/// Draggable anywhere; its position is persisted via <see cref="WindowTracking"/>.
/// Buttons trigger the same actions as <see cref="EdgeDockWindow"/>.
/// </summary>
public partial class DockBarWindow : Window
{
    public DockBarWindow()
    {
        InitializeComponent();
        // Position + size persistence (drag anywhere → remembered next launch).
        WindowTracking.Track(this, "DockBar");
        Loaded += DockBarWindow_Loaded;
    }

    private void DockBarWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // If WindowTracking has no saved position yet, centre near the top of the screen.
        if (double.IsNaN(Left) || Left <= 0)
            Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2;
        if (double.IsNaN(Top) || Top <= 0)
            Top = 40;
    }

    private void Bar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    #region Navigation Click Handlers (mirror EdgeDockWindow)

    private void DockShowMain_Click(object sender, RoutedEventArgs e)
    {
        var mainWindow = Application.Current.MainWindow;
        if (mainWindow != null)
        {
            if (mainWindow.WindowState == WindowState.Minimized)
                mainWindow.WindowState = WindowState.Normal;
            mainWindow.Show();
            mainWindow.Activate();
        }
    }

    private void DockHotclicks_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow?.ViewModel is MainWindowViewModel mainVm)
            {
                var vm = new HotclicksViewModel(mainVm.LinkService, mainVm.LinkOpenerService);
                var win = new HotclicksWindow(vm) { Topmost = true };
                win.Show();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Hotclicks: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DockHotNavs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services != null)
            {
                var scope = services.CreateScope();
                var win = scope.ServiceProvider.GetService<HotNavsWindow>();
                if (win != null)
                {
                    win.Topmost = true;
                    win.Closed += (s, args) => scope.Dispose();
                    win.Show();
                }
                else
                {
                    scope.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open HotNavs: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DockTimes_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services != null)
            {
                var scope = services.CreateScope();
                var win = scope.ServiceProvider.GetService<TimesWindow>();
                if (win != null)
                {
                    win.Topmost = true;
                    win.Closed += (s, args) => scope.Dispose();
                    win.Show();
                }
                else
                {
                    scope.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Times: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DockToDo_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services != null)
            {
                var scope = services.CreateScope();
                var win = scope.ServiceProvider.GetService<ToDoWindow>();
                if (win != null)
                {
                    win.Topmost = true;
                    win.Closed += (s, args) => scope.Dispose();
                    win.Show();
                }
                else
                {
                    scope.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open ToDo: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DockApps_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services != null)
            {
                var scope = services.CreateScope();
                var win = scope.ServiceProvider.GetRequiredService<Apps.AppsManagementWindow>();
                win.Topmost = true;
                win.Closed += (s, args) => scope.Dispose();
                win.Show();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Apps: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DockTools_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Application.Current is App app)
                app.ShowToolDock();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Tools: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DockAddNew_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow?.ViewModel is MainWindowViewModel vm)
                _ = vm.AddLinkAsync(null);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Add New: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DockSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var win = new SettingsWindow { Topmost = true };
            win.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DockClose_Click(object sender, RoutedEventArgs e)
    {
        // Hide and persist the disabled state so it doesn't reappear next launch.
        Hide();
        try
        {
            var settingsService = (App.Current as App)?.Services?.GetService<ISettingsService>();
            if (settingsService != null)
                _ = settingsService.SetHorizontalDockEnabledAsync(false);
        }
        catch { }
    }

    #endregion
}
