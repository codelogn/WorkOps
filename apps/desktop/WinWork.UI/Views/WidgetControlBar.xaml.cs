using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Services;
using WinWork.UI.Help;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views
{
    public partial class WidgetControlBar : Window
    {
        [DllImport("shell32.dll")]
        private static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct APPBARDATA
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public int lParam;
        }

        private const uint ABM_GETTASKBARPOS = 0x00000005;

        private GlobalSearchViewModel? _viewModel;

        public WidgetControlBar(GlobalSearchViewModel? viewModel = null)
        {
            InitializeComponent();
            if (viewModel != null)
            {
                _viewModel = viewModel;
                DataContext = viewModel;
                viewModel.PropertyChanged += ViewModel_PropertyChanged;
            }
            WindowTracking.Track(this, "WidgetControlBar");
            Loaded += OnLoaded;
            Deactivated += OnDeactivated;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            PositionAboveTaskbar();
            SyncButtonStates();
            SubscribeToWidgetChanges();
            ApplyStyling();
        }

        private void ApplyStyling()
        {
            try
            {
                var svc = (App.Current as App)?.Services?.GetService<ISettingsService>();
                WindowStylingHelper.ApplyConsistentStyling(this, svc);
            }
            catch { }
        }

        private void OnDeactivated(object? sender, EventArgs e)
        {
            // Delay popup close so click events on popup children (like Advanced Search) can fire first
            Dispatcher.BeginInvoke(
                () => { if (!IsActive && !QuickSearchBox.IsFocused) QuickSearchPopup.IsOpen = false; },
                System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(GlobalSearchViewModel.SearchResults)
                or nameof(GlobalSearchViewModel.IsLoading)
                or nameof(GlobalSearchViewModel.ShowNoResults)
                or nameof(GlobalSearchViewModel.SearchText))
            {
                UpdateQuickSearchPopup();
            }
            else if (e.PropertyName == nameof(GlobalSearchViewModel.SelectedResult) &&
                     _viewModel?.SelectedResult != null)
            {
                QuickSearchList.ScrollIntoView(_viewModel.SelectedResult);
            }
        }

        private void UpdateQuickSearchPopup()
        {
            if (_viewModel == null)
            {
                QuickSearchPopup.IsOpen = false;
                return;
            }

            var hasQuery = !string.IsNullOrWhiteSpace(_viewModel.SearchText);
            QuickSearchPopup.IsOpen = hasQuery &&
                (_viewModel.IsLoading ||
                 _viewModel.SearchResults.Count > 0 ||
                 _viewModel.ShowNoResults);
        }

        private void PositionAboveTaskbar()
        {
            try
            {
                var taskbarData = new APPBARDATA
                {
                    cbSize = (uint)Marshal.SizeOf(typeof(APPBARDATA))
                };
                SHAppBarMessage(ABM_GETTASKBARPOS, ref taskbarData);

                var screenWidth = SystemParameters.PrimaryScreenWidth;
                var screenHeight = SystemParameters.PrimaryScreenHeight;

                // Centre horizontally
                Left = (screenWidth - ActualWidth) / 2;

                var margin = 8;
                if (taskbarData.rc.Top > screenHeight / 2)
                    Top = taskbarData.rc.Top - ActualHeight - margin;
                else
                    Top = screenHeight - ActualHeight - 50;

                // Clamp
                if (Top < 0 || Top > screenHeight - ActualHeight)
                    Top = screenHeight - ActualHeight - 50;
                if (Left < 0)
                    Left = margin;
                if (Left + ActualWidth > screenWidth)
                    Left = screenWidth - ActualWidth - margin;
            }
            catch
            {
                Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2;
                Top = SystemParameters.PrimaryScreenHeight - ActualHeight - 50;
            }
        }

        private void SyncButtonStates()
        {
            var app = App.Current as App;
            if (app == null) return;

            TerminalToggle.Tag = app.ActiveTerminalWidget?.IsVisible == true ? "active" : null;
        }

        private void SubscribeToWidgetChanges()
        {
            var app = App.Current as App;
            if (app == null) return;

            void Subscribe(Window? w)
            {
                if (w == null) return;
                w.IsVisibleChanged += (_, _) => SyncButtonStates();
            }

            Subscribe(app.ActiveTerminalWidget);
        }

        private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Don't drag when the click is anywhere inside the quick-search container
            // (icon, text area, or padding).  Walking ancestors for a TextBox alone misses
            // clicks on the magnifying-glass icon, which prevented the TextBox from gaining focus.
            if (e.OriginalSource is DependencyObject src && IsDescendantOf(QuickSearchBorder, src))
            {
                QuickSearchBox.Focus();
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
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

        private void QuickSearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    var toOpen = _viewModel?.SelectedResult;
                    if (toOpen != null && toOpen.IsActionable)
                        _viewModel?.OpenItemCommand.Execute(toOpen);
                    else
                    {
                        var query = QuickSearchBox.Text?.Trim() ?? string.Empty;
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
            if (_viewModel == null || _viewModel.SearchResults.Count == 0) return;

            var results = _viewModel.SearchResults;
            int currentIndex = _viewModel.SelectedResult != null
                ? results.IndexOf(_viewModel.SelectedResult)
                : -1;

            int next = currentIndex + direction;
            while (next >= 0 && next < results.Count)
            {
                if (results[next].IsActionable)
                {
                    _viewModel.SelectItem(results[next]);
                    QuickSearchList.ScrollIntoView(results[next]);
                    return;
                }
                next += direction;
            }
        }

        private void QuickSearchItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe &&
                fe.DataContext is SearchResultItemViewModel item &&
                item.IsActionable)
            {
                _viewModel?.OpenItemCommand.Execute(item);
                ClearSearch();
            }
        }

        private void ClearSearch()
        {
            if (_viewModel != null)
                _viewModel.SearchText = string.Empty;
            else
                QuickSearchBox.Clear();
            QuickSearchPopup.IsOpen = false;
        }

        private void AdvancedSearch_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            var query = QuickSearchBox.Text?.Trim() ?? string.Empty;
            ClearSearch();
            (App.Current as App)?.ShowGlobalSearch(query);
        }

        private void RecentItems_Click(object sender, RoutedEventArgs e)
            => (App.Current as App)?.ToggleRecentItemsWidget();
        private void Weather_Click(object sender, RoutedEventArgs e)
            => (App.Current as App)?.ShowWeatherWidget();

        private void TerminalToggle_Click(object sender, RoutedEventArgs e)
        {
            var app = App.Current as App;
            if (app == null) return;
            if (app.ActiveTerminalWidget?.IsVisible == true)
                app.HideDesktopTerminalWorkspaceWidget();
            else
                app.ShowDesktopTerminalWorkspaceWidget();

            Dispatcher.BeginInvoke(SyncButtonStates, System.Windows.Threading.DispatcherPriority.Background);
        }

        private void HomeButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var mainWindow = Application.Current.MainWindow;
                if (mainWindow == null) return;

                if (mainWindow.WindowState == WindowState.Minimized)
                    mainWindow.WindowState = WindowState.Normal;

                if (!mainWindow.IsVisible)
                    mainWindow.Show();

                mainWindow.Activate();
                mainWindow.Focus();
            }
            catch { }
        }

        private void ToDoButton_Click(object sender, RoutedEventArgs e)
        {
            OpenToDoWindow();
        }

        private void TodoListButton_Click(object sender, RoutedEventArgs e)
        {
            OpenTodoListWindow();
        }

        private async void TasksButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var services = (App.Current as App)?.Services;
                var linkService = services?.GetService<WinWork.Core.Interfaces.ILinkService>();
                if (linkService != null)
                {
                    var allLinks = await linkService.GetAllLinksFlatAsync();
                    var recentTasks = allLinks
                        .Where(l => l.Type == WinWork.Models.LinkType.ToDo)
                        .OrderByDescending(l => l.UpdatedAt)
                        .Take(3)
                        .ToList();
                    RecentTasksList.ItemsSource = recentTasks;
                }
                else
                {
                    RecentTasksList.ItemsSource = null;
                }
                TasksPopup.IsOpen = true;
            }
            catch
            {
                TasksPopup.IsOpen = true;
            }
        }

        private void RecentTaskItem_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is WinWork.Models.Link link)
            {
                TasksPopup.IsOpen = false;
                OpenEditForm(link);
            }
        }

        private void OpenToDoWindow_Click(object sender, MouseButtonEventArgs e)
        {
            TasksPopup.IsOpen = false;
            OpenToDoWindow();
        }

        private void OpenTodoListWindow_Click(object sender, MouseButtonEventArgs e)
        {
            TasksPopup.IsOpen = false;
            OpenTodoListWindow();
        }

        private void OpenToDoWindow()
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
            catch { }
        }

        private void OpenTodoListWindow()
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
            catch { }
        }

        private async void WhiteboardButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var services = (App.Current as App)?.Services;
                var linkService = services?.GetService<WinWork.Core.Interfaces.ILinkService>();
                if (linkService != null)
                {
                    var allLinks = await linkService.GetAllLinksFlatAsync();
                    var recentWhiteboards = allLinks
                        .Where(l => l.Type == WinWork.Models.LinkType.Whiteboard)
                        .OrderByDescending(l => l.UpdatedAt)
                        .Take(3)
                        .ToList();
                    RecentWhiteboardsList.ItemsSource = recentWhiteboards;
                }
                else
                {
                    RecentWhiteboardsList.ItemsSource = null;
                }
                WhiteboardPopup.IsOpen = true;
            }
            catch
            {
                WhiteboardPopup.IsOpen = true;
            }
        }

        private void RecentWhiteboardItem_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is WinWork.Models.Link link)
            {
                WhiteboardPopup.IsOpen = false;
                _ = OpenLinkById(link.Id);
            }
        }

        private async void NewWhiteboard_Click(object sender, MouseButtonEventArgs e)
        {
            WhiteboardPopup.IsOpen = false;
            try
            {
                await WinWork.UI.Services.WhiteboardLauncher.CreateAndOpenAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to create whiteboard: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async System.Threading.Tasks.Task OpenLinkById(int linkId)
        {
            try
            {
                var services = (App.Current as App)?.Services;
                var linkService = services?.GetService<WinWork.Core.Interfaces.ILinkService>();
                if (linkService != null)
                    await linkService.OpenLinkAsync(linkId);
            }
            catch { }
        }

        private void OpenEditForm(WinWork.Models.Link link)
        {
            try
            {
                var services = (App.Current as App)?.Services;
                var settingsService = services?.GetService<WinWork.Core.Services.ISettingsService>();
                var linkService = services?.GetService<WinWork.Core.Interfaces.ILinkService>();

                var dialogViewModel = new LinkDialogViewModel(settingsService);
                dialogViewModel.SetEditMode(link);

                var dialog = new LinkDialog(dialogViewModel);
                dialog.Topmost = true;

                dialogViewModel.LinkSaved += async (s, e) =>
                {
                    try
                    {
                        dialogViewModel.ValidationMessage = string.Empty;
                        if (linkService != null)
                        {
                            if (e.IsEditMode)
                                await linkService.UpdateLinkAsync(e.Link);
                            else
                                await linkService.CreateLinkAsync(e.Link);
                        }
                        dialog.Dispatcher.Invoke(() =>
                        {
                            dialog.DialogResult = true;
                            dialog.Close();
                        });
                    }
                    catch (ArgumentException argEx)
                    {
                        dialog.Dispatcher.Invoke(() => dialogViewModel.ValidationMessage = argEx.Message);
                    }
                    catch (Exception ex)
                    {
                        dialog.Dispatcher.Invoke(() =>
                            MessageBox.Show($"Failed to save: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error));
                    }
                };

                dialogViewModel.LinkDeleted += async (s, e) =>
                {
                    try
                    {
                        if (linkService != null)
                            await linkService.DeleteLinkAsync(e.Link.Id);
                        dialog.Dispatcher.Invoke(() =>
                        {
                            dialog.DialogResult = true;
                            dialog.Close();
                        });
                    }
                    catch (Exception ex)
                    {
                        dialog.Dispatcher.Invoke(() =>
                            MessageBox.Show($"Failed to delete: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error));
                    }
                };

                dialog.ShowDialog();
            }
            catch { }
        }

        private async void SpreadsheetButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var services = (App.Current as App)?.Services;
                var linkService = services?.GetService<WinWork.Core.Interfaces.ILinkService>();
                if (linkService != null)
                {
                    var allLinks = await linkService.GetAllLinksFlatAsync();
                    var recentSpreadsheets = allLinks
                        .Where(l => l.Type == WinWork.Models.LinkType.Spreadsheet)
                        .OrderByDescending(l => l.UpdatedAt)
                        .Take(3)
                        .ToList();
                    RecentSpreadsheetsList.ItemsSource = recentSpreadsheets;
                }
                else
                {
                    RecentSpreadsheetsList.ItemsSource = null;
                }
                SpreadsheetPopup.IsOpen = true;
            }
            catch
            {
                SpreadsheetPopup.IsOpen = true;
            }
        }

        private void RecentSpreadsheetItem_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is WinWork.Models.Link link)
            {
                SpreadsheetPopup.IsOpen = false;
                _ = OpenLinkById(link.Id);
            }
        }

        private async void NewSpreadsheet_Click(object sender, MouseButtonEventArgs e)
        {
            SpreadsheetPopup.IsOpen = false;
            try
            {
                await WinWork.UI.Services.SpreadsheetLauncher.CreateAndOpenAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to create spreadsheet: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void AddButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var mainWindow = Application.Current.MainWindow as MainWindow;
                if (mainWindow?.ViewModel is MainWindowViewModel vm)
                    _ = vm.AddLinkAsync(null);
            }
            catch { }
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var win = new SettingsWindow { Topmost = true };
                win.Show();
            }
            catch { }
        }

        private void HelpButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                HelpLauncher.Show("control-bar");
            }
            catch { }
        }

        private async void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Hide();
            try
            {
                if (App.Current is App app)
                    await app.SetWidgetControlBarVisibleAsync(false);
            }
            catch { }
        }
    }
}
