using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views;

/// <summary>
/// System-wide edge dock window — always-on-top, anchored to left screen edge.
/// Collapses to a thin 4px strip, expands to 240px on mouse hover.
/// </summary>
public partial class EdgeDockWindow : Window
{
    private bool _isExpanded;
    private bool _isPinned;
    private readonly double _collapsedWidth = 10;
    private readonly double _expandedWidth = 240;
    private readonly TimeSpan _animationDuration = TimeSpan.FromMilliseconds(200);
    private CancellationTokenSource? _searchCts;
    private bool _isSearching;
    private DockSearchResultsWindow? _searchResultsWindow;
    private DockFilterWindow? _filterWindow;
    private CancellationTokenSource? _collapseCts;
    private IDataChangeNotifier? _changeNotifier;

    public EdgeDockWindow()
    {
        InitializeComponent();
        WindowTracking.Track(this, "EdgeDock");
        ApplyConsistentStyling();
        PositionOnScreenEdge();
        Loaded += EdgeDockWindow_Loaded;
        SubscribeToDataChanges();
    }

    private void SubscribeToDataChanges()
    {
        _changeNotifier = (App.Current as App)?.Services?.GetService<IDataChangeNotifier>();
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged += OnLinkChanged;
    }

    private void OnLinkChanged(object? sender, LinkChangedEventArgs e)
    {
        // Any link create/update/delete may affect favorites/recent/pinned — refresh live.
        Dispatcher.BeginInvoke(new Action(() => RefreshData()));
    }

    private void ApplyConsistentStyling()
    {
        try
        {
            var settingsService = (App.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }
    }
    private void PositionOnScreenEdge()
    {
        // Position dock on the left edge of the primary screen
        var workArea = SystemParameters.WorkArea;
        Left = 0;
        Top = workArea.Top;
        Width = _expandedWidth + _collapsedWidth; // Max width (panel will animate inside)
        Height = workArea.Height;
    }

    private async void EdgeDockWindow_Loaded(object sender, RoutedEventArgs e)
    {
        DockPanel.Width = 0;

        var svc = (App.Current as App)?.Services?.GetService<WinWork.Core.Services.ISettingsService>();
        if (svc != null)
            _isPinned = await svc.GetSettingAsync<bool>("EdgeDockPinned") ?? false;

        if (_isPinned)
        {
            _isExpanded = true;
            DockPanel.Width = _expandedWidth;
            SetDockLabelsVisibility(Visibility.Visible);
        }

        await LoadFavoritesAndRecent();
        ApplyAppsFeatureGate();
    }

    /// <summary>See MainWindow.ApplyAppsFeatureGate — same gate, same reasoning, second surface.</summary>
    private void ApplyAppsFeatureGate()
    {
        var featureGate = (App.Current as App)?.Services?.GetService<IFeatureGateService>();
        bool appsEnabled = featureGate?.IsEnabled(WinWork.Core.Services.FeatureFlags.AppsAutomation) ?? true;
        if (!appsEnabled)
            DockAppsButton.Visibility = Visibility.Collapsed;
    }

    #region Expand / Collapse Animation

    private void Dock_MouseEnter(object sender, MouseEventArgs e)
    {
        // Cancel any pending collapse
        _collapseCts?.Cancel();

        if (_isExpanded) return;
        _isExpanded = true;

        var expandAnim = new DoubleAnimation(_expandedWidth, _animationDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        DockPanel.BeginAnimation(WidthProperty, expandAnim);

        // Show labels and extra content
        SetDockLabelsVisibility(Visibility.Visible);

        // Refresh data on expand
        _ = LoadFavoritesAndRecent();
    }

    private async void Dock_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_isPinned) return;
        if (!_isExpanded) return;

        // If search results or filter window is visible, delay collapse to allow mouse travel
        bool hasCompanionWindow = (_searchResultsWindow != null && _searchResultsWindow.IsVisible)
            || (_filterWindow != null && _filterWindow.IsVisible);
        if (hasCompanionWindow)
        {
            _collapseCts?.Cancel();
            _collapseCts = new CancellationTokenSource();
            var token = _collapseCts.Token;

            try
            {
                await Task.Delay(300, token);
            }
            catch (TaskCanceledException)
            {
                return; // Collapse was cancelled (mouse entered companion window or dock)
            }

            // Re-check: if mouse is now over any companion window, don't collapse
            if (_searchResultsWindow != null && _searchResultsWindow.IsVisible && _searchResultsWindow.IsMouseOver)
                return;
            if (_filterWindow != null && _filterWindow.IsVisible && _filterWindow.IsMouseOver)
                return;
        }

        CollapseDock();
    }

    private void CollapseDock()
    {
        if (!_isExpanded) return;
        _isExpanded = false;

        var collapseAnim = new DoubleAnimation(0, _animationDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        DockPanel.BeginAnimation(WidthProperty, collapseAnim);

        // Hide labels and extra content
        SetDockLabelsVisibility(Visibility.Collapsed);

        // Clear search when collapsing
        DockSearchBox.Text = string.Empty;
        HideSearchResultsWindow();
        HideFilterWindow();
    }

    private async void PinButton_Click(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        PinButton.Content = _isPinned ? "📍" : "📌";
        PinButton.ToolTip = _isPinned ? "Unpin dock" : "Pin dock open";

        var svc = (App.Current as App)?.Services?.GetService<WinWork.Core.Services.ISettingsService>();
        if (svc != null)
            await svc.SetSettingAsync("EdgeDockPinned", _isPinned);

        if (!_isPinned && !IsMouseOver)
            CollapseDock();
    }

    private void SetDockLabelsVisibility(Visibility visibility)
    {
        DockTitle.Visibility = visibility;
        PinButton.Visibility = visibility;
        if (visibility == Visibility.Visible)
        {
            PinButton.Content = _isPinned ? "📍" : "📌";
            PinButton.ToolTip = _isPinned ? "Unpin dock" : "Pin dock open";
        }
        DockSearchBorder.Visibility = visibility;
        DockHomeLbl.Visibility = visibility;
        DockHotclicksLbl.Visibility = visibility;
        DockHotNavsLbl.Visibility = visibility;
        DockTimesLbl.Visibility = visibility;
        DockToDoLbl.Visibility = visibility;
        DockTodoListLbl.Visibility = visibility;
        DockAppsLbl.Visibility = visibility;
        DockToolsLbl.Visibility = visibility;
        DockAddNewLbl.Visibility = visibility;
        DockSettingsLbl.Visibility = visibility;
        DockCloseLbl.Visibility = visibility;

        // Favorites & recent sections
        DockPinnedHeader.Visibility = visibility;
        DockPinnedList.Visibility = visibility;
        DockFavsHeader.Visibility = visibility;
        DockRecentHeader.Visibility = visibility;
        DockFavoritesList.Visibility = visibility;
        DockRecentList.Visibility = visibility;
    }

    #endregion

    #region Data Loading

    private async System.Threading.Tasks.Task LoadFavoritesAndRecent()
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services == null) return;

            using var scope = services.CreateScope();
            var linkService = scope.ServiceProvider.GetService<ILinkService>();
            if (linkService == null) return;

            var favorites = (await linkService.GetFavoritesAsync()).Take(8).ToList();
            var recent = (await linkService.GetRecentLinksAsync(8)).ToList();
            var pinned = (await linkService.GetByMenuPlacementAsync("Dock")).ToList();

            Dispatcher.Invoke(() =>
            {
                DockPinnedList.ItemsSource = pinned;
                DockFavoritesList.ItemsSource = favorites;
                DockRecentList.ItemsSource = recent;
            });
        }
        catch (Exception ex)
        {
        }
    }

    #endregion

    #region Navigation Click Handlers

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
                var win = new HotclicksWindow(vm);
                win.Topmost = true;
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
        // Reminders were merged into the unified "Tasks & Reminders" window.
        DockToDo_Click(sender, e);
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
            {
                app.ShowToolDock();
            }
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
            {
                _ = vm.AddLinkAsync(null);
            }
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
            var win = new SettingsWindow();
            win.Topmost = true;
            win.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ToggleDock_Click(object sender, RoutedEventArgs e)
    {
        var app = Application.Current as App;
        if (app == null) return;
        _ = app.SetWidgetControlBarVisibleAsync(!app.IsWidgetControlBarVisible);
    }

    private void DockClose_Click(object sender, RoutedEventArgs e)
    {
        // Hide the dock (don't close — allow re-opening from settings)
        Hide();

        // Persist the disabled state
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;
            if (settingsService != null)
            {
                _ = settingsService.SetSettingAsync("EdgeDockEnabled", false);
            }
        }
        catch { }
    }

    #endregion

    #region Favorites & Recent Click Handlers

    private async void DockPinnedItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is int linkId)
        {
            await OpenLinkById(linkId);
        }
    }

    private async void DockFavoriteItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is int linkId)
        {
            await OpenLinkById(linkId);
        }
    }

    private async void DockRecentItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is int linkId)
        {
            await OpenLinkById(linkId);
        }
    }

    private async System.Threading.Tasks.Task OpenLinkById(int linkId)
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow?.ViewModel is MainWindowViewModel vm)
            {
                await vm.OpenLinkByIdAsync(linkId);
            }
        }
        catch (Exception ex)
        {
        }
    }

    #endregion

    #region Search

    private DockSearchResultsWindow EnsureSearchResultsWindow()
    {
        if (_searchResultsWindow == null)
        {
            _searchResultsWindow = new DockSearchResultsWindow();
            _searchResultsWindow.Owner = this;
            _searchResultsWindow.ResultOpened += OnDockSearchResultOpened;

            // Keep dock expanded while mouse is over search results
            _searchResultsWindow.MouseEnter += (s, e) => _collapseCts?.Cancel();
            _searchResultsWindow.MouseLeave += SearchResultsWindow_MouseLeave;
        }
        return _searchResultsWindow;
    }

    private async void SearchResultsWindow_MouseLeave(object sender, MouseEventArgs e)
    {
        // If mouse went back to the dock, don't collapse
        if (IsMouseOver) return;

        // Small delay to allow moving back
        _collapseCts?.Cancel();
        _collapseCts = new CancellationTokenSource();
        var token = _collapseCts.Token;

        try
        {
            await Task.Delay(300, token);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        // Final check before collapsing
        if (IsMouseOver || (_searchResultsWindow != null && _searchResultsWindow.IsMouseOver))
            return;

        CollapseDock();
    }

    private void PositionSearchResultsWindow()
    {
        var win = EnsureSearchResultsWindow();
        // Position to the right of the expanded dock
        var dockRight = Left + _collapsedWidth + _expandedWidth;
        win.PositionNextToDock(dockRight, Top, Height);
    }

    private void HideSearchResultsWindow()
    {
        _searchCts?.Cancel();
        _isSearching = false;
        _searchResultsWindow?.Hide();
    }

    // ── Filter Window ──

    private async void DockFilterButton_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        try
        {
            var win = EnsureFilterWindow();
            PositionFilterWindow();
            win.Show();
            await win.LoadLinksAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Filter error: {ex.Message}\n\n{ex.StackTrace}", "DockFilter Debug", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DockFilterBorder_MouseEnter(object sender, MouseEventArgs e)
    {
        DockFilterBorder.Background = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    }

    private void DockFilterBorder_MouseLeave(object sender, MouseEventArgs e)
    {
        DockFilterBorder.Background = System.Windows.Media.Brushes.Transparent;
    }

    private DockFilterWindow EnsureFilterWindow()
    {
        if (_filterWindow == null)
        {
            _filterWindow = new DockFilterWindow();
            _filterWindow.Owner = this;
            _filterWindow.ResultOpened += OnSearchResultOpened;

            _filterWindow.MouseEnter += (s, e) => _collapseCts?.Cancel();
            _filterWindow.MouseLeave += FilterWindow_MouseLeave;
        }
        return _filterWindow;
    }

    private async void FilterWindow_MouseLeave(object sender, MouseEventArgs e)
    {
        if (IsMouseOver) return;

        _collapseCts?.Cancel();
        _collapseCts = new CancellationTokenSource();
        var token = _collapseCts.Token;

        try
        {
            await Task.Delay(300, token);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        if (IsMouseOver || (_filterWindow != null && _filterWindow.IsMouseOver))
            return;

        CollapseDock();
    }

    private void PositionFilterWindow()
    {
        var win = EnsureFilterWindow();
        var dockRight = Left + _collapsedWidth + _expandedWidth;
        win.PositionNextToDock(dockRight, Top, Height);
    }

    private void HideFilterWindow()
    {
        _filterWindow?.Hide();
    }

    private async void OnDockSearchResultOpened(SearchResultItemViewModel item)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services == null) return;

            var linkOpenerService = services.GetRequiredService<ILinkOpenerService>();
            var toolService = services.GetRequiredService<IToolService>();
            await item.ExecuteAsync(linkOpenerService, toolService);
        }
        catch (Exception ex)
        {
        }
    }

    private async void OnSearchResultOpened(Link link)
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow?.ViewModel is MainWindowViewModel vm)
            {
                await vm.LinkOpenerService.OpenAsync(link);
            }
        }
        catch (Exception ex)
        {
        }
    }

    private async void DockSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var searchText = DockSearchBox.Text?.Trim();

        // Cancel any pending search
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;

        if (string.IsNullOrEmpty(searchText))
        {
            HideSearchResultsWindow();
            return;
        }

        // Debounce: wait 250ms before searching
        try
        {
            await Task.Delay(250, token);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        await PerformSearchAsync(searchText, token);
    }

    private async Task PerformSearchAsync(string searchText, CancellationToken token)
    {
        _isSearching = true;
        var win = EnsureSearchResultsWindow();
        PositionSearchResultsWindow();
        win.ShowLoading(searchText);
        if (!win.IsVisible) win.Show();

        try
        {
            var services = (App.Current as App)?.Services;
            if (services == null) return;

            using var scope = services.CreateScope();
            var linkService = scope.ServiceProvider.GetService<ILinkService>();
            var toolService = scope.ServiceProvider.GetService<IToolService>();
            if (linkService == null || toolService == null) return;

            if (token.IsCancellationRequested) return;

            var linkTask = linkService.SearchLinksAsync(searchText);
            var toolTask = toolService.SearchToolsAsync(searchText, token);
            await Task.WhenAll(linkTask, toolTask);

            if (token.IsCancellationRequested) return;

            var resultViewModels = new List<SearchResultItemViewModel>();
            var linkResults = (await linkTask).Select(l => SearchResultItemViewModel.FromLink(l)).ToList();
            var toolResults = (await toolTask).Select(SearchResultItemViewModel.FromTool).ToList();

            if (linkResults.Count > 0)
            {
                resultViewModels.Add(SearchResultItemViewModel.CreateSection("Links"));
                resultViewModels.AddRange(linkResults);
            }

            if (toolResults.Count > 0)
            {
                resultViewModels.Add(SearchResultItemViewModel.CreateSection("Tools"));
                resultViewModels.AddRange(toolResults);
            }

            Dispatcher.Invoke(() =>
            {
                win.ShowResults(resultViewModels, searchText);
            });
        }
        catch (Exception ex)
        {
            Dispatcher.Invoke(() =>
            {
                win.ShowNoResults();
            });
        }
        finally
        {
            _isSearching = false;
        }
    }

    private void DockSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DockSearchBox.Text = string.Empty;
            HideSearchResultsWindow();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            _searchResultsWindow?.OpenSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            _searchResultsWindow?.SelectNext();
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            _searchResultsWindow?.SelectPrevious();
            e.Handled = true;
        }
    }

    #endregion

    /// <summary>
    /// Refresh favorites and recent data (call after changes).
    /// </summary>
    public async void RefreshData()
    {
        await LoadFavoritesAndRecent();
    }

    /// <summary>
    /// Override to prevent actual closing — just hide instead.
    /// </summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // If the app is shutting down, allow close
        if (Application.Current.ShutdownMode == ShutdownMode.OnExplicitShutdown ||
            !Application.Current.Windows.OfType<MainWindow>().Any())
        {
            if (_changeNotifier != null)
                _changeNotifier.LinkChanged -= OnLinkChanged;
            base.OnClosing(e);
            return;
        }

        // Otherwise just hide
        e.Cancel = true;
        Hide();
    }
}
