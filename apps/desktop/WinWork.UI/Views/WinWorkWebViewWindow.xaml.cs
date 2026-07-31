using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Wpf;
using WinWork.UI.ViewModels;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class WinWorkWebViewWindow : Window
{
    private readonly WebViewWindowViewModel _viewModel;
    private double _webViewOpacityFraction = 0.85;

    // Win32 interop for applying OS-level transparency to WebView2 child HWND
    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumChildWindowsProc lpEnumFunc, IntPtr lParam);

    private delegate bool EnumChildWindowsProc(IntPtr hWnd, IntPtr lParam);

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x80000;
    private const uint LWA_ALPHA = 0x2;

    public WinWorkWebViewWindow(string initialUrl, string title = "Web View")
    {
        InitializeComponent();

        _viewModel = new WebViewWindowViewModel(initialUrl, title);
        DataContext = _viewModel;

        WindowStylingHelper.SetStyleProfile(this, WindowStyleProfile.WebView);
        ApplyConsistentStyling();
        
        Loaded += async (s, e) =>
        {
            // null = process-wide default environment (user-data folder set at startup by
            // SharedWebView2Environment.Configure()). This window binds Source in XAML, so the
            // control self-initializes with the default environment before this runs.
            await WebView.EnsureCoreWebView2Async(null);

            // Make WebView2's own background transparent so page CSS transparency shows through
            WebView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0, 0, 0, 0);
            
            // Subscribe to WebView navigation events
            WebView.CoreWebView2.HistoryChanged += (sender, args) =>
            {
                _viewModel.CanGoBack = WebView.CanGoBack;
                _viewModel.CanGoForward = WebView.CanGoForward;
            };

            // Inject transparency CSS after each page finishes loading
            WebView.CoreWebView2.NavigationCompleted += async (navSender, navArgs) =>
            {
                await InjectTransparencyCss();
            };

            // Also inject for the initial page if already loaded
            await InjectTransparencyCss();

            // Apply OS-level transparency to WebView2's child HWND(s)
            // This is needed because WPF's Window.Opacity doesn't affect the WebView2 HWND
            ApplyTransparencyToWebViewHwnd();
        };
    }

    private async void ApplyConsistentStyling()
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;
            
            try { WindowStylingHelper.ApplyModernChrome(this); } catch { }
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);

            // Override with WebView-specific opacity (separate from main window opacity)
            // Apply immediately and also after a delay to win the race with WindowStylingHelper's async void
            await ApplyWebViewOpacity(settingsService);
        }
        catch { }
    }

    private async Task ApplyWebViewOpacity(WinWork.Core.Services.ISettingsService? settingsService)
    {
        if (settingsService == null) return;
        try
        {
            var webViewOpacity = await settingsService.GetWebViewOpacityAsync();
            if (webViewOpacity >= 20 && webViewOpacity <= 100)
            {
                _webViewOpacityFraction = webViewOpacity / 100.0;
                Opacity = _webViewOpacityFraction;

                // Reapply after a short delay to ensure we override WindowStylingHelper's delayed apply
                var timer = new System.Windows.Threading.DispatcherTimer();
                timer.Interval = TimeSpan.FromMilliseconds(300);
                timer.Tick += (s, e) =>
                {
                    timer.Stop();
                    Opacity = _webViewOpacityFraction;
                };
                timer.Start();
            }
        }
        catch { }
    }

    /// <summary>
    /// Apply OS-level transparency to the WebView2's child HWND(s).
    /// WPF's Window.Opacity only affects WPF visual elements, not the WebView2 control
    /// which renders in its own HWND. This uses Win32 SetLayeredWindowAttributes to
    /// make the WebView2 surface semi-transparent so apps behind it show through.
    /// </summary>
    private void ApplyTransparencyToWebViewHwnd()
    {
        try
        {
            var hwndSource = PresentationSource.FromVisual(this) as HwndSource;
            if (hwndSource == null) return;

            byte alpha = (byte)(_webViewOpacityFraction * 255);

            EnumChildWindows(hwndSource.Handle, (hWnd, lParam) =>
            {
                int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                SetWindowLong(hWnd, GWL_EXSTYLE, exStyle | WS_EX_LAYERED);
                SetLayeredWindowAttributes(hWnd, 0, alpha, LWA_ALPHA);
                return true; // continue enumeration to cover all child HWNDs
            }, IntPtr.Zero);
        }
        catch { }
    }

    /// <summary>
    /// Inject CSS into the loaded webpage to make its background semi-transparent,
    /// allowing the desktop to show through the WebView2 content area.
    /// </summary>
    private async Task InjectTransparencyCss()
    {
        try
        {
            if (WebView.CoreWebView2 == null) return;

            var opacity = _webViewOpacityFraction;
            // Convert the opacity fraction to an alpha value for rgba
            // We make the page backgrounds semi-transparent while keeping text/content fully readable
            var script = $@"
                (function() {{
                    var styleId = 'winwork-transparency-css';
                    var existing = document.getElementById(styleId);
                    if (existing) existing.remove();
                    var style = document.createElement('style');
                    style.id = styleId;
                    style.textContent = `
                        html {{
                            background-color: rgba(255, 255, 255, {opacity:F2}) !important;
                        }}
                        body {{
                            background-color: rgba(255, 255, 255, {opacity:F2}) !important;
                        }}
                    `;
                    document.head.appendChild(style);
                }})();
            ";
            await WebView.CoreWebView2.ExecuteScriptAsync(script);
        }
        catch { }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            try { DragMove(); } catch { }
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (WebView.CanGoBack)
            WebView.GoBack();
    }

    private void ForwardButton_Click(object sender, RoutedEventArgs e)
    {
        if (WebView.CanGoForward)
            WebView.GoForward();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        WebView.Reload();
    }

    private void GoButton_Click(object sender, RoutedEventArgs e)
    {
        NavigateToUrl(_viewModel.CurrentUrl);
    }

    private void AddressBar_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            NavigateToUrl(_viewModel.CurrentUrl);
        }
    }

    private void NavigateToUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        // Ensure URL has protocol
        if (!url.StartsWith("http://") && !url.StartsWith("https://"))
        {
            url = "https://" + url;
        }

        try
        {
            WebView.Source = new Uri(url);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Invalid URL: {ex.Message}", "Navigation Error", 
                          MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void WebView_NavigationStarting(object sender, 
        Microsoft.Web.WebView2.Core.CoreWebView2NavigationStartingEventArgs e)
    {
        _viewModel.CurrentUrl = e.Uri;
    }

    private void WebView_NavigationCompleted(object sender, 
        Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess && WebView.CoreWebView2 != null)
        {
            _viewModel.CurrentUrl = WebView.Source?.ToString() ?? string.Empty;
            _viewModel.CanGoBack = WebView.CanGoBack;
            _viewModel.CanGoForward = WebView.CanGoForward;
        }
    }
}
