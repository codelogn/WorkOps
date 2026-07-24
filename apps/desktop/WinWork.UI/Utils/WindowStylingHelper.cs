using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using WinWork.Core.Services;
using WinWork.UI.Views;

namespace WinWork.UI.Utils;

public enum WindowStyleProfile
{
    Default,
    WebView,
    AiChat
}

/// <summary>
/// Applies consistent transparency, background color, and chrome across WPF windows.
/// Caches resolved brushes to avoid re-parsing hex on every window open.
/// </summary>
public static class WindowStylingHelper
{
    public static readonly DependencyProperty StyleProfileProperty =
        DependencyProperty.RegisterAttached(
            "StyleProfile",
            typeof(WindowStyleProfile),
            typeof(WindowStylingHelper),
            new PropertyMetadata(WindowStyleProfile.Default));

    public static void SetStyleProfile(Window window, WindowStyleProfile profile)
        => window.SetValue(StyleProfileProperty, profile);

    public static WindowStyleProfile GetStyleProfile(Window window)
        => (WindowStyleProfile)window.GetValue(StyleProfileProperty);

    private static string? _cachedBackgroundHex;
    private static Brush? _cachedBackgroundBrush;
    private static string? _cachedAiChatBackgroundHex;
    private static Brush? _cachedAiChatBackgroundBrush;

    public static void InvalidateStyleCache()
    {
        _cachedBackgroundHex = null;
        _cachedBackgroundBrush = null;
        _cachedAiChatBackgroundHex = null;
        _cachedAiChatBackgroundBrush = null;
    }

    /// <summary>
    /// Updates the app-wide <c>DropdownBackgroundBrush</c> used by ComboBox popups and ContextMenus.
    /// Call after Settings changes the dropdown/popup background color so open DynamicResource consumers refresh.
    /// </summary>
    public static void SetDropdownBackgroundBrush(Brush? brush)
    {
        if (brush == null || Application.Current == null)
            return;

        try
        {
            if (brush.CanFreeze && !brush.IsFrozen)
                brush.Freeze();
            Application.Current.Resources["DropdownBackgroundBrush"] = brush;
        }
        catch { }
    }

    /// <summary>
    /// Parses a hex/CSS color and applies it as <c>DropdownBackgroundBrush</c>.
    /// </summary>
    public static bool TrySetDropdownBackgroundBrushFromHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        try
        {
            var conv = new BrushConverter();
            if (conv.ConvertFromString(hex) is Brush brush)
            {
                SetDropdownBackgroundBrush(brush);
                return true;
            }
        }
        catch { }

        return false;
    }

    public static void ApplyModernChrome(Window window)
    {
        if (window == null) return;

        try
        {
            var chrome = new System.Windows.Shell.WindowChrome
            {
                ResizeBorderThickness = new Thickness(6),
                CaptionHeight = 0,
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                UseAeroCaptionButtons = false,
                NonClientFrameEdges = System.Windows.Shell.NonClientFrameEdges.None
            };

            System.Windows.Shell.WindowChrome.SetWindowChrome(window, chrome);
        }
        catch { }
    }

    /// <summary>
    /// Resolves the Settings Application background brush (cached) for Default profile windows/popups.
    /// Safe for SpreadsheetWindow and other callers that need the same brush without full window chrome.
    /// </summary>
    public static async Task<Brush> GetResolvedBackgroundBrushAsync(ISettingsService? settingsService)
    {
        if (settingsService == null)
            return GetDefaultBrush();

        try
        {
            var useCommonStyle = await settingsService.GetUseCommonWindowStyleAsync();
            var brush = await ResolveBackgroundBrushAsync(settingsService, WindowStyleProfile.Default, useCommonStyle);
            return brush ?? GetDefaultBrush();
        }
        catch
        {
            return GetDefaultBrush();
        }
    }

    /// <summary>
    /// Applies a background brush to named borders under a root, including Popup children
    /// (which are not always reachable via VisualTreeHelper).
    /// </summary>
    public static void ApplyBrushToNamedBorders(DependencyObject? root, Brush background, params string[] borderNames)
    {
        if (root == null || background == null || borderNames == null || borderNames.Length == 0)
            return;

        try
        {
            var names = new HashSet<string>(borderNames, StringComparer.Ordinal);
            WalkLogicalTree(root, names, background);
        }
        catch { }
    }

    private static void WalkLogicalTree(DependencyObject current, HashSet<string> names, Brush background)
    {
        if (current is FrameworkElement fe &&
            !string.IsNullOrEmpty(fe.Name) &&
            names.Contains(fe.Name) &&
            fe is System.Windows.Controls.Border namedBorder)
        {
            namedBorder.Background = background;
        }

        // Popup.Child is not in the visual tree until open, but is available on the logical Popup
        if (current is System.Windows.Controls.Primitives.Popup popup && popup.Child is DependencyObject popupChild)
            WalkLogicalTree(popupChild, names, background);

        foreach (var child in LogicalTreeHelper.GetChildren(current))
        {
            if (child is DependencyObject childDo)
                WalkLogicalTree(childDo, names, background);
        }
    }

    public static async void ApplyConsistentStyling(Window window, ISettingsService? settingsService)
    {
        await ApplyConsistentStylingAsync(window, settingsService);
    }

    public static async Task ApplyConsistentStylingAsync(Window window, ISettingsService? settingsService)
    {
        if (window == null) return;

        try
        {
            if (!window.IsLoaded)
            {
                window.AllowsTransparency = true;
                window.WindowStyle = WindowStyle.None;
            }
            window.Background = Brushes.Transparent;

            if (settingsService == null)
            {
                window.Opacity = 0.95;
                if (window.Content is FrameworkElement content)
                {
                    var fallback = GetDefaultBrush();
                    ApplyBackgroundToContent(content, fallback);
                    ApplyBrushToNamedBorders(content, fallback, "SearchResultsBorder", "QuickSearchResultsBorder");
                }
                return;
            }

            var profile = GetStyleProfile(window);
            if (profile == WindowStyleProfile.Default && window is ChatWindow)
                profile = WindowStyleProfile.AiChat;
            if (profile == WindowStyleProfile.Default && window is WinWorkWebViewWindow)
                profile = WindowStyleProfile.WebView;

            var useCommonStyle = await settingsService.GetUseCommonWindowStyleAsync();
            var brush = await ResolveBackgroundBrushAsync(settingsService, profile, useCommonStyle);
            if (brush != null && window.Content is FrameworkElement root)
            {
                ApplyBackgroundToContent(root, brush);
                // Search result popups (Taskbar / Control Bar) use dedicated named borders
                ApplyBrushToNamedBorders(root, brush, "SearchResultsBorder", "QuickSearchResultsBorder");

                var timer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(200)
                };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    ApplyBackgroundToContent(root, brush);
                    ApplyBrushToNamedBorders(root, brush, "SearchResultsBorder", "QuickSearchResultsBorder");
                };
                timer.Start();
            }

            window.Opacity = await ResolveWindowOpacityAsync(settingsService, profile, useCommonStyle) / 100.0;

            await WindowGlowEffect.ApplyAsync(window, settingsService);
        }
        catch { }
    }

    /// <summary>
    /// Re-apply background and opacity to all open windows (e.g. after settings change).
    /// </summary>
    public static async void RefreshAllOpenWindows(ISettingsService settingsService)
    {
        try
        {
            InvalidateStyleCache();
            foreach (Window window in Application.Current.Windows)
                await ApplyConsistentStylingAsync(window, settingsService);
        }
        catch { }
    }

    /// <summary>
    /// Re-apply styling to open windows matching a profile (e.g. AI Chat opacity slider).
    /// </summary>
    public static async void RefreshWindowsForProfile(ISettingsService settingsService, WindowStyleProfile profile)
    {
        try
        {
            if (profile == WindowStyleProfile.AiChat)
                _cachedAiChatBackgroundHex = null;
            else if (profile == WindowStyleProfile.Default)
                _cachedBackgroundHex = null;

            foreach (Window window in Application.Current.Windows)
            {
                var windowProfile = GetStyleProfile(window);
                if (windowProfile == WindowStyleProfile.Default && window is ChatWindow)
                    windowProfile = WindowStyleProfile.AiChat;

                if (windowProfile == profile)
                    await ApplyConsistentStylingAsync(window, settingsService);
            }
        }
        catch { }
    }

    private static async Task<Brush?> ResolveBackgroundBrushAsync(
        ISettingsService settingsService,
        WindowStyleProfile profile,
        bool useCommonStyle)
    {
        if (profile == WindowStyleProfile.AiChat && !useCommonStyle)
        {
            var aiChatColor = await settingsService.GetAiChatBackgroundColorAsync();
            if (!string.IsNullOrWhiteSpace(aiChatColor))
                return GetOrParseBrush(aiChatColor, ref _cachedAiChatBackgroundHex, ref _cachedAiChatBackgroundBrush);
        }

        var globalColor = await settingsService.GetBackgroundColorAsync();
        if (string.IsNullOrWhiteSpace(globalColor))
            return GetDefaultBrush();

        return GetOrParseBrush(globalColor, ref _cachedBackgroundHex, ref _cachedBackgroundBrush);
    }

    private static async Task<int> ResolveWindowOpacityAsync(
        ISettingsService settingsService,
        WindowStyleProfile profile,
        bool useCommonStyle)
    {
        return profile switch
        {
            WindowStyleProfile.WebView => await settingsService.GetWebViewOpacityAsync(),
            WindowStyleProfile.AiChat when !useCommonStyle => await settingsService.GetAiChatOpacityAsync(),
            _ => await settingsService.GetBackgroundOpacityAsync()
        };
    }

    private static Brush GetOrParseBrush(string hex, ref string? cachedHex, ref Brush? cachedBrush)
    {
        if (cachedBrush != null && string.Equals(cachedHex, hex, StringComparison.OrdinalIgnoreCase))
            return cachedBrush;

        try
        {
            var conv = new BrushConverter();
            if (conv.ConvertFromString(hex) is Brush brush)
            {
                if (brush is SolidColorBrush solid)
                {
                    solid.Freeze();
                    cachedBrush = solid;
                }
                else
                {
                    cachedBrush = brush;
                }

                cachedHex = hex;
                return cachedBrush;
            }
        }
        catch { }

        return GetDefaultBrush();
    }

    private static Brush GetDefaultBrush()
    {
        var brush = new SolidColorBrush(Color.FromArgb(230, 43, 45, 48));
        brush.Freeze();
        return brush;
    }

    public static void ApplyBackgroundToContent(FrameworkElement content, Brush background)
    {
        try
        {
            if (content is System.Windows.Controls.Border border && border.Name == "MainBorder")
            {
                border.Background = background;
                return;
            }

            var mainBorder = FindChildByName<System.Windows.Controls.Border>(content, "MainBorder");
            if (mainBorder != null)
            {
                mainBorder.Background = background;
                return;
            }

            string[] knownBorderNames = { "DockPanel", "Root", "SearchResultsBorder", "QuickSearchResultsBorder" };
            foreach (var name in knownBorderNames)
            {
                var namedBorder = FindChildByName<System.Windows.Controls.Border>(content, name);
                if (namedBorder != null)
                {
                    namedBorder.Background = background;
                    return;
                }
            }

            if (content is System.Windows.Controls.Border contentBorder)
                contentBorder.Background = background;
            else if (content is System.Windows.Controls.Panel panel)
                panel.Background = background;
            else
            {
                var backgroundProperty = content.GetType().GetProperty("Background");
                if (backgroundProperty?.CanWrite == true)
                    backgroundProperty.SetValue(content, background);
            }
        }
        catch { }
    }

    public static T? FindChildByName<T>(DependencyObject parent, string name) where T : FrameworkElement
    {
        try
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T element && element.Name == name)
                    return element;

                var result = FindChildByName<T>(child, name);
                if (result != null)
                    return result;
            }
        }
        catch { }

        return null;
    }
}
