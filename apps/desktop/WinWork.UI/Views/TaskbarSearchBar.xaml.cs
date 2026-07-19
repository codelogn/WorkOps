using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Services;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views
{
    public partial class TaskbarSearchBar : Window
    {
        #region Windows API for positioning and behavior
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, ref RECT rectangle);
        
        [DllImport("shell32.dll")]
        private static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);
        
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint ABM_GETTASKBARPOS = 0x00000005;
        
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top; 
            public int Right;
            public int Bottom;
        }
        
        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public int lParam;
        }
        
        #endregion
        
        private readonly GlobalSearchViewModel _viewModel;
        private bool _isExpanded = false;
        private bool _isMouseOver = false;
        private DispatcherTimer? _positionSaveTimer;
        
        public TaskbarSearchBar(GlobalSearchViewModel viewModel)
        {
            InitializeComponent();
            WindowTracking.Track(this, "SearchBar");
            _viewModel = viewModel;
            DataContext = _viewModel;
            
            // Apply consistent styling
            try
            {
                var settingsService = (App.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
                WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
            }
            catch { }
            
            // Subscribe to search results changes
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            
            // Position window near taskbar
            Loaded += TaskbarSearchBar_Loaded;
            
            // Handle focus and activation
            Deactivated += TaskbarSearchBar_Deactivated;
        }
        
        private void TaskbarSearchBar_Loaded(object sender, RoutedEventArgs e)
        {
            RestorePositionAsync();
            // Display mode (Topmost/Normal/Desktop) is applied by WidgetDisplayMode.Apply in App.ShowDesktopSearchWidget.
        }
        
        private void PositionNearTaskbar()
        {
            try
            {
                // Get taskbar position
                var taskbarData = new APPBARDATA
                {
                    cbSize = (uint)Marshal.SizeOf(typeof(APPBARDATA))
                };
                
                SHAppBarMessage(ABM_GETTASKBARPOS, ref taskbarData);
                
                var taskbarRect = taskbarData.rc;
                var screenWidth = SystemParameters.PrimaryScreenWidth;
                var screenHeight = SystemParameters.PrimaryScreenHeight;

                // Position search bar in bottom-right corner, above the taskbar.
                var margin = 10;
                this.Left = screenWidth - this.Width - margin;

                // Only trust the taskbar rect when it reports a real bottom-edge taskbar; otherwise
                // (API returned nothing / taskbar is top/left/right) fall back to the bottom of the
                // screen. Without this, a zero rect produces a negative Top and the bar lands
                // off-screen — which looks like "the widget never appeared".
                if (taskbarRect.Top > screenHeight / 2)
                    this.Top = taskbarRect.Top - this.Height - margin;
                else
                    this.Top = screenHeight - this.Height - 50;

                // Final clamp so the bar can never be positioned off the visible screen.
                if (this.Top < 0 || this.Top > screenHeight - this.Height)
                    this.Top = screenHeight - this.Height - 50;
                if (this.Left < 0 || this.Left > screenWidth - this.Width)
                    this.Left = screenWidth - this.Width - margin;
            }
            catch
            {
                // Fallback positioning
                this.Left = SystemParameters.PrimaryScreenWidth - this.Width - 10;
                this.Top = SystemParameters.PrimaryScreenHeight - this.Height - 50;
            }
        }
        
        private void ViewModel_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(GlobalSearchViewModel.SearchResults)
                or nameof(GlobalSearchViewModel.IsLoading)
                or nameof(GlobalSearchViewModel.ShowNoResults)
                or nameof(GlobalSearchViewModel.SearchText))
            {
                UpdateSearchResultsPopup();
            }
            else if (e.PropertyName == nameof(GlobalSearchViewModel.SelectedResult) &&
                     _viewModel.SelectedResult != null)
            {
                SearchResultsList.ScrollIntoView(_viewModel.SelectedResult);
            }
        }

        private void UpdateSearchResultsPopup()
        {
            var hasQuery = !string.IsNullOrWhiteSpace(_viewModel.SearchText);
            SearchResultsPopup.IsOpen = hasQuery &&
                (_viewModel.IsLoading ||
                 _viewModel.SearchResults.Count > 0 ||
                 _viewModel.ShowNoResults);
        }
        
        private void Window_MouseEnter(object sender, MouseEventArgs e)
        {
            _isMouseOver = true;
            ExpandSearchBar();
        }
        
        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            _isMouseOver = false;
            
            // Delay collapse to allow for clicking
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_isMouseOver && !SearchBox.IsFocused)
                {
                    CollapseSearchBar();
                }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }
        
        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                var toOpen = _viewModel.SelectedResult ?? _viewModel.GetFirstActionableResult();
                if (toOpen != null)
                {
                    _viewModel.OpenItemCommand.Execute(toOpen);
                    ClearAndCollapse();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                MoveSelection(+1);
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                MoveSelection(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                ClearAndCollapse();
                e.Handled = true;
            }
        }

        private void MoveSelection(int direction)
        {
            if (_viewModel.SearchResults.Count == 0) return;
            var results = _viewModel.SearchResults;
            int current = _viewModel.SelectedResult != null
                ? results.IndexOf(_viewModel.SelectedResult)
                : -1;
            int next = current + direction;
            while (next >= 0 && next < results.Count)
            {
                if (results[next].IsActionable)
                {
                    _viewModel.SelectItem(results[next]);
                    SearchResultsList.ScrollIntoView(results[next]);
                    return;
                }
                next += direction;
            }
        }

        internal void SearchResultItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe &&
                fe.DataContext is SearchResultItemViewModel item &&
                item.IsActionable)
            {
                _viewModel.OpenItemCommand.Execute(item);
                ClearAndCollapse();
                e.Handled = true;
            }
        }
        
        private void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            var firstResult = _viewModel.GetFirstActionableResult();
            if (!string.IsNullOrWhiteSpace(_viewModel.SearchText) && firstResult != null)
            {
                _viewModel.OpenItemCommand.Execute(firstResult);
                ClearAndCollapse();
            }
        }
        
        private void TaskbarSearchBar_Deactivated(object sender, EventArgs e)
        {
            if (!_isMouseOver)
            {
                CollapseSearchBar();
            }
        }
        
        private void ExpandSearchBar()
        {
            if (!_isExpanded)
            {
                _isExpanded = true;
                this.Width = 300;
                this.Opacity = 1.0;
                SearchBox.Focus();
            }
        }
        
        private void CollapseSearchBar()
        {
            if (_isExpanded && string.IsNullOrWhiteSpace(_viewModel.SearchText))
            {
                _isExpanded = false;
                this.Width = 60; // Show just the icon
                this.Opacity = 0.7;
                SearchResultsPopup.IsOpen = false;
                SearchBox.Clear();
            }
        }
        
        private void ClearAndCollapse()
        {
            _viewModel.SearchText = string.Empty;
            SearchResultsPopup.IsOpen = false;
            CollapseSearchBar();
        }
        
        // Method to show search bar (called from global hotkey or tray)
        public void ShowAndFocus()
        {
            this.Show();
            this.Activate();
            ExpandSearchBar();
            SearchBox.Focus();
        }
        
        // Method to toggle visibility
        public void ToggleVisibility()
        {
            if (this.IsVisible)
            {
                this.Hide();
            }
            else
            {
                ShowAndFocus();
            }
        }

        // ── Drag support ──────────────────────────────────────────────────────
        
        private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 1)
            {
                DragMove();
                e.Handled = true;
            }
        }

        private void Window_LocationChanged(object? sender, EventArgs e)
        {
            // Debounce position save (500ms after last move)
            if (_positionSaveTimer == null)
            {
                _positionSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _positionSaveTimer.Tick += async (s, args) =>
                {
                    _positionSaveTimer.Stop();
                    await SavePositionAsync();
                };
            }
            _positionSaveTimer.Stop();
            _positionSaveTimer.Start();
        }

        // ── Position persistence ──────────────────────────────────────────────
        
        private async void RestorePositionAsync()
        {
            try
            {
                var svc = ((App?)App.Current)?.Services?.GetService<ISettingsService>();
                if (svc == null)
                {
                    PositionNearTaskbar();
                    return;
                }

                var leftStr = await svc.GetSettingAsync("SearchWidget.Left");
                var topStr = await svc.GetSettingAsync("SearchWidget.Top");

                if (double.TryParse(leftStr, out double left) && double.TryParse(topStr, out double top))
                {
                    // Validate position is on-screen
                    var workArea = SystemParameters.WorkArea;
                    if (left >= workArea.Left && left + Width <= workArea.Right &&
                        top >= workArea.Top && top + Height <= workArea.Bottom)
                    {
                        Left = left;
                        Top = top;
                        return;
                    }
                }

                // No saved position or off-screen — use default
                PositionNearTaskbar();
            }
            catch
            {
                PositionNearTaskbar();
            }
        }

        private async System.Threading.Tasks.Task SavePositionAsync()
        {
            try
            {
                var svc = ((App?)App.Current)?.Services?.GetService<ISettingsService>();
                if (svc == null) return;

                await svc.SetSettingAsync("SearchWidget.Left", Left.ToString("F0"));
                await svc.SetSettingAsync("SearchWidget.Top", Top.ToString("F0"));
            }
            catch { }
        }
    }
}