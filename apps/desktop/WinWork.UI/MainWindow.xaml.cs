using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Reflection;
using WinWork.UI.ViewModels;
using WinWork.UI.Controls;
using WinWork.UI.Views;
using WinWork.UI.Utils;
using WinWork.Core.Interfaces;
using WinWork.Models;
using System.ComponentModel;
using System.Drawing;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;
using System;
using System.Collections.ObjectModel;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;

namespace WinWork.UI
{

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    // Enable mouse wheel scrolling for left navigation area
    private void LinksTreeScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var scrollViewer = sender as ScrollViewer;
        if (scrollViewer != null)
        {
            if (e.Delta != 0)
            {
                scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - e.Delta / 3.0);
                e.Handled = true;
            }
        }
    }
    public MainWindowViewModel ViewModel => (MainWindowViewModel)DataContext;

    public MainWindow()
    {
        InitializeComponent();
        SetWindowIcon();
        // Apply saved background color via WindowStylingHelper for consistency with all windows
        try
        {
            var vm = this.DataContext as MainWindowViewModel;
            var settings = vm?.SettingsService;
            WindowStylingHelper.ApplyModernChrome(this);
            WindowStylingHelper.ApplyConsistentStyling(this, settings);
        }
        catch { }
        // Defer appending version until content is rendered (ViewModel Title binding is applied)
        this.ContentRendered += (s, e) => AppendVersionToTitle();
        this.DataContextChanged += MainWindow_DataContextChanged;
        
        // Override closing behavior to minimize to tray instead of exiting app
        this.Closing += MainWindow_Closing;
        
        // Load apps for Go to App dropdown
        this.Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await LoadGoToAppMenuAsync();
    }

    private async System.Threading.Tasks.Task LoadGoToAppMenuAsync()
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services == null) return;

            using var scope = services.CreateScope();
            var appService = scope.ServiceProvider.GetService<WinWork.Core.Interfaces.IAppService>();
            if (appService == null) return;

            var menuApps = await appService.GetMenuAppsAsync();
            var appsList = menuApps.Where(a => a.ShowInMenu && a.IsActive).ToList();
            
            // Add placeholder item
            var placeholder = new WinWork.Models.App { Name = "Go to App...", Icon = "🚀" };
            appsList.Insert(0, placeholder);
            
            GoToAppComboBox.ItemsSource = appsList;
            GoToAppComboBox.SelectedIndex = 0;
        }
        catch
        {
            // Silently fail if apps not available yet
        }
    }

    private async void GoToApp_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (GoToAppComboBox.SelectedItem is WinWork.Models.App selectedApp && 
            selectedApp.Id > 0) // Skip placeholder
        {
            try
            {
                var services = (App.Current as App)?.Services;
                if (services == null) return;

                using var scope = services.CreateScope();
                var appService = scope.ServiceProvider.GetRequiredService<WinWork.Core.Interfaces.IAppService>();
                
                var result = await appService.ExecuteAppAsync(selectedApp.Id);
                
                if (result.Success)
                {
                    MessageBox.Show(
                        $"App '{selectedApp.Name}' executed successfully!",
                        "Success",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(
                        $"App execution failed:\n{result.ErrorMessage}",
                        "Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to execute app:\n{ex.Message}", 
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                // Reset to placeholder
                GoToAppComboBox.SelectedIndex = 0;
            }
        }
    }

    public MainWindow(MainWindowViewModel viewModel) : this()
    {
        DataContext = viewModel;
        // Subscribe to dialog requests
        viewModel.LinkDialogRequested += OnLinkDialogRequested;
    }

    private void SetWindowIcon()
    {
        try
        {
            // Load icon from embedded resource or application icon
            var iconUri = new Uri("pack://application:,,,/winwork-logo.ico");
            this.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(iconUri);
        }
        catch
        {
            // Fallback: try to get the application icon
            try
            {
                var iconHandle = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
                if (iconHandle != null)
                {
                    this.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        iconHandle.Handle,
                        System.Windows.Int32Rect.Empty,
                        System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                }
            }
            catch
            {
                // If all fails, leave default icon
            }
        }
    }

    // Windows message handling for single instance communication
    [DllImport("user32.dll")]
    private static extern uint RegisterWindowMessage(string lpString);
    
    private static readonly uint WM_WINWORK_SHOW = RegisterWindowMessage("WM_WINWORK_SHOW_MAIN_WINDOW");

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        
        // Add hook to handle custom messages
        HwndSource source = PresentationSource.FromVisual(this) as HwndSource;
        source?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_WINWORK_SHOW)
        {
            // Another instance is requesting to show this window
            try
            {
                // Show and activate the window
                if (!IsVisible)
                {
                    Show();
                }
                
                // Restore if minimized
                if (WindowState == WindowState.Minimized)
                {
                    WindowState = WindowState.Normal;
                }
                
                // Bring to front and activate
                Activate();
                Focus();
                
                handled = true;
            }
            catch { }
        }
        
        return IntPtr.Zero;
    }

    #region Window Controls

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            // Double-click to maximize/restore
            ToggleMaximize();
        }
        else if (e.ChangedButton == MouseButton.Left)
        {
            // Single click to drag
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized 
            ? WindowState.Normal 
            : WindowState.Maximized;
            
        var maximizeButton = this.FindName("MaximizeButton") as Button;
        if (maximizeButton != null)
        {
            maximizeButton.Tag = WindowState == WindowState.Maximized ? "🗗" : "🗖";
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ExitButton_Click(object sender, RoutedEventArgs e)
    {
        // Fully exit the application including system tray
        Application.Current.Shutdown();
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // Cancel the closing and hide the window instead to minimize to tray
        e.Cancel = true;
        this.Hide();
        
        // Optional: Show a balloon tip to let user know the app is still running
        try
        {
            var app = App.Current as App;
            var services = app?.Services;
            if (services != null)
            {
                var hotNavsTray = services.GetService<WinWork.Core.Services.HotNavsTrayService>();
                if (hotNavsTray != null)
                {
                    // Use reflection to access the private _notifyIcon field and show balloon tip
                    var trayField = typeof(WinWork.Core.Services.HotNavsTrayService)
                        .GetField("_notifyIcon", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var notifyIcon = trayField?.GetValue(hotNavsTray) as System.Windows.Forms.NotifyIcon;
                    notifyIcon?.ShowBalloonTip(2000, "WinWork", "Application minimized to system tray", System.Windows.Forms.ToolTipIcon.Info);
                }
            }
        }
        catch { }
    }

    private void HotNavs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services != null)
            {
                // Create a scope so scoped services (DbContext) are tied to the window lifetime
                var scope = services.CreateScope();
                var win = scope.ServiceProvider.GetService(typeof(WinWork.UI.Views.HotNavsWindow)) as WinWork.UI.Views.HotNavsWindow;
                if (win != null)
                {
                    // Dispose the scope when the window closes
                    win.Closed += (s, args) => scope.Dispose();
                    win.Show();
                }
                else
                {
                    scope.Dispose();
                }
            }
        }
        catch { }
    }

    private void Times_Click(object sender, RoutedEventArgs e)
    {
        // Reminders were merged into the unified "Tasks & Reminders" window.
        ToDo_Click(sender, e);
    }

    private void ToDo_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Debug.WriteLine("ToDo_Click: Button clicked");
            
            var services = (App.Current as App)?.Services;
            if (services == null)
            {
                System.Diagnostics.Debug.WriteLine("ToDo_Click: Services is null");
                MessageBox.Show("Service container not available", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            System.Diagnostics.Debug.WriteLine("ToDo_Click: Creating scope");
            var scope = services.CreateScope();
            
            try
            {
                System.Diagnostics.Debug.WriteLine("ToDo_Click: Getting ToDoWindow from DI");
                var win = scope.ServiceProvider.GetService<WinWork.UI.Views.ToDoWindow>();
                
                if (win == null)
                {
                    System.Diagnostics.Debug.WriteLine("ToDo_Click: ToDoWindow is null - attempting to get required service");
                    win = scope.ServiceProvider.GetRequiredService<WinWork.UI.Views.ToDoWindow>();
                }
                
                System.Diagnostics.Debug.WriteLine("ToDo_Click: ToDoWindow retrieved successfully");
                
                // Handle edit requests from the ToDo window
                win.EditRequested += async (s, editArgs) =>
                {
                    var mainVm = DataContext as MainWindowViewModel;
                    if (mainVm != null)
                    {
                        await mainVm.EditLinkById(editArgs.LinkId);
                    }
                };

                // Handle new ToDo requests - trigger AddLinkAsync which will open the link dialog
                win.NewToDoRequested += (s, args) =>
                {
                    var mainVm = DataContext as MainWindowViewModel;
                    if (mainVm != null)
                    {
                        // Call AddLinkAsync with null parent to create a root-level ToDo item
                        _ = mainVm.AddLinkAsync(null);
                    }
                };
                
                // Dispose the scope when the window closes
                win.Closed += (s, args) => scope.Dispose();
                
                System.Diagnostics.Debug.WriteLine("ToDo_Click: Showing window");
                win.Show();
            }
            catch (Exception innerEx)
            {
                System.Diagnostics.Debug.WriteLine($"ToDo_Click: Error creating window: {innerEx.Message}");
                System.Diagnostics.Debug.WriteLine($"ToDo_Click: Stack trace: {innerEx.StackTrace}");
                scope.Dispose();
                MessageBox.Show($"Failed to open ToDo window:\n{innerEx.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ToDo_Click: Outer exception: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"ToDo_Click: Stack trace: {ex.StackTrace}");
            MessageBox.Show($"Error opening ToDo window:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void TodoList_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services == null) return;

            var scope = services.CreateScope();
            var win = scope.ServiceProvider.GetService<WinWork.UI.Views.BulkTodoWindow>();
            if (win != null)
            {
                win.ViewModel.DataChanged += async (s, args) =>
                {
                    var mainVm = DataContext as MainWindowViewModel;
                    if (mainVm != null)
                    {
                        await mainVm.LoadLinksAsync();
                        await mainVm.LoadFavoritesAndRecentAsync();
                    }
                };
                win.Closed += (s, args) => scope.Dispose();
                win.Show();
            }
            else
            {
                scope.Dispose();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open ToDo List:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Apps_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services == null)
            {
                MessageBox.Show("Service container not available", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var scope = services.CreateScope();
            
            try
            {
                var win = scope.ServiceProvider.GetRequiredService<WinWork.UI.Views.Apps.AppsManagementWindow>();
                
                // Dispose the scope when the window closes
                win.Closed += (s, args) => scope.Dispose();
                
                win.Show();
            }
            catch (Exception innerEx)
            {
                scope.Dispose();
                MessageBox.Show($"Failed to open Apps Management window:\n{innerEx.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Apps Management window:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    #endregion

    /// <summary>
    /// Append version information to the window title. Uses AssemblyInformationalVersion when available,
    /// otherwise falls back to AssemblyName.Version.
    /// </summary>
    private void AppendVersionToTitle()
    {
        try
        {
            var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            string? infoVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            string version = !string.IsNullOrWhiteSpace(infoVersion)
                ? infoVersion!
                : assembly.GetName().Version?.ToString() ?? "0.0.0";

            // Make sure we don't duplicate the version if it's already present
            var baseTitle = this.Title ?? string.Empty;
            if (!baseTitle.Contains(version, StringComparison.OrdinalIgnoreCase))
            {
                // Prepend a 'v' if the version looks like a numeric version
                var displayVersion = version.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? version : $"v{version}";
                this.Title = string.IsNullOrWhiteSpace(baseTitle) ? $"WinWork - {displayVersion}" : $"{baseTitle} - {displayVersion}";
            }
        }
        catch
        {
            // Don't let version display failures block the app
        }
    }

    private void MainWindow_DataContextChanged(object? sender, DependencyPropertyChangedEventArgs e)
    {
        // If the new DataContext is the view model, subscribe to Title changes so we can re-append version
        if (e.NewValue is MainWindowViewModel vm)
        {
            vm.PropertyChanged += Vm_PropertyChanged;
            // Ensure version is appended after view model may have set Title
            AppendVersionToTitle();
            // Apply saved appearance (background color & opacity) now that DataContext/SettingsService is available
            ApplySavedAppearance(vm);
        }
    }

    // Apply saved background color and opacity when SettingsService is available on the view model
    private void ApplySavedAppearance(MainWindowViewModel? vm)
    {
        try
        {
            var settings = vm?.SettingsService;
            if (settings != null)
            {
                try
                {
                    var bgColor = settings.GetBackgroundColorAsync().GetAwaiter().GetResult();
                    if (!string.IsNullOrWhiteSpace(bgColor))
                    {
                        var conv = new System.Windows.Media.BrushConverter();
                        var brush = conv.ConvertFromString(bgColor ?? "") as System.Windows.Media.Brush;
                        if (brush != null && MainBorder != null) 
                        {
                            MainBorder.Background = brush;
                        }
                    }
                }
                catch { }

                try
                {
                    var opacityVal = settings.GetBackgroundOpacityAsync().GetAwaiter().GetResult();
                    if (opacityVal >= 10 && opacityVal <= 100)
                    {
                        this.Opacity = opacityVal / 100.0;
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    private void Vm_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.Title))
        {
            // Re-append version whenever ViewModel.Title changes
            AppendVersionToTitle();
        }
    }

    #region Action Handlers

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.ExportDataCommand?.Execute(null);
        }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.ImportDataCommand?.Execute(null);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var settingsWindow = new Views.SettingsWindow();
        settingsWindow.Owner = this;
        settingsWindow.ShowDialog();
    }

    private void AiChat_Click(object sender, RoutedEventArgs e)
    {
        int? linkId = null;
        string? linkName = null;
        if (DataContext is MainWindowViewModel vm && vm.SelectedLink != null)
        {
            linkId = vm.SelectedLink.Link.Id;
            linkName = vm.SelectedLink.Link.Name;
        }

        var chatWindow = linkId != null
            ? new Views.ChatWindow(linkId, linkName)
            : new Views.ChatWindow();
        chatWindow.Owner = this;
        chatWindow.Show();
    }

    #region Sidebar Handlers

    private bool _sidebarExpanded = false;

    private void QuickAccess_Click(object sender, RoutedEventArgs e)
    {
        if (_sidebarExpanded)
        {
            HideSidebar();
        }
        else
        {
            ShowSidebar();
        }
    }

    private void ShowSidebar()
    {
        _sidebarExpanded = true;
        SidebarPanel.Visibility = Visibility.Visible;
        SetSidebarLabelsVisibility(Visibility.Visible);
    }

    private void HideSidebar()
    {
        _sidebarExpanded = false;
        SidebarPanel.Visibility = Visibility.Collapsed;
        SetSidebarLabelsVisibility(Visibility.Collapsed);
    }

    private void Sidebar_MouseLeave(object sender, MouseEventArgs e)
    {
        HideSidebar();
    }

    private void SetSidebarLabelsVisibility(Visibility visibility)
    {
        SidebarSearchBox.Visibility = visibility;
        SidebarHomeLbl.Visibility = visibility;
        SidebarHotclicksLbl.Visibility = visibility;
        SidebarHotNavsLbl.Visibility = visibility;
        SidebarTimesLbl.Visibility = visibility;
        SidebarToDoLbl.Visibility = visibility;
        SidebarTodoListLbl.Visibility = visibility;
        SidebarAppsLbl.Visibility = visibility;
        SidebarFavsLbl.Visibility = visibility;
        SidebarRecentLbl.Visibility = visibility;
        SidebarExportLbl.Visibility = visibility;
        SidebarImportLbl.Visibility = visibility;
        SidebarSettingsLbl.Visibility = visibility;
        SidebarExitLbl.Visibility = visibility;
    }

    private void SidebarHome_Click(object sender, RoutedEventArgs e)
    {
        // Clear search and focus tree view
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.SearchText = string.Empty;
        }
        var treeView = FindName("LinksTreeView") as TreeView;
        treeView?.Focus();
    }

    private void SidebarFavorites_Click(object sender, RoutedEventArgs e)
    {
        // Scroll to or highlight the favorites bar — just focus on it
        // For now, generate a simple message letting user know
        var favBar = FindName("SidebarPanel") as Border;
        if (DataContext is MainWindowViewModel vm && vm.FavoriteLinks?.Count > 0)
        {
            // Open the first favorite as a quick action
            _ = vm.OpenLinkByIdAsync(vm.FavoriteLinks[0].Id);
        }
    }

    private void SidebarRecent_Click(object sender, RoutedEventArgs e)
    {
        // Toggle the recent popup
        RecentPopup.IsOpen = !RecentPopup.IsOpen;
    }

    private void SidebarSearchBox_GotFocus(object sender, RoutedEventArgs e)
    {
        // Ensure sidebar stays expanded while search box has focus
    }

    #endregion

    #region Favorites & Recent Handlers

    private async void FavoriteItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is int linkId && DataContext is MainWindowViewModel viewModel)
        {
            await viewModel.OpenLinkByIdAsync(linkId);
        }
    }

    private async void FavoriteItem_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is int linkId && DataContext is MainWindowViewModel viewModel)
        {
            var menu = new ContextMenu();
            menu.Style = (Style)FindResource("DarkContextMenuStyle");

            var editItem = new MenuItem { Header = "✏️ Edit", Style = (Style)FindResource("DarkMenuItemStyle") };
            editItem.Click += async (s, args) => await viewModel.EditLinkById(linkId);
            menu.Items.Add(editItem);

            var unfavItem = new MenuItem { Header = "⭐ Remove from Favorites", Style = (Style)FindResource("DarkMenuItemStyle") };
            unfavItem.Click += async (s, args) => await viewModel.ToggleFavoriteAsync(linkId);
            menu.Items.Add(unfavItem);

            menu.IsOpen = true;
            e.Handled = true;
        }
    }

    private void RecentDropdown_Click(object sender, RoutedEventArgs e)
    {
        RecentPopup.IsOpen = !RecentPopup.IsOpen;
    }

    private async void RecentItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is int linkId && DataContext is MainWindowViewModel viewModel)
        {
            RecentPopup.IsOpen = false;
            await viewModel.OpenLinkByIdAsync(linkId);
        }
    }

    #endregion

    private void Hotclicks_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is MainWindowViewModel mainVm)
            {
                var linkService = mainVm.LinkService;
                var opener = mainVm.LinkOpenerService;

                var vm = new HotclicksViewModel(linkService, opener);
                var win = new Views.HotclicksWindow(vm) { Owner = this };
                win.Show();
            }
        }
        catch (System.Exception ex)
        {
            MessageBox.Show($"Failed to open Hotclicks: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    #endregion

    #region Tree View Event Handlers

    private void LinksTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is MainWindowViewModel viewModel && e.NewValue is LinkTreeItemViewModel selectedItem)
        {
            viewModel.SelectedLink = selectedItem;
        }
    }

    private async void LinksTreeView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel && viewModel.SelectedLink != null)
        {
            await viewModel.HandleItemDoubleClick(viewModel.SelectedLink);
        }
    }

    private void LinksTreeView_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Find the TreeViewItem that was right-clicked
        var treeViewItem = FindParent<TreeViewItem>(e.OriginalSource as DependencyObject);
        if (treeViewItem != null)
        {
            // Select the item when right-clicking
            treeViewItem.Focus();
            treeViewItem.IsSelected = true;
            
            // Update the view model's selected link
            if (DataContext is MainWindowViewModel viewModel && treeViewItem.DataContext is LinkTreeItemViewModel linkItem)
            {
                viewModel.SelectedLink = linkItem;
            }
        }
    }

    // Helper method to find parent of specific type
    private static T? FindParent<T>(DependencyObject? child) where T : DependencyObject
    {
        if (child == null) return null;

        var parentObject = VisualTreeHelper.GetParent(child);
        if (parentObject == null) return null;

        if (parentObject is T parent)
            return parent;

        return FindParent<T>(parentObject);
    }



    private async void LinkTree_ItemDoubleClicked(object sender, LinkTreeItemViewModel e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            await viewModel.HandleItemDoubleClick(e);
        }
    }

    private void LinkTree_ItemRightClicked(object sender, LinkTreeItemViewModel e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.SelectedLink = e;
        }
    }

    private async Task LinkTree_ItemDropped(object sender, Controls.DragDropEventArgs e)
    {
        // Handle drag and drop operations
        if (e.DropData?.GetDataPresent(typeof(LinkTreeItemViewModel)) != true) return;
        
        var draggedItem = e.DropData.GetData(typeof(LinkTreeItemViewModel)) as LinkTreeItemViewModel;
        var targetItem = e.TargetItem;
        
        if (draggedItem == null || DataContext is not MainWindowViewModel viewModel) return;
        
        // Prevent dropping on self
        if (draggedItem == targetItem) return;
        
        // Prevent dropping on own child (infinite loop prevention)
        if (IsChildOf(targetItem, draggedItem)) return;
        
        try
        {
            // Determine new parent ID and desired sort order based on drop target
            int? newParentId = null;
            int? desiredSortOrder = null;

            if (targetItem != null)
            {
                if (targetItem.Link.Type == LinkType.Folder)
                {
                    // Dropping onto a folder -> make it the parent and append to end
                    newParentId = targetItem.Link.Id;
                    var maxOrder = await viewModel.LinkService.GetMaxSortOrderAsync(newParentId);
                    desiredSortOrder = maxOrder + 1;
                }
                else
                {
                    // Dropping on a link -> make them siblings and insert after the target
                    newParentId = targetItem.Link.ParentId;
                    // Use target's SortOrder + 1 as insertion index
                    desiredSortOrder = targetItem.Link.SortOrder + 1;
                }
            }
            else
            {
                // Dropped to empty area -> append to root
                newParentId = null;
                var maxOrder = await viewModel.LinkService.GetMaxSortOrderAsync(newParentId);
                desiredSortOrder = maxOrder + 1;
            }

            // Update the database with computed sort order
            await viewModel.MoveLinkAsync(draggedItem.Link.Id, newParentId, desiredSortOrder);
            
            FileLogger.Log($"Drag & Drop: Moved '{draggedItem.Name}' to new parent ID: {newParentId}");
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Drag & Drop Error: {ex.Message}");
            MessageBox.Show($"Failed to move item: {ex.Message}", "Drag & Drop Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Checks if targetItem is a child (descendant) of parentItem
    /// </summary>
    private bool IsChildOf(LinkTreeItemViewModel? targetItem, LinkTreeItemViewModel parentItem)
    {
        if (targetItem == null) return false;
        
        // Check all children recursively
        return IsChildOfRecursive(targetItem, parentItem.Children);
    }

    private bool IsChildOfRecursive(LinkTreeItemViewModel targetItem, ObservableCollection<LinkTreeItemViewModel>? children)
    {
        if (children == null) return false;
        
        foreach (var child in children)
        {
            if (child == targetItem) return true;
            if (IsChildOfRecursive(targetItem, child.Children)) return true;
        }
        
        return false;
    }

    #endregion

    #region Dialog Management

    private async void OnLinkDialogRequested(object? sender, LinkDialogRequestEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel) return;

        try
        {
            Console.WriteLine($"DEBUG: OnLinkDialogRequested called - LinkToEdit: {e.LinkToEdit?.Name ?? "null"}, InitialType: {e.InitialType}, ParentItem: {e.ParentItem?.Name ?? "null"}");
            FileLogger.Log($"OnLinkDialogRequested called - LinkToEdit: {e.LinkToEdit?.Name ?? "null"}, InitialType: {e.InitialType}, ParentItem: {e.ParentItem?.Name ?? "null"}");
            
            // Get the settings service directly - both MainWindowViewModel and LinkDialogViewModel use the same interface
            var settingsService = viewModel.SettingsService;
            Console.WriteLine($"DEBUG: SettingsService retrieved: {settingsService != null}");
            
            var dialogViewModel = new LinkDialogViewModel(settingsService);
            Console.WriteLine("DEBUG: LinkDialogViewModel created successfully");
            
            if (e.LinkToEdit != null)
            {
                Console.WriteLine($"DEBUG: Edit mode - setting edit mode for: {e.LinkToEdit.Name}");
                FileLogger.Log($"Edit mode - setting edit mode for: {e.LinkToEdit.Name}");
                dialogViewModel.SetEditMode(e.LinkToEdit);
                var allItems = GetAllItems(viewModel.RootLinks);
                dialogViewModel.SetAvailableParents(allItems);
            }
            else
            {
                Console.WriteLine($"DEBUG: Add mode - InitialType: {e.InitialType}, ParentItem: {e.ParentItem?.Name ?? "null"}");
                FileLogger.Log($"Add mode - InitialType: {e.InitialType}, ParentItem: {e.ParentItem?.Name ?? "null"}");
                
                // Set available parents FIRST
                var allItems = GetAllItems(viewModel.RootLinks);
                dialogViewModel.SetAvailableParents(allItems);
                
                if (e.InitialType.HasValue)
                {
                    Console.WriteLine($"DEBUG: Setting initial type to: {e.InitialType.Value}");
                    FileLogger.Log($"Setting initial type to: {e.InitialType.Value}");
                    dialogViewModel.SetInitialType(e.InitialType.Value);
                }
                
                if (e.ParentItem != null)
                {
                    Console.WriteLine($"DEBUG: Setting parent context to: {e.ParentItem.Name} (ID: {e.ParentItem.Link.Id})");
                    FileLogger.Log($"Setting parent context to: {e.ParentItem.Name} (ID: {e.ParentItem.Link.Id})");
                    dialogViewModel.SetParentContext(e.ParentItem);
                }
                else
                {
                    Console.WriteLine($"DEBUG: ParentItem is null, not setting parent context");
                    FileLogger.Log($"ParentItem is null, not setting parent context");
                }
            }

            Console.WriteLine("DEBUG: Creating LinkDialog...");
            var dialog = new LinkDialog(dialogViewModel)
            {
                Owner = this
            };
            Console.WriteLine("DEBUG: LinkDialog created successfully");

            // Subscribe to the save and delete events and handle them immediately.
            // This ensures validation errors are surfaced to the user and the dialog
            // remains open for correction. The dialog will only be closed when the
            // save/delete operation completes successfully.
            dialogViewModel.LinkSaved += async (s, e) =>
            {
                try
                {
                    Console.WriteLine("DEBUG: LinkSaved event triggered");
                    // Clear any previous validation message
                    dialogViewModel.ValidationMessage = string.Empty;

                    // Attempt to save immediately using the MainWindowViewModel services
                    await viewModel.HandleLinkSaved(e.Link, e.TagsString, e.IsEditMode);

                    // On success, close the dialog from the UI thread
                    dialog.Dispatcher.Invoke(() =>
                    {
                        dialog.DialogResult = true;
                        dialog.Close();
                    });
                }
                catch (ArgumentException argEx)
                {
                    Console.WriteLine($"DEBUG: ArgumentException in LinkSaved: {argEx.Message}");
                    // Validation error - set inline validation message and keep dialog open for correction
                    dialog.Dispatcher.Invoke(() =>
                    {
                        dialogViewModel.ValidationMessage = argEx.Message;
                    });
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"DEBUG: Exception in LinkSaved: {ex}");
                    // Unexpected error - show message box and keep dialog open
                    dialog.Dispatcher.Invoke(() =>
                    {
                        MessageBox.Show($"Failed to save item: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    });
                }
            };

            dialogViewModel.LinkDeleted += async (s, e) =>
            {
                try
                {
                    await viewModel.DeleteLinkAsync(e.Link.Id);
                    dialog.Dispatcher.Invoke(() =>
                    {
                        dialog.DialogResult = true;
                        dialog.Close();
                    });
                }
                catch (Exception ex)
                {
                    dialog.Dispatcher.Invoke(() =>
                    {
                        MessageBox.Show($"Failed to delete item: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    });
                }
            };
            dialogViewModel.TestRequested += async (s, e) =>
            {
                try
                {
                    // Use the window's DataContext ViewModel to access services
                    if (DataContext is MainWindowViewModel mwvm)
                    {
                        var args = e as WinWork.UI.ViewModels.LinkDialogViewModel.TerminalTestEventArgs;
                        if (args != null)
                        {
                            // Use the link opener service to start the terminal
                            await mwvm.HandleItemDoubleClick(new WinWork.UI.ViewModels.LinkTreeItemViewModel(new WinWork.Models.Link { Type = WinWork.Models.LinkType.Terminal, TerminalType = args.TerminalType, Command = args.Command }));
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to launch terminal: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };

            Console.WriteLine("DEBUG: About to call dialog.ShowDialog()");
            // ShowDialog will block until dialog is closed by the handlers above
            try
            {
                dialog.ShowDialog();
                Console.WriteLine("DEBUG: dialog.ShowDialog() completed successfully");
            }
            catch (Exception dialogEx)
            {
                Console.WriteLine($"DEBUG: Exception in dialog.ShowDialog(): {dialogEx}");
                MessageBox.Show($"Error showing dialog: {dialogEx.Message}", "Dialog Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error opening item dialog: {ex.Message}", "Error", 
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    #endregion

    #region Tag Management

    // Tag management methods kept for potential future use
    private async Task HandleTagAdded(TagEventArgs args, MainWindowViewModel viewModel)
    {
        try
        {
            var createdTag = await viewModel.CreateTagAsync(args.Tag);
            
            // Refresh the tags in the TagManagementDialog by adding the new tag
            var dialog = Application.Current.Windows.OfType<Views.TagManagementDialog>().FirstOrDefault();
            if (dialog != null)
            {
                dialog.ViewModel.AddNewTag(createdTag);
            }
            
            // Show success message
            if (DataContext is MainWindowViewModel mainViewModel)
            {
                mainViewModel.DisplaySuccessMessage($"Tag '{createdTag.Name}' created successfully!");
            }
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel mainViewModel)
            {
                mainViewModel.DisplayErrorMessage($"Failed to create tag: {ex.Message}");
            }
        }
    }

    private async Task HandleTagUpdated(TagEventArgs args, MainWindowViewModel viewModel)
    {
        try
        {
            var updatedTag = await viewModel.UpdateTagAsync(args.Tag);
            
            // Refresh the tags in the TagManagementDialog by updating the existing tag
            var dialog = Application.Current.Windows.OfType<Views.TagManagementDialog>().FirstOrDefault();
            if (dialog != null)
            {
                dialog.ViewModel.RefreshTag(updatedTag);
            }
            
            // Show success message
            if (DataContext is MainWindowViewModel mainViewModel)
            {
                mainViewModel.DisplaySuccessMessage($"Tag '{updatedTag.Name}' updated successfully!");
            }
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel mainViewModel)
            {
                mainViewModel.DisplayErrorMessage($"Failed to update tag: {ex.Message}");
            }
        }
    }

    private async Task HandleTagDeleted(TagEventArgs args, MainWindowViewModel viewModel)
    {
        try
        {
            var result = MessageBox.Show($"Are you sure you want to delete the tag '{args.Tag.Name}'?", 
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Question);
            
            if (result == MessageBoxResult.Yes)
            {
                await viewModel.DeleteTagAsync(args.Tag.Id);
                
                // Remove the tag from the TagManagementDialog
                var dialog = Application.Current.Windows.OfType<Views.TagManagementDialog>().FirstOrDefault();
                if (dialog != null)
                {
                    dialog.ViewModel.RemoveTag(args.Tag);
                }
                
                // Show success message
                if (DataContext is MainWindowViewModel mainViewModel)
                {
                    mainViewModel.DisplaySuccessMessage($"Tag '{args.Tag.Name}' deleted successfully!");
                }
            }
        }
        catch (Exception ex)
        {
            if (DataContext is MainWindowViewModel mainViewModel)
            {
                mainViewModel.DisplayErrorMessage($"Failed to delete tag: {ex.Message}");
            }
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            await viewModel.LoadLinksAsync();
            viewModel.DisplaySuccessMessage("Data refreshed successfully!");
        }
    }



    private void AddSubFolder_Click(object sender, RoutedEventArgs e)
    {
        Console.WriteLine("AddSubFolder_Click: Event triggered");
        if (DataContext is MainWindowViewModel viewModel && sender is MenuItem menuItem)
        {
            Console.WriteLine("AddSubFolder_Click: ViewModel and MenuItem found");
            
            // Get the TreeView from the context menu's placement target
            var treeView = (menuItem.Parent as ContextMenu)?.PlacementTarget as TreeView;
            var selectedItem = treeView?.SelectedItem as LinkTreeItemViewModel;
            Console.WriteLine($"AddSubFolder_Click: TreeView = {(treeView != null ? "found" : "null")}");
            Console.WriteLine($"AddSubFolder_Click: Selected item = {selectedItem?.Name ?? "null"}");
            Console.WriteLine($"AddSubFolder_Click: Selected item ID = {selectedItem?.Link?.Id ?? 0}");
            
            // Show dialog for creating a folder with the selected parent
            _ = Task.Run(async () => await viewModel.ShowLinkDialog(null, LinkType.Folder, selectedItem));
        }
        else
        {
            Console.WriteLine($"AddSubFolder_Click: ViewModel = {(DataContext is MainWindowViewModel ? "found" : "null")}, MenuItem = {(sender is MenuItem ? "found" : "null")}");
        }
    }

    private void AddSubLink_Click(object sender, RoutedEventArgs e)
    {
        Console.WriteLine("AddSubLink_Click: Event triggered");
        if (DataContext is MainWindowViewModel viewModel && sender is MenuItem menuItem)
        {
            Console.WriteLine("AddSubLink_Click: ViewModel and MenuItem found");
            
            // Get the TreeView from the context menu's placement target
            var treeView = (menuItem.Parent as ContextMenu)?.PlacementTarget as TreeView;
            var selectedItem = treeView?.SelectedItem as LinkTreeItemViewModel;
            Console.WriteLine($"AddSubLink_Click: TreeView = {(treeView != null ? "found" : "null")}");
            Console.WriteLine($"AddSubLink_Click: Selected item = {selectedItem?.Name ?? "null"}");
            Console.WriteLine($"AddSubLink_Click: Selected item ID = {selectedItem?.Link?.Id ?? 0}");
            
            // Show dialog for creating a link with the selected parent
            _ = Task.Run(async () => await viewModel.ShowLinkDialog(null, LinkType.WebUrl, selectedItem));
        }
        else
        {
            Console.WriteLine($"AddSubLink_Click: ViewModel = {(DataContext is MainWindowViewModel ? "found" : "null")}, MenuItem = {(sender is MenuItem ? "found" : "null")}");
        }
    }

    private void ContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        // Context menu opened - no special handling needed for now
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            var treeView = FindName("LinksTreeView") as TreeView;
            var selectedItem = treeView?.SelectedItem as LinkTreeItemViewModel;
            
            // Log selection to persistent debug log to trace Edit invocations
            FileLogger.Log($"Edit_Click invoked - selectedItem: {selectedItem?.Name ?? "null"} (ID: {selectedItem?.Link?.Id ?? 0})");
            
            if (selectedItem != null)
            {
                viewModel.EditLinkCommand.Execute(selectedItem);
            }
        }
    }

    private void CopyUrl_Click(object sender, RoutedEventArgs e)
    {
        var treeView = FindName("LinksTreeView") as TreeView;
        var selectedItem = treeView?.SelectedItem as LinkTreeItemViewModel;
        
        if (selectedItem?.Link?.Url != null)
        {
            try
            {
                Clipboard.SetText(selectedItem.Link.Url);
                // You could add a status message or notification here
                MessageBox.Show($"URL copied to clipboard: {selectedItem.Link.Url}", "URL Copied", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to copy URL to clipboard: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            var treeView = FindName("LinksTreeView") as TreeView;
            var selectedItem = treeView?.SelectedItem as LinkTreeItemViewModel;
            
            if (selectedItem != null)
            {
                var itemType = selectedItem.Link.Type == LinkType.Folder ? "folder" : "link";
                var hasChildren = selectedItem.Link.Type == LinkType.Folder && selectedItem.Children?.Count > 0;
                
                string message;
                if (hasChildren)
                {
                    message = $"The folder '{selectedItem.Name}' contains {selectedItem.Children?.Count} item(s). " +
                             "You must delete or move all items from this folder before you can delete it.\n\n" +
                             "Do you want to delete all items in this folder first?";
                }
                else
                {
                    message = $"Are you sure you want to delete this {itemType}?\n\n" +
                             $"Name: {selectedItem.Name}" +
                             (selectedItem.Link.Type != LinkType.Folder ? $"\nURL: {selectedItem.Link.Url}" : "");
                }
                
                var result = MessageBox.Show(message, 
                    hasChildren ? "Folder Not Empty" : $"Delete {char.ToUpper(itemType[0])}{itemType.Substring(1)}",
                    hasChildren ? MessageBoxButton.YesNo : MessageBoxButton.YesNo, 
                    MessageBoxImage.Warning);
                
                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        if (hasChildren)
                        {
                            // Delete all children first
                            var childrenToDelete = selectedItem.Children?.ToList() ?? new List<LinkTreeItemViewModel>();
                            foreach (var child in childrenToDelete)
                            {
                                await viewModel.DeleteLinkAsync(child.Link.Id);
                            }
                        }
                        
                        // Delete the item itself
                        await viewModel.DeleteLinkAsync(selectedItem.Link.Id);
                        
                        // Refresh the tree view
                        await viewModel.LoadLinksAsync();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Failed to delete {itemType}: {ex.Message}", "Error", 
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }
    }

    // Individual item context menu handlers
    private void EditItem_Click(object sender, RoutedEventArgs e)
    {
        var message = "DEBUG: EditItem_Click called";
        FileLogger.Log(message);
        
        var linkItem = GetLinkItemFromMenuItem(sender);
        var linkFoundMessage = $"DEBUG: linkItem found: {linkItem?.Name ?? "null"}";
        FileLogger.Log(linkFoundMessage);
        
        if (linkItem != null && DataContext is MainWindowViewModel viewModel)
        {
            var executeMessage = $"DEBUG: Calling EditLinkCommand.Execute for: {linkItem.Name}";
            FileLogger.Log(executeMessage);
            viewModel.EditLinkCommand.Execute(linkItem);
        }
        else
        {
            var failMessage = $"DEBUG: EditItem_Click failed - linkItem: {linkItem?.Name ?? "null"}, viewModel: {DataContext?.GetType().Name ?? "null"}";
            FileLogger.Log(failMessage);
        }
    }

    private void AddItem_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            // Get the context item the same way Edit and Delete do
            var linkItem = GetLinkItemFromMenuItem(sender);
            Console.WriteLine($"AddItem_Click: Retrieved linkItem = {linkItem?.Name ?? "null"} (ID: {linkItem?.Link?.Id ?? 0})");
            
            // Use the context item as the parent for the new link
            _ = viewModel.AddLinkAsync(linkItem);
        }
    }

    private async void OpenItem_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        if (linkItem != null && DataContext is MainWindowViewModel viewModel)
        {
            await viewModel.HandleItemDoubleClick(linkItem);
        }
    }

    private void CopyItemUrl_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        if (linkItem?.Link?.Url != null)
        {
            try
            {
                Clipboard.SetText(linkItem.Link.Url);
                MessageBox.Show($"URL copied to clipboard: {linkItem.Link.Url}", "URL Copied", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to copy URL to clipboard: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void ToggleFavorite_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        if (linkItem != null && DataContext is MainWindowViewModel viewModel)
        {
            await viewModel.ToggleFavoriteAsync(linkItem.Link.Id);
        }
    }

    private void AddItemFolder_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        if (linkItem != null && DataContext is MainWindowViewModel viewModel)
        {
            // Add as sibling at the same level (use parent ID)
            var parentId = linkItem.Link.ParentId;
            viewModel.AddFolderCommand.Execute(parentId);
        }
    }

    private void AddItemLink_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        if (linkItem != null && DataContext is MainWindowViewModel viewModel)
        {
            // Add as sibling at the same level (use parent ID)
            var parentId = linkItem.Link.ParentId;
            viewModel.AddLinkCommand.Execute(parentId);
        }
    }

    // ── Filter Window ──

    private DockFilterWindow _mainFilterWindow;

    private async void MainFilterButton_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        try
        {
            if (_mainFilterWindow == null)
            {
                _mainFilterWindow = new DockFilterWindow();
                _mainFilterWindow.Owner = this;
                _mainFilterWindow.ResultOpened += async (link) =>
                {
                    try
                    {
                        await ViewModel.LinkOpenerService.OpenAsync(link);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"MainWindow: Failed to open filter result: {ex.Message}");
                    }
                };
            }
            _mainFilterWindow.Show();
            await _mainFilterWindow.LoadLinksAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Filter error: {ex.Message}\n\n{ex.StackTrace}", "MainFilter Debug", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MainFilterBorder_MouseEnter(object sender, MouseEventArgs e)
    {
        MainFilterBorder.Background = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    }

    private void MainFilterBorder_MouseLeave(object sender, MouseEventArgs e)
    {
        MainFilterBorder.Background = System.Windows.Media.Brushes.Transparent;
    }

    private void AddNew_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Console.WriteLine("AddNew_Click: Starting...");
            
            if (DataContext is not MainWindowViewModel viewModel)
            {
                Console.WriteLine("AddNew_Click: DataContext is not MainWindowViewModel");
                MessageBox.Show("DataContext is not available", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            
            Console.WriteLine("AddNew_Click: Got viewModel");
            
            // If there is a selected item in the tree view, use it as the parent when opening the add dialog
            var tree = this.FindName("LinksTreeView") as System.Windows.Controls.TreeView;
            Console.WriteLine($"AddNew_Click: Found tree: {tree != null}");
            
            var selected = tree?.SelectedItem as WinWork.UI.ViewModels.LinkTreeItemViewModel;
            Console.WriteLine($"AddNew_Click: Using selected tree item as parent = {selected?.Name ?? "null"} (ID: {selected?.Link?.Id ?? 0})");
            
            Console.WriteLine("AddNew_Click: Calling AddLinkAsync...");
            _ = viewModel.AddLinkAsync(selected);
            Console.WriteLine("AddNew_Click: AddLinkAsync called successfully");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"AddNew_Click: Exception: {ex}");
            
            // Write detailed exception to file for debugging
            var errorFile = Path.Combine(@"C:\Users\RIslam\temp\temp-sub\WinWork", "WinWork_AddNew_Error.txt");
            try
            {
                var errorInfo = $"WinWork Add New Error - {DateTime.Now}\n" +
                               $"Message: {ex.Message}\n" +
                               $"Type: {ex.GetType().FullName}\n" +
                               $"Stack Trace:\n{ex.StackTrace}\n\n";
                if (ex.InnerException != null)
                {
                    errorInfo += $"Inner Exception:\n" +
                               $"Message: {ex.InnerException.Message}\n" +
                               $"Type: {ex.InnerException.GetType().FullName}\n" +
                               $"Stack Trace:\n{ex.InnerException.StackTrace}\n";
                }
                File.WriteAllText(errorFile, errorInfo);
            }
            catch { }
            
            MessageBox.Show($"Error in AddNew_Click: {ex.Message}\n\nStack Trace: {ex.StackTrace}\n\nA detailed error file has been saved to C:\\Users\\RIslam\\temp\\temp-sub\\WinWork\\WinWork_AddNew_Error.txt", "Add New Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private LinkTreeItemViewModel? GetParentItem(LinkTreeItemViewModel item)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            return FindParentInTree(viewModel.RootLinks, item);
        }
        return null;
    }
    
    private LinkTreeItemViewModel? FindParentInTree(ObservableCollection<LinkTreeItemViewModel> items, LinkTreeItemViewModel target)
    {
        foreach (var item in items)
        {
            if (item.Children.Contains(target))
                return item;
                
            var found = FindParentInTree(item.Children, target);
            if (found != null) return found;
        }
        return null;
    }



    private async void DeleteItem_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        
        if (linkItem != null && DataContext is MainWindowViewModel viewModel)
        {
            var itemType = linkItem.Link.Type == LinkType.Folder ? "folder" : "link";
            var hasChildren = linkItem.Link.Type == LinkType.Folder && linkItem.Children?.Count > 0;
            
            string message;
            if (hasChildren)
            {
                message = $"The folder '{linkItem.Name}' contains {linkItem.Children?.Count} item(s). " +
                         "You must delete or move all items from this folder before you can delete it.\n\n" +
                         "Do you want to delete all items in this folder first?";
            }
            else
            {
                message = $"Are you sure you want to delete this {itemType}?\n\n" +
                         $"Name: {linkItem.Name}" +
                         (linkItem.Link.Type != LinkType.Folder ? $"\nURL: {linkItem.Link.Url}" : "");
            }
            
            var result = MessageBox.Show(message, 
                hasChildren ? "Folder Not Empty" : $"Delete {char.ToUpper(itemType[0])}{itemType.Substring(1)}",
                hasChildren ? MessageBoxButton.YesNo : MessageBoxButton.YesNo, 
                MessageBoxImage.Warning);
            
            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    if (hasChildren)
                    {
                        // Delete all children first
                        var childrenToDelete = linkItem.Children?.ToList() ?? new List<LinkTreeItemViewModel>();
                        foreach (var child in childrenToDelete)
                        {
                            await viewModel.DeleteLinkAsync(child.Link.Id);
                        }
                    }
                    
                    // Delete the item itself
                    await viewModel.DeleteLinkAsync(linkItem.Link.Id);
                    
                    // Refresh the tree view
                    await viewModel.LoadLinksAsync();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to delete {itemType}: {ex.Message}", "Error", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

    private void ManageRules_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        if (linkItem?.Link != null)
        {
            try
            {
                var app = (App)Application.Current;
                var ruleService = app.Services?.GetService<ILinkRuleService>();

                if (ruleService != null)
                {
                    var rulesWindow = new Views.LinkRulesWindow(ruleService, linkItem.Link) { Owner = this };
                    rulesWindow.Show();
                }
                else
                {
                    MessageBox.Show("Rule service is not available.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to open rules: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private LinkTreeItemViewModel? GetLinkItemFromMenuItem(object sender)
    {
        var senderMessage = $"DEBUG: GetLinkItemFromMenuItem called with sender: {sender?.GetType().Name ?? "null"}";
        FileLogger.Log(senderMessage);
        Console.WriteLine(senderMessage);
        
        if (sender is MenuItem menuItem)
        {
            var menuItemMessage = $"DEBUG: MenuItem found, parent: {menuItem.Parent?.GetType().Name ?? "null"}";
            FileLogger.Log(menuItemMessage);
            Console.WriteLine(menuItemMessage);
            
            // First check if the MenuItem has a DataContext (new approach)
            if (menuItem.DataContext is LinkTreeItemViewModel menuDataContext)
            {
                var menuContextMessage = $"DEBUG: SUCCESS - Found MenuItem DataContext: {menuDataContext.Name} (ID: {menuDataContext.Link.Id})";
                FileLogger.Log(menuContextMessage);
                Console.WriteLine(menuContextMessage);
                return menuDataContext;
            }
            
            // Second check: try Tag property as backup
            if (menuItem.Tag is LinkTreeItemViewModel menuTagContext)
            {
                var menuTagMessage = $"DEBUG: SUCCESS - Found MenuItem Tag: {menuTagContext.Name} (ID: {menuTagContext.Link.Id})";
                FileLogger.Log(menuTagMessage);
                Console.WriteLine(menuTagMessage);
                return menuTagContext;
            }
            else
            {
                var noDataMessage = $"DEBUG: MenuItem.DataContext/Tag not LinkTreeItemViewModel: DataContext={menuItem.DataContext?.GetType().Name ?? "null"}, Tag={menuItem.Tag?.GetType().Name ?? "null"}";
                FileLogger.Log(noDataMessage);
                Console.WriteLine(noDataMessage);
            }
            
            // Fallback to the old approach via PlacementTarget
            var contextMenu = menuItem.Parent as ContextMenu;
            if (contextMenu?.PlacementTarget is TreeViewItem treeViewItem)
            {
                var result = treeViewItem.DataContext as LinkTreeItemViewModel;
                var resultMessage = $"DEBUG: Found TreeViewItem with DataContext: {result?.Name ?? "null"}";
                FileLogger.Log(resultMessage);
                Console.WriteLine(resultMessage);
                return result;
            }
            else
            {
                var placementMessage = $"DEBUG: PlacementTarget is not TreeViewItem: {contextMenu?.PlacementTarget?.GetType().Name ?? "null"}";
                FileLogger.Log(placementMessage);
                Console.WriteLine(placementMessage);
                // Fallback: if we couldn't resolve from the ContextMenu, use the ViewModel's currently selected link
                if (DataContext is MainWindowViewModel vm && vm.SelectedLink != null)
                {
                    var fallbackMessage = $"DEBUG: FALLBACK - Using ViewModel.SelectedLink: {vm.SelectedLink.Name} (ID: {vm.SelectedLink.Link.Id})";
                    FileLogger.Log(fallbackMessage);
                    Console.WriteLine(fallbackMessage);
                    return vm.SelectedLink;
                }
            }
        }
        
        var nullMessage = "DEBUG: Returning null - could not resolve parent item";
        FileLogger.Log(nullMessage);
        Console.WriteLine(nullMessage);
        return null;
    }

    private void TreeViewItem_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && sender is TreeViewItem item)
        {
            if (item.DataContext is LinkTreeItemViewModel linkItem)
            {
                FileLogger.Log($"Drag & Drop: Starting drag operation for '{linkItem.Name}'");
                
                try
                {
                    // Start drag operation
                    DragDrop.DoDragDrop(item, linkItem, DragDropEffects.Move);
                }
                catch (Exception ex)
                {
                    FileLogger.Log($"Drag & Drop: Error starting drag operation: {ex.Message}");
                }
            }
        }
    }

    private void LinksTreeView_DragOver(object sender, DragEventArgs e)
    {
        // Allow move operations
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private async void LinksTreeView_Drop(object sender, DragEventArgs e)
    {
        try
        {
            if (e.Data.GetDataPresent(typeof(LinkTreeItemViewModel)))
            {
                var draggedItem = e.Data.GetData(typeof(LinkTreeItemViewModel)) as LinkTreeItemViewModel;
                
                // Find the target item by hit testing
                var targetElement = e.OriginalSource as DependencyObject;
                var targetTreeViewItem = FindParent<TreeViewItem>(targetElement);
                var targetItem = targetTreeViewItem?.DataContext as LinkTreeItemViewModel;
                
                // Create event args and call the existing handler
                var dropArgs = new Controls.DragDropEventArgs
                {
                    DropData = e.Data,
                    TargetItem = targetItem
                };
                
                await LinkTree_ItemDropped(sender, dropArgs);
            }
        }
        catch (Exception ex)
        {
            FileLogger.Log($"TreeView Drop Error: {ex.Message}");
        }
    }

    private void TreeViewItem_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is TreeViewItem item)
        {
            // Debug output for TreeViewItem loading
            var dataContext = item.DataContext as LinkTreeItemViewModel;
            
            // Respect saved expansion state from the view-model (do not force expand all folders)
            if (dataContext != null)
            {
                // Set the TreeViewItem's expanded state to the value loaded from the database
                item.IsExpanded = dataContext.IsExpanded;
            }
            
            // Create context menu programmatically to avoid XAML connection ID issues
            CreateContextMenuForTreeItem(item, dataContext);
            
            // Keep the old code as reference but commented out
            if (false && item.ContextMenu != null)
            {
                foreach (var menuItem in item.ContextMenu.Items.OfType<MenuItem>())
                {
                    // Remove any existing handlers first
                    menuItem.Click -= EditItem_Click;
                    menuItem.Click -= CopyItemUrl_Click;
                    menuItem.Click -= AddNew_Click;
                    menuItem.Click -= DeleteItem_Click;
                    
                    // Attach handlers based on header text
                    switch (menuItem.Header?.ToString())
                    {
                        case "?? Edit":
                            menuItem.Click += EditItem_Click;
                            break;
                        case "?? Copy URL":
                            menuItem.Click += CopyItemUrl_Click;
                            // Hide Copy URL for non-web links
                            if (dataContext?.Link?.Type != LinkType.WebUrl)
                            {
                                menuItem.Visibility = Visibility.Collapsed;
                            }
                            break;
                        case "? Add New":
                            menuItem.Click += AddNew_Click;
                            break;
                        case "??? Delete":
                            menuItem.Click += DeleteItem_Click;
                            break;
                    }
                }
            }
        }
    }

    // Session-scoped clipboard for tree Cut/Copy/Paste. Holds the source item and whether
    // it was cut (move) or copied (deep clone). Not persisted across app restarts.
    private LinkTreeItemViewModel? _clipboardItem;
    private bool _clipboardIsCut;

    private void Cut_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        if (linkItem == null) return;

        _clipboardItem = linkItem;
        _clipboardIsCut = true;
        if (DataContext is MainWindowViewModel viewModel)
            viewModel.DisplaySuccessMessage($"Cut '{linkItem.Name}' — paste onto a folder or item");
    }

    private void CopyItem_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        if (linkItem == null) return;

        _clipboardItem = linkItem;
        _clipboardIsCut = false;
        if (DataContext is MainWindowViewModel viewModel)
            viewModel.DisplaySuccessMessage($"Copied '{linkItem.Name}' — paste onto a folder or item");
    }

    private async void Paste_Click(object sender, RoutedEventArgs e)
    {
        if (_clipboardItem == null || DataContext is not MainWindowViewModel viewModel) return;

        var target = GetLinkItemFromMenuItem(sender);

        // Don't paste an item onto itself.
        if (target != null && target == _clipboardItem) return;

        try
        {
            // Determine target parent + sort order using the same rules as drag/drop:
            // folder target -> into it (append); item target -> sibling after it; none -> root.
            int? newParentId;
            int? desiredSortOrder;

            if (target != null)
            {
                if (target.Link.Type == LinkType.Folder)
                {
                    newParentId = target.Link.Id;
                    var maxOrder = await viewModel.LinkService.GetMaxSortOrderAsync(newParentId);
                    desiredSortOrder = maxOrder + 1;
                }
                else
                {
                    newParentId = target.Link.ParentId;
                    desiredSortOrder = target.Link.SortOrder + 1;
                }
            }
            else
            {
                newParentId = null;
                var maxOrder = await viewModel.LinkService.GetMaxSortOrderAsync(newParentId);
                desiredSortOrder = maxOrder + 1;
            }

            if (_clipboardIsCut)
            {
                // MoveLinkAsync reloads the tree, shows status, and guards against moving a
                // folder into one of its own descendants.
                var moved = await viewModel.MoveLinkAsync(_clipboardItem.Link.Id, newParentId, desiredSortOrder);
                if (moved)
                    _clipboardItem = null; // cut is consumed once pasted
            }
            else
            {
                await viewModel.LinkService.DuplicateLinkAsync(_clipboardItem.Link.Id, newParentId);
                await viewModel.LoadLinksAsync();
                viewModel.DisplaySuccessMessage("Pasted a copy successfully");
            }
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Paste Error: {ex.Message}");
            viewModel.DisplayErrorMessage($"Failed to paste: {ex.Message}");
        }
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        var linkItem = GetLinkItemFromMenuItem(sender);
        if (linkItem == null) return;

        linkItem.IsRenaming = true;

        // Focus the inline rename box once the template has switched it to visible.
        Dispatcher.InvokeAsync(() =>
        {
            var box = FindVisualChildren<TextBox>(LinksTreeView)
                .FirstOrDefault(tb => tb.Name == "RenameBox" && ReferenceEquals(tb.DataContext, linkItem));
            if (box != null)
            {
                box.Focus();
                box.SelectAll();
            }
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    private async void RenameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (sender is not TextBox box || box.DataContext is not LinkTreeItemViewModel item) return;

        if (e.Key == System.Windows.Input.Key.Enter)
        {
            e.Handled = true;
            await CommitRenameAsync(item);
        }
        else if (e.Key == System.Windows.Input.Key.Escape)
        {
            e.Handled = true;
            // Revert any typed-but-uncommitted text and exit rename mode.
            item.IsRenaming = false;
            item.EditableName = item.Link.Name;
        }
    }

    private async void RenameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box && box.DataContext is LinkTreeItemViewModel item && item.IsRenaming)
        {
            await CommitRenameAsync(item);
        }
    }

    private async Task CommitRenameAsync(LinkTreeItemViewModel item)
    {
        item.IsRenaming = false;

        var newName = item.Link.Name?.Trim() ?? string.Empty;
        if (DataContext is not MainWindowViewModel viewModel) return;

        if (string.IsNullOrEmpty(newName))
        {
            // Reload to restore the previous name from the database.
            await viewModel.LoadLinksAsync();
            viewModel.DisplayErrorMessage("Name cannot be empty");
            return;
        }

        try
        {
            item.Link.Name = newName;
            await viewModel.LinkService.UpdateLinkAsync(item.Link);
            viewModel.DisplaySuccessMessage($"Renamed to '{newName}'");
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Rename Error: {ex.Message}");
            viewModel.DisplayErrorMessage($"Failed to rename: {ex.Message}");
            await viewModel.LoadLinksAsync();
        }
    }

    private async void RefreshTree_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            await viewModel.LoadLinksAsync();
            viewModel.DisplaySuccessMessage("Data refreshed successfully!");
        }
    }

    /// <summary>
    /// Enumerates all descendants of the given type in the visual tree.
    /// </summary>
    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject? parent) where T : DependencyObject
    {
        if (parent == null) yield break;

        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typed)
                yield return typed;

            foreach (var descendant in FindVisualChildren<T>(child))
                yield return descendant;
        }
    }

    private void CreateContextMenuForTreeItem(TreeViewItem item, LinkTreeItemViewModel? dataContext)
    {
        if (dataContext == null) return;

        // Create context menu
        var contextMenu = new ContextMenu
        {
            Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#CC000000")),
            BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#33FFFFFF")),
            BorderThickness = new Thickness(1)
        };

        // Edit menu item
        var editMenuItem = new MenuItem
        {
            Header = "✏️ Edit",
            Foreground = System.Windows.Media.Brushes.White,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(1),
            DataContext = dataContext
        };
        editMenuItem.Click += EditItem_Click;
        contextMenu.Items.Add(editMenuItem);

        // Rename menu item (inline rename in the tree)
        var renameMenuItem = new MenuItem
        {
            Header = "🔤 Rename",
            Foreground = System.Windows.Media.Brushes.White,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(1),
            DataContext = dataContext
        };
        renameMenuItem.Click += Rename_Click;
        contextMenu.Items.Add(renameMenuItem);

        // Open menu item (only for items that can be opened - not folders)
        if (dataContext.Link.Type != LinkType.Folder)
        {
            var openMenuItem = new MenuItem
            {
                Header = "🚀 Open",
                Foreground = System.Windows.Media.Brushes.White,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(1),
                DataContext = dataContext
            };
            openMenuItem.Click += OpenItem_Click;
            contextMenu.Items.Add(openMenuItem);
        }

        // Copy URL menu item (only for web URLs)
        if (dataContext.Link.Type == LinkType.WebUrl)
        {
            var copyMenuItem = new MenuItem
            {
                Header = "📋 Copy URL",
                Foreground = System.Windows.Media.Brushes.White,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(1),
                DataContext = dataContext
            };
            copyMenuItem.Click += CopyUrl_Click;
            contextMenu.Items.Add(copyMenuItem);
        }

        // Toggle Favorite menu item (only for non-folder items)
        if (dataContext.Link.Type != LinkType.Folder)
        {
            var favoriteMenuItem = new MenuItem
            {
                Header = dataContext.Link.IsFavorite ? "⭐ Remove from Favorites" : "⭐ Add to Favorites",
                Foreground = System.Windows.Media.Brushes.White,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(1),
                DataContext = dataContext
            };
            favoriteMenuItem.Click += ToggleFavorite_Click;
            contextMenu.Items.Add(favoriteMenuItem);
        }

        // Separator
        contextMenu.Items.Add(new Separator { Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#33FFFFFF")) });

        // Cut menu item
        var cutMenuItem = new MenuItem
        {
            Header = "✂️ Cut",
            Foreground = System.Windows.Media.Brushes.White,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(1),
            DataContext = dataContext
        };
        cutMenuItem.Click += Cut_Click;
        contextMenu.Items.Add(cutMenuItem);

        // Copy menu item (deep copy of the item / folder subtree)
        var copyItemMenuItem = new MenuItem
        {
            Header = "📑 Copy",
            Foreground = System.Windows.Media.Brushes.White,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(1),
            DataContext = dataContext
        };
        copyItemMenuItem.Click += CopyItem_Click;
        contextMenu.Items.Add(copyItemMenuItem);

        // Paste menu item (only meaningful when something is on the clipboard)
        var pasteMenuItem = new MenuItem
        {
            Header = "📋 Paste",
            Foreground = System.Windows.Media.Brushes.White,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(1),
            DataContext = dataContext,
            IsEnabled = _clipboardItem != null
        };
        pasteMenuItem.Click += Paste_Click;
        contextMenu.Items.Add(pasteMenuItem);

        // Separator
        contextMenu.Items.Add(new Separator { Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#33FFFFFF")) });

        // Add New menu item
        var addMenuItem = new MenuItem
        {
            Header = "➕ Add New",
            Foreground = System.Windows.Media.Brushes.White,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(1),
            DataContext = dataContext,
            Tag = dataContext  // Double-set using Tag as backup
        };
        addMenuItem.Click += AddItem_Click;
        contextMenu.Items.Add(addMenuItem);

        // Delete menu item
        var deleteMenuItem = new MenuItem
        {
            Header = "🗑️ Delete",
            Foreground = System.Windows.Media.Brushes.White,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(1),
            DataContext = dataContext
        };
        deleteMenuItem.Click += DeleteItem_Click;
        contextMenu.Items.Add(deleteMenuItem);

        // Manage Rules menu item (only for non-folder items)
        if (dataContext.Link.Type != LinkType.Folder)
        {
            contextMenu.Items.Add(new Separator { Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#33FFFFFF")) });

            var rulesMenuItem = new MenuItem
            {
                Header = "📜 Manage Rules...",
                Foreground = System.Windows.Media.Brushes.White,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(1),
                DataContext = dataContext
            };
            rulesMenuItem.Click += ManageRules_Click;
            contextMenu.Items.Add(rulesMenuItem);
        }

        // Separator
        contextMenu.Items.Add(new Separator { Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#33FFFFFF")) });

        // Refresh menu item (reloads the tree)
        var refreshMenuItem = new MenuItem
        {
            Header = "🔄 Refresh",
            Foreground = System.Windows.Media.Brushes.White,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(1),
            DataContext = dataContext
        };
        refreshMenuItem.Click += RefreshTree_Click;
        contextMenu.Items.Add(refreshMenuItem);

        // Assign context menu to item
        item.ContextMenu = contextMenu;
    }
    
    /// <summary>
    /// Recursively gets all items from the tree structure
    /// </summary>
    private static List<LinkTreeItemViewModel> GetAllItems(IEnumerable<LinkTreeItemViewModel> items)
    {
        var allItems = new List<LinkTreeItemViewModel>();
        
        foreach (var item in items)
        {
            // Add this item regardless of type
            allItems.Add(item);
            
            // Recursively add items from children
            if (item.Children?.Count > 0)
            {
                allItems.AddRange(GetAllItems(item.Children));
            }
        }
        
        return allItems;
    }
    
    /// <summary>
    /// Recursively gets all folders from the tree structure
    /// </summary>
    private static List<LinkTreeItemViewModel> GetAllFolders(IEnumerable<LinkTreeItemViewModel> items)
    {
        var folders = new List<LinkTreeItemViewModel>();
        
        foreach (var item in items)
        {
            if (item.Link.Type == LinkType.Folder)
            {
                folders.Add(item);
            }
            
            // Recursively add folders from children
            if (item.Children?.Count > 0)
            {
                folders.AddRange(GetAllFolders(item.Children));
            }
        }
        
        return folders;
    }

    #endregion

    #region Context Menu Handlers

    private void OpenInBrowser_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var menuItem = sender as MenuItem;
            var contextMenu = menuItem?.Parent as ContextMenu;
            var markdownTextBox = contextMenu?.PlacementTarget as WinWork.UI.Controls.MarkdownTextBox;
            
            if (markdownTextBox != null)
            {
                var selectedText = markdownTextBox.SelectedText;
                
                if (string.IsNullOrWhiteSpace(selectedText))
                {
                    MessageBox.Show("Please select text to open in browser.", "No Selection", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Add https:// if no protocol specified
                string url = selectedText.Trim();
                if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && 
                    !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    url = "https://" + url;
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open in browser: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenInTerminal_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var menuItem = sender as MenuItem;
            var contextMenu = menuItem?.Parent as ContextMenu;
            var markdownTextBox = contextMenu?.PlacementTarget as WinWork.UI.Controls.MarkdownTextBox;
            
            if (markdownTextBox != null)
            {
                var selectedText = markdownTextBox.SelectedText;
                
                if (string.IsNullOrWhiteSpace(selectedText))
                {
                    MessageBox.Show("Please select text to open in terminal.", "No Selection", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Open in Windows Terminal with the selected text as a command
                string command = selectedText.Trim();
                
                Process.Start(new ProcessStartInfo
                {
                    FileName = "wt.exe",
                    Arguments = $"powershell.exe -NoExit -Command \"{command}\"",
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open in terminal: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    #endregion

}
}
