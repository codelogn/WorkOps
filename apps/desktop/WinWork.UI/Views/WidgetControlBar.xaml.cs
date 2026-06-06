using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using WinWork.UI.Utils;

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

        public WidgetControlBar()
        {
            InitializeComponent();
            WindowTracking.Track(this, "WidgetControlBar");
            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            PositionAboveTaskbar();
            SyncButtonStates();
            SubscribeToWidgetChanges();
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

            SearchToggle.Tag  = app.ActiveSearchBar?.IsVisible  == true ? "active" : null;
            TerminalToggle.Tag = app.ActiveTerminalWidget?.IsVisible == true ? "active" : null;
            EdgeDockToggle.Tag = app.ActiveEdgeDock?.IsVisible  == true ? "active" : null;
            DockBarToggle.Tag = app.ActiveDockBar?.IsVisible   == true ? "active" : null;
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

            Subscribe(app.ActiveSearchBar);
            Subscribe(app.ActiveTerminalWidget);
            Subscribe(app.ActiveEdgeDock);
            Subscribe(app.ActiveDockBar);
        }

        private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Don't start a window drag when the click lands in the quick-search field —
            // otherwise the TextBox can never receive focus / caret placement.
            if (e.OriginalSource is DependencyObject src && FindAncestor<System.Windows.Controls.TextBox>(src) != null)
                return;

            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private static T? FindAncestor<T>(DependencyObject? node) where T : DependencyObject
        {
            while (node != null)
            {
                if (node is T match) return match;
                node = System.Windows.Media.VisualTreeHelper.GetParent(node)
                       ?? System.Windows.LogicalTreeHelper.GetParent(node);
            }
            return null;
        }

        private void QuickSearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (QuickSearchPlaceholder != null)
                QuickSearchPlaceholder.Visibility =
                    string.IsNullOrEmpty(QuickSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void QuickSearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                var query = QuickSearchBox.Text?.Trim() ?? string.Empty;
                (App.Current as App)?.ShowGlobalSearch(query);
                QuickSearchBox.Clear();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                QuickSearchBox.Clear();
                e.Handled = true;
            }
        }

        private void WinWorkButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var mainWindow = Application.Current.MainWindow;
                if (mainWindow == null) return;
                if (mainWindow.IsVisible)
                {
                    mainWindow.Activate();
                    mainWindow.Focus();
                }
                else
                {
                    mainWindow.Show();
                }
            }
            catch { }
        }

        private void SearchToggle_Click(object sender, RoutedEventArgs e)
        {
            var app = App.Current as App;
            if (app == null) return;
            if (app.ActiveSearchBar?.IsVisible == true)
                app.HideDesktopSearchWidget();
            else
                app.ShowDesktopSearchWidget();

            Dispatcher.BeginInvoke(SyncButtonStates, System.Windows.Threading.DispatcherPriority.Background);
        }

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

        private void EdgeDockToggle_Click(object sender, RoutedEventArgs e)
        {
            var app = App.Current as App;
            if (app == null) return;
            if (app.ActiveEdgeDock?.IsVisible == true)
                app.HideEdgeDock();
            else
                app.ShowEdgeDock();

            Dispatcher.BeginInvoke(SyncButtonStates, System.Windows.Threading.DispatcherPriority.Background);
        }

        private void DockBarToggle_Click(object sender, RoutedEventArgs e)
        {
            var app = App.Current as App;
            if (app == null) return;
            if (app.ActiveDockBar?.IsVisible == true)
                app.HideDockBar();
            else
                app.ShowDockBar();

            Dispatcher.BeginInvoke(SyncButtonStates, System.Windows.Threading.DispatcherPriority.Background);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Hide();
        }
    }
}
