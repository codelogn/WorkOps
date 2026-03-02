using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;
using WinWork.Models;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

/// <summary>
/// Window that displays a slideshow of URLs cycling in WebView2 panels.
/// Supports layouts: Full Screen (1), Two Columns (2), Two Rows (2), Four Squares (4).
/// Each panel has its own URL list and refresh interval.
/// </summary>
public partial class SlideshowWindow : Window
{
    private readonly SlideshowConfig _config;
    private readonly string _linkName;
    private readonly List<WebView2> _webViews = new();
    private readonly List<DispatcherTimer> _timers = new();
    private readonly List<int> _currentUrlIndices = new(); // track which URL each panel is showing
    private bool _isPaused = false;
    private bool _isFullScreen = false;
    private WindowState _previousWindowState;
    private Thickness _previousBorderMargin;
    private CornerRadius _previousBorderCornerRadius;
    private CornerRadius _previousTitleBarCornerRadius;

    public SlideshowWindow(SlideshowConfig config, string linkName = "Slideshow")
    {
        InitializeComponent();

        _config = config;
        _linkName = linkName;
        TitleText.Text = $"🖼️ {linkName}";
        Title = linkName;

        ApplyConsistentStyling();
        BuildLayout();

        Loaded += async (s, e) => await InitializeWebViews();
        Closed += (s, e) => Cleanup();
        KeyDown += SlideshowWindow_KeyDown;
    }

    private void ApplyConsistentStyling()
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

    /// <summary>
    /// Build the Grid layout based on the SlideshowLayout configuration.
    /// </summary>
    private void BuildLayout()
    {
        PanelGrid.Children.Clear();
        PanelGrid.RowDefinitions.Clear();
        PanelGrid.ColumnDefinitions.Clear();
        _webViews.Clear();

        int panelCount = _config.Layout switch
        {
            SlideshowLayout.FullScreen => 1,
            SlideshowLayout.TwoColumns => 2,
            SlideshowLayout.TwoRows => 2,
            SlideshowLayout.FourSquares => 4,
            _ => 1
        };

        // Build grid structure
        switch (_config.Layout)
        {
            case SlideshowLayout.FullScreen:
                PanelGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                PanelGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                break;

            case SlideshowLayout.TwoColumns:
                PanelGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                PanelGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                PanelGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                break;

            case SlideshowLayout.TwoRows:
                PanelGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                PanelGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                PanelGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                break;

            case SlideshowLayout.FourSquares:
                PanelGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                PanelGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                PanelGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                PanelGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                break;
        }

        // Create WebView2 controls for each panel
        for (int i = 0; i < panelCount && i < _config.Panels.Count; i++)
        {
            var webView = new WebView2
            {
                Margin = new Thickness(2),
                DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 30, 30, 30)
            };

            // Set grid position
            switch (_config.Layout)
            {
                case SlideshowLayout.FullScreen:
                    Grid.SetRow(webView, 0);
                    Grid.SetColumn(webView, 0);
                    break;

                case SlideshowLayout.TwoColumns:
                    Grid.SetRow(webView, 0);
                    Grid.SetColumn(webView, i);
                    break;

                case SlideshowLayout.TwoRows:
                    Grid.SetRow(webView, i);
                    Grid.SetColumn(webView, 0);
                    break;

                case SlideshowLayout.FourSquares:
                    Grid.SetRow(webView, i / 2);
                    Grid.SetColumn(webView, i % 2);
                    break;
            }

            PanelGrid.Children.Add(webView);
            _webViews.Add(webView);
            _currentUrlIndices.Add(0);
        }
    }

    /// <summary>
    /// Initialize WebView2 controls and start timers.
    /// </summary>
    private async System.Threading.Tasks.Task InitializeWebViews()
    {
        for (int i = 0; i < _webViews.Count; i++)
        {
            try
            {
                var webView = _webViews[i];
                await webView.EnsureCoreWebView2Async(null);

                // Navigate to first URL
                var panel = _config.Panels[i];
                if (panel.Urls.Count > 0 && !string.IsNullOrWhiteSpace(panel.Urls[0]))
                {
                    var url = EnsureHttps(panel.Urls[0]);
                    webView.CoreWebView2.Navigate(url);
                }

                // Set up cycling timer if there are multiple URLs
                if (panel.Urls.Count > 1)
                {
                    var panelIndex = i; // capture for closure
                    var timer = new DispatcherTimer
                    {
                        Interval = TimeSpan.FromSeconds(Math.Max(5, panel.RefreshIntervalSeconds))
                    };
                    timer.Tick += (s, e) => CycleToNextUrl(panelIndex);
                    timer.Start();
                    _timers.Add(timer);
                }
                else
                {
                    _timers.Add(null!); // placeholder to keep indices aligned
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Slideshow] Error initializing panel {i}: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Advance a panel to its next URL, applying transition animation if configured.
    /// </summary>
    private async void CycleToNextUrl(int panelIndex)
    {
        if (_isPaused) return;
        if (panelIndex >= _config.Panels.Count || panelIndex >= _webViews.Count) return;

        var panel = _config.Panels[panelIndex];
        if (panel.Urls.Count <= 1) return;

        // Advance index, wrapping around
        _currentUrlIndices[panelIndex] = (_currentUrlIndices[panelIndex] + 1) % panel.Urls.Count;
        var nextUrl = panel.Urls[_currentUrlIndices[panelIndex]];

        if (!string.IsNullOrWhiteSpace(nextUrl))
        {
            try
            {
                var url = EnsureHttps(nextUrl);
                var webView = _webViews[panelIndex];
                var transition = panel.TransitionEffect;

                if (transition != SlideTransition.None && webView.CoreWebView2 != null)
                {
                    // Step 1: Inject exit animation on current page
                    var exitJs = GetExitAnimationJs(transition);
                    try
                    {
                        await webView.CoreWebView2.ExecuteScriptAsync(exitJs);
                    }
                    catch { /* page may have restricted JS execution */ }

                    // Step 2: Wait for exit animation to complete
                    await Task.Delay(450);

                    // Step 3: Hook NavigationCompleted to inject entrance animation
                    void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
                    {
                        webView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
                        if (args.IsSuccess)
                        {
                            _ = InjectEntranceAnimationAsync(webView, transition);
                        }
                    }
                    webView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;

                    // Step 4: Navigate to new URL
                    webView.CoreWebView2.Navigate(url);
                }
                else
                {
                    // No transition — instant navigate
                    webView.CoreWebView2?.Navigate(url);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Slideshow] Error navigating panel {panelIndex}: {ex.Message}");
            }
        }
        else
        {
            // Skip empty URLs and advance again
            CycleToNextUrl(panelIndex);
        }
    }

    /// <summary>
    /// Inject entrance animation JavaScript after navigation completes.
    /// </summary>
    private async Task InjectEntranceAnimationAsync(WebView2 webView, SlideTransition transition)
    {
        try
        {
            // Small delay to let the page render before animating in
            await Task.Delay(50);
            var entranceJs = GetEntranceAnimationJs(transition);
            if (webView.CoreWebView2 != null)
            {
                await webView.CoreWebView2.ExecuteScriptAsync(entranceJs);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Slideshow] Error injecting entrance animation: {ex.Message}");
        }
    }

    /// <summary>
    /// Get JavaScript that applies the EXIT (out) animation to the current page body.
    /// </summary>
    private static string GetExitAnimationJs(SlideTransition transition)
    {
        return transition switch
        {
            SlideTransition.Fade =>
                @"(function(){
                    document.body.style.transition = 'opacity 0.4s ease-out';
                    document.body.style.opacity = '0';
                })()",

            SlideTransition.SlideLeft =>
                @"(function(){
                    document.body.style.transition = 'transform 0.4s ease-in';
                    document.body.style.transform = 'translateX(-100%)';
                    document.body.style.overflow = 'hidden';
                })()",

            SlideTransition.SlideRight =>
                @"(function(){
                    document.body.style.transition = 'transform 0.4s ease-in';
                    document.body.style.transform = 'translateX(100%)';
                    document.body.style.overflow = 'hidden';
                })()",

            SlideTransition.SlideUp =>
                @"(function(){
                    document.body.style.transition = 'transform 0.4s ease-in';
                    document.body.style.transform = 'translateY(-100%)';
                    document.body.style.overflow = 'hidden';
                })()",

            SlideTransition.SlideDown =>
                @"(function(){
                    document.body.style.transition = 'transform 0.4s ease-in';
                    document.body.style.transform = 'translateY(100%)';
                    document.body.style.overflow = 'hidden';
                })()",

            _ => "(function(){})()"
        };
    }

    /// <summary>
    /// Get JavaScript that applies the ENTRANCE (in) animation to the newly loaded page.
    /// Sets the initial off-screen/invisible state, then animates to normal.
    /// </summary>
    private static string GetEntranceAnimationJs(SlideTransition transition)
    {
        return transition switch
        {
            SlideTransition.Fade =>
                @"(function(){
                    document.body.style.transition = 'none';
                    document.body.style.opacity = '0';
                    void document.body.offsetHeight; /* force reflow */
                    document.body.style.transition = 'opacity 0.4s ease-in';
                    document.body.style.opacity = '1';
                })()",

            SlideTransition.SlideLeft =>
                @"(function(){
                    document.body.style.transition = 'none';
                    document.body.style.transform = 'translateX(100%)';
                    document.body.style.overflow = 'hidden';
                    void document.body.offsetHeight;
                    document.body.style.transition = 'transform 0.4s ease-out';
                    document.body.style.transform = 'translateX(0)';
                    setTimeout(function(){ document.body.style.overflow = ''; }, 450);
                })()",

            SlideTransition.SlideRight =>
                @"(function(){
                    document.body.style.transition = 'none';
                    document.body.style.transform = 'translateX(-100%)';
                    document.body.style.overflow = 'hidden';
                    void document.body.offsetHeight;
                    document.body.style.transition = 'transform 0.4s ease-out';
                    document.body.style.transform = 'translateX(0)';
                    setTimeout(function(){ document.body.style.overflow = ''; }, 450);
                })()",

            SlideTransition.SlideUp =>
                @"(function(){
                    document.body.style.transition = 'none';
                    document.body.style.transform = 'translateY(100%)';
                    document.body.style.overflow = 'hidden';
                    void document.body.offsetHeight;
                    document.body.style.transition = 'transform 0.4s ease-out';
                    document.body.style.transform = 'translateY(0)';
                    setTimeout(function(){ document.body.style.overflow = ''; }, 450);
                })()",

            SlideTransition.SlideDown =>
                @"(function(){
                    document.body.style.transition = 'none';
                    document.body.style.transform = 'translateY(-100%)';
                    document.body.style.overflow = 'hidden';
                    void document.body.offsetHeight;
                    document.body.style.transition = 'transform 0.4s ease-out';
                    document.body.style.transform = 'translateY(0)';
                    setTimeout(function(){ document.body.style.overflow = ''; }, 450);
                })()",

            _ => "(function(){})()"
        };
    }

    private static string EnsureHttps(string url)
    {
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return "https://" + url;
        }
        return url;
    }

    /// <summary>
    /// Stop all timers and dispose WebView2 controls.
    /// </summary>
    private void Cleanup()
    {
        foreach (var timer in _timers)
        {
            timer?.Stop();
        }
        _timers.Clear();

        foreach (var webView in _webViews)
        {
            try { webView.Dispose(); } catch { }
        }
        _webViews.Clear();
    }

    #region Window Chrome Event Handlers

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            MaximizeButton_Click(sender, e);
        }
        else
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized 
            ? WindowState.Normal 
            : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        _isPaused = !_isPaused;
        PauseButton.Content = _isPaused ? "▶" : "⏸";
        PauseButton.ToolTip = _isPaused ? "Resume" : "Pause";
    }

    private void FullScreenButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleFullScreen();
    }

    private void SlideshowWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _isFullScreen)
        {
            ToggleFullScreen();
            e.Handled = true;
        }
    }

    private void ToggleFullScreen()
    {
        var outerBorder = (Border)((Grid)Content).Parent;
        // The Grid is Content, but outerBorder is the root Border wrapping it
        // Actually Content IS the Border
        var rootBorder = (Border)Content;
        var grid = (Grid)rootBorder.Child;
        var titleBar = (Border)grid.Children[0];

        if (!_isFullScreen)
        {
            // Save current state
            _previousWindowState = WindowState;
            _previousBorderMargin = rootBorder.Margin;
            _previousBorderCornerRadius = rootBorder.CornerRadius;
            _previousTitleBarCornerRadius = titleBar.CornerRadius;

            // Enter full screen: hide title bar, remove rounded corners, maximize
            titleBar.Visibility = Visibility.Collapsed;
            grid.RowDefinitions[0].Height = new GridLength(0);
            rootBorder.CornerRadius = new CornerRadius(0);
            rootBorder.BorderThickness = new Thickness(0);
            rootBorder.Margin = new Thickness(0);
            PanelGrid.Margin = new Thickness(0);

            WindowState = WindowState.Normal; // reset first to avoid taskbar overlap
            WindowState = WindowState.Maximized;

            _isFullScreen = true;
            FullScreenButton.ToolTip = "Exit Full Screen (ESC)";
        }
        else
        {
            // Exit full screen: restore title bar, corners, and previous state
            titleBar.Visibility = Visibility.Visible;
            grid.RowDefinitions[0].Height = new GridLength(40);
            rootBorder.CornerRadius = _previousBorderCornerRadius;
            rootBorder.BorderThickness = new Thickness(1);
            rootBorder.Margin = _previousBorderMargin;
            PanelGrid.Margin = new Thickness(4, 0, 4, 4);
            titleBar.CornerRadius = _previousTitleBarCornerRadius;

            WindowState = _previousWindowState;

            _isFullScreen = false;
            FullScreenButton.ToolTip = "Full Screen (ESC to exit)";
        }
    }

    #endregion
}
