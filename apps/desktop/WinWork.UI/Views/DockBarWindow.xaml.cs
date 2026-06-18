using System;
using System.ComponentModel;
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
    private GlobalSearchViewModel? _searchViewModel;

    public DockBarWindow(GlobalSearchViewModel? searchViewModel = null)
    {
        InitializeComponent();
        if (searchViewModel != null)
        {
            _searchViewModel = searchViewModel;
            DataContext = searchViewModel;
            searchViewModel.PropertyChanged += SearchViewModel_PropertyChanged;
        }
        WindowTracking.Track(this, "DockBar");
        Loaded += DockBarWindow_Loaded;
        Deactivated += OnDeactivated;
    }

    private void DockBarWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // WindowStateService restores position asynchronously in SourceInitialized.
        // Defer to Background priority so that async continuation (Normal priority) runs
        // first — if it restored a position Left will be non-NaN and we leave it alone;
        // if nothing was stored (first run / migration cleared it) we set bottom-right.
        Dispatcher.BeginInvoke(() =>
        {
            if (double.IsNaN(Left) || double.IsNaN(Top))
            {
                var work = SystemParameters.WorkArea;
                Left = work.Right  - ActualWidth  - 16;
                Top  = work.Bottom - ActualHeight - 16;
            }
        }, System.Windows.Threading.DispatcherPriority.Background);

        try
        {
            var svc = (App.Current as App)?.Services?.GetService<ISettingsService>();
            WindowStylingHelper.ApplyConsistentStyling(this, svc);
        }
        catch { }
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(
            () => { if (!IsActive) DockSearchPopup.IsOpen = false; },
            System.Windows.Threading.DispatcherPriority.Background);
    }

    private void SearchViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GlobalSearchViewModel.SearchResults))
        {
            DockSearchPopup.IsOpen =
                _searchViewModel != null &&
                _searchViewModel.SearchResults.Count > 0 &&
                !string.IsNullOrWhiteSpace(_searchViewModel.SearchText);
        }
        else if (e.PropertyName == nameof(GlobalSearchViewModel.SelectedResult) &&
                 _searchViewModel?.SelectedResult != null)
        {
            DockSearchList.ScrollIntoView(_searchViewModel.SelectedResult);
        }
    }

    private void DockSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                var toOpen = _searchViewModel?.SelectedResult ?? _searchViewModel?.GetFirstActionableResult();
                if (toOpen != null)
                    _searchViewModel?.OpenItemCommand.Execute(toOpen);
                else
                {
                    var query = DockSearchBox.Text?.Trim() ?? string.Empty;
                    if (!string.IsNullOrEmpty(query))
                        (App.Current as App)?.ShowGlobalSearch(query);
                }
                ClearSearch();
                e.Handled = true;
                break;
            case Key.Down:
                MoveSelection(+1);
                e.Handled = true;
                break;
            case Key.Up:
                MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Escape:
                ClearSearch();
                e.Handled = true;
                break;
        }
    }

    private void MoveSelection(int direction)
    {
        if (_searchViewModel == null || _searchViewModel.SearchResults.Count == 0) return;

        var results = _searchViewModel.SearchResults;
        int currentIndex = _searchViewModel.SelectedResult != null
            ? results.IndexOf(_searchViewModel.SelectedResult)
            : -1;

        int next = currentIndex + direction;
        while (next >= 0 && next < results.Count)
        {
            if (results[next].IsActionable)
            {
                _searchViewModel.SelectItem(results[next]);
                DockSearchList.ScrollIntoView(results[next]);
                return;
            }
            next += direction;
        }
    }

    private void DockSearchItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe &&
            fe.DataContext is SearchResultItemViewModel item &&
            item.IsActionable)
        {
            _searchViewModel?.OpenItemCommand.Execute(item);
            ClearSearch();
        }
    }

    private void ClearSearch()
    {
        if (_searchViewModel != null)
            _searchViewModel.SearchText = string.Empty;
        else
            DockSearchBox.Clear();
        DockSearchPopup.IsOpen = false;
    }

    private void Bar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject src && IsDescendantOf(DockSearchBorder, src))
        {
            DockSearchBox.Focus();
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private static bool IsDescendantOf(DependencyObject ancestor, DependencyObject? node)
    {
        while (node != null)
        {
            if (node == ancestor) return true;
            node = System.Windows.Media.VisualTreeHelper.GetParent(node)
                   ?? System.Windows.LogicalTreeHelper.GetParent(node);
        }
        return false;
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

    private void DockTodoList_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services != null)
            {
                var scope = services.CreateScope();
                var win = scope.ServiceProvider.GetService<BulkTodoWindow>();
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
            MessageBox.Show($"Failed to open ToDo List: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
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
