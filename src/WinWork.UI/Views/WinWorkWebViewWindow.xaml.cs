using System;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Wpf;
using WinWork.UI.ViewModels;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class WinWorkWebViewWindow : Window
{
    private readonly WebViewWindowViewModel _viewModel;

    public WinWorkWebViewWindow(string initialUrl, string title = "Web View")
    {
        InitializeComponent();

        _viewModel = new WebViewWindowViewModel(initialUrl, title);
        DataContext = _viewModel;

        ApplyConsistentStyling();
        
        Loaded += async (s, e) =>
        {
            await WebView.EnsureCoreWebView2Async(null);
            
            // Subscribe to WebView navigation events
            WebView.CoreWebView2.HistoryChanged += (sender, args) =>
            {
                _viewModel.CanGoBack = WebView.CanGoBack;
                _viewModel.CanGoForward = WebView.CanGoForward;
            };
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
