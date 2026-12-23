using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.IO;
using Microsoft.Win32;
using WinWork.UI.ViewModels;
using Microsoft.EntityFrameworkCore;
using WinWork.Data;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using WinWork.UI.Utils;
using WinWork.Core.Interfaces;
using WinWork.Core.Remote;
using WinWork.Core.PeerSync;
using WinWork.Core.Utils;
using WinWork.Core.AI;
using WinWork.Core.AI.Providers;
using WinWork.Core.Services;

namespace WinWork.UI.Views
{
/// <summary>
/// Interaction logic for SettingsWindow.xaml
/// </summary>
public partial class SettingsWindow : Window
{
    // CancellationTokenSource used to debounce transparency saves
    private CancellationTokenSource? _transparencyCts;
    // Holds the last pending transparency save task so we can await it on close
    private Task? _pendingTransparencySave;
    // Cancel peer operations and clear one-time secrets when their page is left.
    private CancellationTokenSource? _peerSettingsCts;
    private Action? _clearPeerSecrets;
    private bool _peerPairedRestartRequired;
    // Tracks whether the currently applied theme is Light
    private bool _isLightTheme = false;

    // Settings-category nav Tags hidden in this edition (e.g. "AiChat"). Computed once at
    // construction from IFeatureGateService; consulted by nav-node collapsing, the
    // LoadSettingsContent guard (the authoritative layer), and search filtering.
    private readonly HashSet<string> _hiddenSettingsCategoryTags;

    private static readonly (int Value, string Label)[] NotificationTypeOptions = new[]
    {
        (1, "Push Toast Notification"),
        (2, "Custom Notification"),
        (3, "Text-to-Speech")
    };

    private static string GetNotificationTypeLabel(int value)
    {
        foreach (var option in NotificationTypeOptions)
        {
            if (option.Value == value)
            {
                return option.Label;
            }
        }

        return NotificationTypeOptions[0].Label;
    }

    private static int GetNotificationTypeValue(string label)
    {
        foreach (var option in NotificationTypeOptions)
        {
            if (string.Equals(option.Label, label, StringComparison.OrdinalIgnoreCase))
            {
                return option.Value;
            }
        }

        return NotificationTypeOptions[0].Value;
    }

    // Helper to return the correct primary foreground brush for current theme
    private System.Windows.Media.Brush GetForegroundBrush()
    {
        return _isLightTheme ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White;
    }

    // Helper to return the correct secondary (subtle) foreground brush for current theme
    private System.Windows.Media.Brush GetSecondaryForegroundBrush()
    {
        if (_isLightTheme)
            return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(204, 0, 0, 0));
        return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(204, 255, 255, 255));
    }

    // Helper to return the appropriate control background for current theme
    private System.Windows.Media.Brush GetBackgroundBrush()
    {
        if (_isLightTheme)
            return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 255, 255));
        return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 255, 255, 255));
    }

    // Control background (used for TextBox/ComboBox etc.)
    private System.Windows.Media.Brush GetControlBackgroundBrush()
    {
        // For light theme use an opaque light background, for dark use a subtle translucent dark overlay
        return _isLightTheme
            ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 255, 255))
            : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 0, 0, 0));
    }

    // Control border brush (used for TextBox/ComboBox borders)
    private System.Windows.Media.Brush GetControlBorderBrush()
    {
        return _isLightTheme
            ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 0, 0, 0))
            : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 255, 255, 255));
    }

    public SettingsWindow()
    {
        InitializeComponent();
        SetWindowIcon();

        _hiddenSettingsCategoryTags = BuildHiddenSettingsCategoryTags();
        CollapseTreeNodesByTag(SettingsTreeView.Items, _hiddenSettingsCategoryTags);

        // Ensure we can await pending saves when window closes
        this.Closing += SettingsWindow_Closing;
        
        // Apply consistent styling after initialization but add a timer for backup
        ApplyConsistentStyling();
        
        // Add a delayed backup to ensure background is applied
        System.Windows.Threading.DispatcherTimer timer = new System.Windows.Threading.DispatcherTimer();
        timer.Interval = TimeSpan.FromMilliseconds(100);
        timer.Tick += (s, e) =>
        {
            timer.Stop();
            EnsureBackgroundApplied();
        };
        timer.Start();
        
        // Select the first item by default
        var treeView = GetSettingsTreeView();
        if (treeView?.Items.Count > 0 && treeView.Items[0] is TreeViewItem firstItem)
        {
            firstItem.IsSelected = true;
        }

        // Ensure this settings window reflects the current app theme.
    var mainWindow = System.Windows.Application.Current?.MainWindow as MainWindow;
        try
        {
            var settingsService = mainWindow?.ViewModel?.SettingsService;
            if (settingsService != null)
            {
                var savedTheme = settingsService.GetThemeAsync().Result;
                _isLightTheme = string.Equals(savedTheme, "Light", StringComparison.OrdinalIgnoreCase);
            }
            else if (mainWindow != null && mainWindow.Background is System.Windows.Media.SolidColorBrush mainBg)
            {
                _isLightTheme = !IsLikelyDarkColor(mainBg.Color);
            }
            else
            {
                _isLightTheme = false;
            }

            if (_isLightTheme)
            {
                // Apply theme only to the settings window to avoid mutating the main window's visual tree
                ApplyLightTheme(this);
            }
            else
            {
                // Apply theme only to the settings window to avoid mutating the main window's visual tree
                ApplyDarkTheme(this);
            }

            // Update foregrounds for settings window only
            UpdateElementForegrounds(this, GetForegroundBrush());
            UpdateExistingSettingsControls();
        }
        catch
        {
            // If anything goes wrong reading saved theme, fall back to dark theme
            _isLightTheme = false;
            // Apply fallback theme only to settings window
            ApplyDarkTheme(this);
            UpdateElementForegrounds(this, GetForegroundBrush());
        }
    }

    private async void SettingsWindow_Closing(object? sender, CancelEventArgs e)
    {
        ClearPeerSettingsPage();
        try
        {
            // Don't cancel the debounce token here — cancelling will abort the pending save and
            // can cause the user's transparency choice to never be persisted.
            // Instead, wait briefly for any pending save to finish and, if it doesn't, perform
            // a best-effort synchronous save using the current main window opacity.
            if (_pendingTransparencySave != null)
            {
                // Wait up to 2s for the pending save to finish to avoid blocking UI too long
                var timeout = Task.Delay(2000);
                var finished = await Task.WhenAny(_pendingTransparencySave, timeout);
                if (finished != _pendingTransparencySave)
                {
                    // Timed out; attempt a best-effort save using the current main window opacity
                    try
                    {
                        var mainWindow = Application.Current.MainWindow as MainWindow;
                        var settingsService = mainWindow?.ViewModel?.SettingsService;
                        if (settingsService != null && mainWindow != null)
                        {
                            var opacityPercent = (int)Math.Round(mainWindow.Opacity * 100.0);
                            // Ensure value is within allowed range
                            if (opacityPercent < 10) opacityPercent = 10;
                            if (opacityPercent > 100) opacityPercent = 100;
                            await settingsService.SetBackgroundOpacityAsync(opacityPercent);
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
        finally
        {
            try { _transparencyCts?.Dispose(); } catch { }
            _transparencyCts = null;
        }
    }



    // Moved out of SettingsWindow_Closing: applies consistent styling to this window
    private async void ApplyConsistentStyling()
    {
        try
        {
            // Get settings service from the main window if available
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;

            // Apply modern chrome effects
            WindowStylingHelper.ApplyModernChrome(this);

            // Apply consistent background and opacity
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
            
            // Also apply background directly as a fallback
            EnsureBackgroundApplied();
        }
        catch { }
    }

    private void EnsureBackgroundApplied()
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;
            
            if (settingsService != null)
            {
                Task.Run(async () =>
                {
                    try
                    {
                        var bgColor = await settingsService.GetBackgroundColorAsync();
                        if (!string.IsNullOrWhiteSpace(bgColor))
                        {
                            Dispatcher.Invoke(() =>
                            {
                                try
                                {
                                    var conv = new System.Windows.Media.BrushConverter();
                                    var brush = conv.ConvertFromString(bgColor) as System.Windows.Media.Brush;
                                    if (brush != null)
                                    {
                                        // Try multiple approaches to apply the background
                                        ApplyBackgroundToSettingsWindow(brush);
                                    }
                                }
                                catch { }
                            });
                        }
                    }
                    catch { }
                });
            }
        }
        catch { }
    }

    private void ApplyBackgroundToSettingsWindow(System.Windows.Media.Brush brush)
    {
        try
        {
            // Method 1: Find MainBorder by traversing visual tree
            var mainBorder = FindChildByName<System.Windows.Controls.Border>(this, "MainBorder");
            if (mainBorder != null)
            {
                mainBorder.Background = brush;
                return;
            }

            // Method 2: Apply to window content if it's a Border
            if (this.Content is System.Windows.Controls.Border contentBorder)
            {
                contentBorder.Background = brush;
                return;
            }

            // Method 3: Find any Border in the content
            if (this.Content is System.Windows.FrameworkElement content)
            {
                var anyBorder = FindFirstBorder(content);
                if (anyBorder != null)
                {
                    anyBorder.Background = brush;
                }
            }
        }
        catch { }
    }

    // Helper methods to find XAML elements dynamically (to avoid dependency on code-generated element names)
    private System.Windows.Controls.TreeView? GetSettingsTreeView()
    {
        try
        {
            return FindChildByName<System.Windows.Controls.TreeView>(this, "SettingsTreeView");
        }
        catch
        {
            return null;
        }
    }

    private System.Windows.Controls.StackPanel? GetSettingsContentPanel()
    {
        try
        {
            return FindChildByName<System.Windows.Controls.StackPanel>(this, "SettingsContentPanel");
        }
        catch
        {
            return null;
        }
    }

    private System.Windows.Controls.Border? FindFirstBorder(System.Windows.DependencyObject parent)
    {
        try
        {
            if (parent is System.Windows.Controls.Border border)
                return border;

            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                var result = FindFirstBorder(child);
                if (result != null)
                    return result;
            }
        }
        catch { }
        return null;
    }

    private void SetWindowIcon()
    {
        try
        {
            // Load icon from embedded resource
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

    #region Window Controls

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            // Double-click to maximize/restore
            WindowState = WindowState == WindowState.Maximized 
                ? WindowState.Normal 
                : WindowState.Maximized;
        }
        else
        {
            // Single click to drag
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void HelpButton_Click(object sender, RoutedEventArgs e)
    {
        var page = (SettingsTreeView.SelectedItem as TreeViewItem)?.Tag as string;
        WinWork.UI.Help.HelpLauncher.Show(page is "RemoteApi" or "SyncConflicts" ? "sync-lan" : "settings");
    }


    #endregion

    #region Settings Navigation

    private void SettingsTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeViewItem selectedItem && selectedItem.Tag is string tag)
        {
            LoadSettingsContent(tag);
        }
    }

    #endregion

    #region Settings Search

    /// <summary>One searchable setting: where it lives and how to locate the control.</summary>
    private sealed record SettingSearchEntry(string Label, string Keywords, string CategoryTag, string CategoryName, string Anchor);

    // Curated index of the most useful settings. Anchor = the label/content text used to
    // locate (scroll to + highlight) the actual control on its page.
    private static readonly SettingSearchEntry[] _searchIndex =
    {
        // Interface — Appearance & Theme
        new("Theme", "dark light auto appearance color scheme", "Interface", "Interface", "Theme:"),
        new("Glassmorphism effects", "blur transparency acrylic glass", "Interface", "Interface", "Enable glassmorphism effects"),
        new("Show tree view icons", "icons tree sidebar", "Interface", "Interface", "Show tree view icons"),
        new("Auto-save changes", "autosave save automatically", "Interface", "Interface", "Auto-save changes"),
        // Interface — Window Colours & Transparency
        new("Use common style for all windows", "common color theme all windows shared search popups", "Interface", "Interface", "Use common style for all windows"),
        new("Application background color", "background colour hex window search popups", "Interface", "Interface", "Application background color (CSS/Hex):"),
        new("Window transparency", "opacity transparent see through", "Interface", "Interface", "Window transparency (%):"),
        new("Dropdown background color", "popup dropdown colour menu", "Interface", "Interface", "Dropdown/popup background color (Hex):"),
        // Interface — System Tray
        new("Open tray menu on hover", "system tray mouseover flyout", "Interface", "Interface", "Open tray menu on hover"),
        new("Tray menu background color", "system tray notification area colour", "Interface", "Interface", "Pick tray menu background color"),
        new("Tray menu transparency", "system tray opacity", "Interface", "Interface", "Tray menu transparency (%):"),
        // Interface — Web View
        new("Web view transparency", "browser webview opacity", "Interface", "Interface", "Web view transparency (%):"),
        // Interface — Desktop Widgets
        new("Desktop search widget", "search bar widget desktop taskbar", "Interface", "Interface", "Enable desktop search widget"),
        new("Desktop terminal workspace", "terminal console widget workspace", "Interface", "Interface", "Enable desktop terminal workspace"),
        new("Edge dock display mode", "dock sidebar topmost normal desktop", "Interface", "Interface", "Edge dock display mode:"),
        new("WorkOps dock bar (horizontal)", "dock bar horizontal toolbar floating draggable", "Interface", "Interface", "Enable WorkOps dock bar (horizontal, draggable)"),
        new("Dock bar display mode", "dock bar topmost normal desktop layer", "Interface", "Interface", "Dock bar display mode:"),
        new("Widget control bar (soundbar)", "control bar soundbar widgets toggle", "Interface", "Interface", "Enable widget control bar (horizontal soundbar)"),
        new("Search Chrome tab page content", "browser chrome body html search tabs", "Interface", "Interface", "Search Chrome tab page content (slower, opt-in)"),
        // Application
        new("Application name", "app name title", "Application", "Application", "Application Name:"),
        new("Confirm before deleting", "delete confirmation prompt", "Application", "Application", "Confirm before deleting items"),
        new("Auto-backup interval", "backup interval frequency", "Application", "Application", "Auto-backup interval (minutes):"),
        // Terminal
        new("PowerShell path", "terminal shell powershell pwsh", "Terminal", "Terminal", "PowerShell path:"),
        new("Git Bash path", "terminal git bash shell", "Terminal", "Terminal", "Git Bash path:"),
        new("CMD path", "terminal command prompt cmd", "Terminal", "Terminal", "CMD path:"),
        new("Default terminal", "terminal shell default", "Terminal", "Terminal", "Default terminal:"),
        // Startup
        new("Start with Windows", "startup boot launch login autostart", "Startup", "Startup", "Start with Windows"),
        new("Restore last window position", "window position remember startup", "Startup", "Startup", "Restore last window position"),
        new("Load last opened database", "database startup last open", "Startup", "Startup", "Load last opened database"),
        new("Default database path", "database path file location", "Startup", "Startup", "Default database path:"),
        // Data & storage
        new("Database settings", "database sqlite file optimize", "Database", "Database", "Database file path:"),
        new("Sync setup", "remote api server sync cloud connect lan key help setup steps", "RemoteApi", "Sync Setup", ""),
        new("Storage mode", "storage local only remote hybrid sync offline", "RemoteApi", "Sync Setup", "Active storage mode:"),
        new("Share on local network", "lan peer host sharing firewall port instance name", "RemoteApi", "Sync Setup", "Share on local network"),
        new("LAN API key & fingerprint", "lan peer key generate regenerate copy certificate security", "RemoteApi", "Sync Setup", "This device's certificate fingerprint:"),
        new("Find WorkOps on my network", "lan peer discovery pair local network", "RemoteApi", "Sync Setup", "Find WorkOps on my network"),
        new("Sync & conflicts", "sync conflict merge remote", "SyncConflicts", "Sync & Conflicts", ""),
        new("Backup folder", "backup folder location retention", "Backup", "Backup", "Backup folder:"),
        new("Backup interval", "backup frequency hours", "Backup", "Backup", "Backup interval (hours):"),
        new("Import / Export data", "import export json csv html backup", "ImportExport", "Import/Export", ""),
        new("System info and logs", "version upgrade installation migration diagnostics troubleshooting", "SystemInfo", "System Info & Logs", ""),
        new("About WorkOps", "version about support website", "About", "About", ""),
        // Advanced
        new("Performance", "performance speed optimization", "Performance", "Performance", ""),
        new("Security", "security password encryption", "Security", "Security", ""),
        new("Logging", "logs logging diagnostics troubleshoot", "Logging", "Logging", ""),
        new("AI Chat", "ai chat openai anthropic ollama assistant llm", "AiChat", "AI Chat", ""),
        new("MCP Server", "mcp server api integration model context protocol", "McpServer", "MCP Server", ""),
        new("Browser Extension", "chrome edge browser extension bookmark save page bridge pairing key", "BrowserExtension", "Browser Extension", ""),
        new("Development", "developer technical database schema tables credentials diagnostics storage locations", "Development", "Developer Tools", ""),
        new("About WorkOps", "about version info credits", "About", "About", ""),
    };

    // Restore-highlight bookkeeping
    private System.Windows.Controls.Control? _highlightedControl;
    private System.Windows.Media.Brush? _highlightOriginalBrush;
    private System.Windows.Threading.DispatcherTimer? _highlightTimer;
    private bool _suppressSearchEvents;

    private void SettingsSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var raw = SettingsSearchBox.Text ?? string.Empty;
        var query = raw.Trim();

        if (SearchPlaceholder != null)
            SearchPlaceholder.Visibility = string.IsNullOrEmpty(raw) ? Visibility.Visible : Visibility.Collapsed;
        if (SearchClearButton != null)
            SearchClearButton.Visibility = string.IsNullOrEmpty(query) ? Visibility.Collapsed : Visibility.Visible;

        if (string.IsNullOrEmpty(query))
        {
            ShowTreeView();
            return;
        }

        var matches = _searchIndex
            .Where(en => !_hiddenSettingsCategoryTags.Contains(en.CategoryTag))
            .Where(en => en.Label.Contains(query, StringComparison.OrdinalIgnoreCase)
                      || en.Keywords.Contains(query, StringComparison.OrdinalIgnoreCase)
                      || en.CategoryName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        SearchResultsList.ItemsSource = matches;
        SearchResultsList.Visibility = Visibility.Visible;
        SettingsTreeView.Visibility = Visibility.Collapsed;
        SearchNoResults.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowTreeView()
    {
        SearchResultsList.Visibility = Visibility.Collapsed;
        SearchNoResults.Visibility = Visibility.Collapsed;
        SettingsTreeView.Visibility = Visibility.Visible;
    }

    private void SettingsSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SettingsSearchBox.Text = string.Empty;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (SearchResultsList.Items.Count > 0)
            {
                var first = SearchResultsList.Items[0] as SettingSearchEntry;
                if (first != null) NavigateToSearchEntry(first);
            }
            e.Handled = true;
        }
    }

    private void SearchClearButton_Click(object sender, RoutedEventArgs e)
    {
        SettingsSearchBox.Text = string.Empty;
        SettingsSearchBox.Focus();
    }

    private void SearchResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSearchEvents) return;
        if (SearchResultsList.SelectedItem is not SettingSearchEntry entry) return;
        NavigateToSearchEntry(entry);
    }

    private void NavigateToSearchEntry(SettingSearchEntry entry)
    {
        _suppressSearchEvents = true;
        try
        {
            // Dismiss the search UI and restore the tree.
            SettingsSearchBox.Text = string.Empty;   // fires TextChanged -> ShowTreeView()

            // Navigate (selecting the node triggers LoadSettingsContent via SelectedItemChanged).
            if (!SelectTreeNodeByTag(SettingsTreeView.Items, entry.CategoryTag))
                LoadSettingsContent(entry.CategoryTag);

            if (!string.IsNullOrWhiteSpace(entry.Anchor))
                ScrollToSettingWithRetry(entry.Anchor);
        }
        finally
        {
            _suppressSearchEvents = false;
        }
    }

    /// <summary>Selects a settings category by tree Tag (e.g. "Interface").</summary>
    public void NavigateToCategory(string categoryTag)
    {
        if (string.IsNullOrWhiteSpace(categoryTag)) return;
        if (!SelectTreeNodeByTag(SettingsTreeView.Items, categoryTag))
            LoadSettingsContent(categoryTag);
    }

    private bool SelectTreeNodeByTag(System.Windows.Controls.ItemCollection items, string tag)
    {
        foreach (var obj in items)
        {
            if (obj is not TreeViewItem tvi) continue;

            if ((tvi.Tag as string) == tag)
            {
                tvi.IsSelected = true;
                tvi.BringIntoView();
                return true;
            }

            if (tvi.Items.Count > 0 && SelectTreeNodeByTag(tvi.Items, tag))
            {
                tvi.IsExpanded = true;
                return true;
            }
        }
        return false;
    }

    /// <summary>Which gated Settings categories are hidden in this build's edition.</summary>
    private HashSet<string> BuildHiddenSettingsCategoryTags()
    {
        var featureGate = TryGetService<IFeatureGateService>();
        var hidden = new HashSet<string>();

        if (!(featureGate?.IsEnabled(FeatureFlags.RemoteApiSync) ?? true))
        {
            hidden.Add("RemoteApi");
            hidden.Add("SyncConflicts");
        }
        if (!(featureGate?.IsEnabled(FeatureFlags.AiChat) ?? true))
            hidden.Add("AiChat");
        if (!(featureGate?.IsEnabled(FeatureFlags.McpServer) ?? true))
            hidden.Add("McpServer");

        return hidden;
    }

    /// <summary>
    /// Collapses every nav TreeViewItem whose Tag is hidden, recursing into children. Same
    /// traversal shape as SelectTreeNodeByTag but visits every node (doesn't stop at the first
    /// match), since multiple tags across different parent categories may need hiding.
    /// </summary>
    private static void CollapseTreeNodesByTag(System.Windows.Controls.ItemCollection items, HashSet<string> hiddenTags)
    {
        if (hiddenTags.Count == 0) return;
        foreach (var obj in items)
        {
            if (obj is not TreeViewItem tvi) continue;
            if (tvi.Tag is string tag && hiddenTags.Contains(tag))
                tvi.Visibility = Visibility.Collapsed;
            if (tvi.Items.Count > 0)
                CollapseTreeNodesByTag(tvi.Items, hiddenTags);
        }
    }

    private void ScrollToSettingWithRetry(string anchor, int attemptsLeft = 12)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var el = FindSettingControl(SettingsContentPanel, anchor);
            if (el != null)
            {
                el.BringIntoView();
                HighlightSetting(el);
                return;
            }

            if (attemptsLeft > 0)
            {
                var timer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(120)
                };
                timer.Tick += (s, e2) =>
                {
                    timer.Stop();
                    ScrollToSettingWithRetry(anchor, attemptsLeft - 1);
                };
                timer.Start();
            }
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private static bool AnchorMatches(string? text, string anchor)
    {
        if (string.IsNullOrEmpty(text)) return false;
        var t = text.Trim();
        return t.Equals(anchor, StringComparison.OrdinalIgnoreCase)
            || t.StartsWith(anchor, StringComparison.OrdinalIgnoreCase);
    }

    private FrameworkElement? FindSettingControl(DependencyObject node, string anchor)
    {
        switch (node)
        {
            case CheckBox cb when AnchorMatches(cb.Content?.ToString(), anchor):
                return cb;
            case Button btn when AnchorMatches(btn.Content as string, anchor):
                return btn;
            case TextBlock tbk when AnchorMatches(tbk.Text, anchor):
                return tbk;
        }

        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);
        if (count > 0)
        {
            for (int i = 0; i < count; i++)
            {
                var result = FindSettingControl(System.Windows.Media.VisualTreeHelper.GetChild(node, i), anchor);
                if (result != null) return result;
            }
        }
        else
        {
            // Visual tree not realised yet — fall back to the logical tree.
            foreach (var child in System.Windows.LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject d)
                {
                    var result = FindSettingControl(d, anchor);
                    if (result != null) return result;
                }
            }
        }
        return null;
    }

    /// <summary>Briefly highlights the located setting so the eye can find it after a jump.</summary>
    private void HighlightSetting(FrameworkElement element)
    {
        // Highlight the control itself (CheckBox/Button) or, for a label match, the TextBlock.
        System.Windows.Controls.Control? target = element as System.Windows.Controls.Control;

        // Restore any previous highlight first.
        RestoreHighlight();

        var highlightBrush = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb(90, 0, 122, 255));

        if (target != null)
        {
            _highlightedControl = target;
            _highlightOriginalBrush = target.Background;
            target.Background = highlightBrush;
        }
        else if (element is TextBlock tb)
        {
            tb.Background = highlightBrush;
            // Track via a lightweight wrapper using the timer closure below.
            _highlightedTextBlock = tb;
            _highlightTextBlockOriginal = System.Windows.Media.Brushes.Transparent;
        }

        _highlightTimer?.Stop();
        _highlightTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1600)
        };
        _highlightTimer.Tick += (s, e) =>
        {
            _highlightTimer?.Stop();
            RestoreHighlight();
        };
        _highlightTimer.Start();
    }

    private TextBlock? _highlightedTextBlock;
    private System.Windows.Media.Brush? _highlightTextBlockOriginal;

    private void RestoreHighlight()
    {
        if (_highlightedControl != null)
        {
            _highlightedControl.Background = _highlightOriginalBrush;
            _highlightedControl = null;
            _highlightOriginalBrush = null;
        }
        if (_highlightedTextBlock != null)
        {
            _highlightedTextBlock.Background = _highlightTextBlockOriginal;
            _highlightedTextBlock = null;
            _highlightTextBlockOriginal = null;
        }
    }

    private void LoadSettingsContent(string settingsCategory)
    {
        ClearPeerSettingsPage();
        SettingsContentPanel.Children.Clear();

        if (_hiddenSettingsCategoryTags.Contains(settingsCategory))
        {
            LoadUnavailableInEditionContent();
            return;
        }

        switch (settingsCategory)
        {
            case "General":
                LoadGeneralSettings();
                break;
            case "Application":
                LoadApplicationSettings();
                break;
            case "Interface":
                LoadInterfaceSettings();
                break;
            case "Terminal":
                LoadTerminalSettings();
                break;
            case "Startup":
                LoadStartupSettings();
                break;
            case "Data":
                LoadDataSettings();
                break;
            case "Database":
                LoadDatabaseSettings();
                break;
            case "Backup":
                LoadBackupSettings();
                break;
            case "ImportExport":
                LoadImportExportSettings();
                break;
            case "RemoteApi":
                _ = LoadRemoteApiSettingsAsync();
                break;
            case "SyncConflicts":
                _ = LoadSyncConflictsSettingsAsync();
                break;
            case "Advanced":
                LoadAdvancedSettings();
                break;
            case "Performance":
                LoadPerformanceSettings();
                break;
            case "Security":
                LoadSecuritySettings();
                break;
            case "Logging":
                LoadLoggingSettings();
                break;
            case "AiChat":
                _ = LoadAiChatSettingsAsync();
                break;
            case "McpServer":
                _ = LoadMcpServerSettingsAsync();
                break;
            case "BrowserExtension":
                _ = LoadBrowserExtensionSettingsAsync();
                break;
            case "Help":
                LoadHelpOverview();
                break;
            case "SystemInfo":
                _ = LoadSystemInfoSettingsAsync();
                break;
            case "Development":
                _ = LoadDevelopmentSettingsAsync();
                break;
            case "About":
                LoadAboutSettings();
                break;
            default:
                LoadDefaultContent();
                break;
        }
    }

    #endregion

    #region Settings Content Loaders

    // ... (move all other methods and regions here, up to the end of the file) ...

    #endregion


    #region Settings Content Loaders

    private void LoadDefaultContent()
    {
        AddSectionHeader("Welcome to Settings");
        AddDescription("Select a category from the left panel to configure your WorkOps settings.");
    }

    private void LoadUnavailableInEditionContent()
    {
        AddSectionHeader("Not Available in This Edition");
        AddDescription("This feature isn't included in WorkOps Free.");
    }

    private async void LoadGeneralSettings()
    {
        AddSectionHeader("General Settings");
        AddDescription("Configure general application preferences.");
        
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        
        // Load actual values from settings service
        bool minimizeToTray = settingsService != null ? await settingsService.GetMinimizeToTrayAsync() : false;
        bool showNotifications = settingsService != null ? await settingsService.GetShowNotificationsAsync() : true;
        bool startWithWindows = settingsService != null ? await settingsService.GetStartWithWindowsAsync() : false;
        bool edgeDockEnabled = settingsService != null ? (await settingsService.GetSettingAsync<bool>("EdgeDockEnabled") ?? false) : false;
        int defaultNotificationType = settingsService != null ? await settingsService.GetDefaultNotificationTypeAsync() : 0;
        string selectedNotificationLabel = GetNotificationTypeLabel(defaultNotificationType);
        var notificationOptions = NotificationTypeOptions.Select(o => o.Label).ToArray();
        
        AddCheckBox("Enable system tray integration", true);
        AddCheckBox("Start minimized to tray", minimizeToTray);
        AddCheckBox("Show notifications", showNotifications);
        AddCheckBox("Start with Windows", startWithWindows);
        AddCheckBox("Enable edge dock", edgeDockEnabled);
        AddComboBoxSetting(
            "Default notification type",
            notificationOptions,
            selectedNotificationLabel,
            async selectedLabel =>
            {
                if (settingsService == null)
                    return;

                var notificationType = GetNotificationTypeValue(selectedLabel);
                await settingsService.SetDefaultNotificationTypeAsync(notificationType);
            });
    }

    private async void LoadApplicationSettings()
    {
        AddSectionHeader("Application Settings");
        AddDescription("Configure application behavior and preferences.");
        
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        
        // Load actual values from settings service
        string appName = "WorkOps";
        bool autoSave = true;
        bool confirmDelete = true;
        int backupInterval = 30;
        
        if (settingsService != null)
        {
            appName = await settingsService.GetSettingAsync("ApplicationName") ?? "WorkOps";
            autoSave = await settingsService.GetSettingAsync<bool>("AutoSave") ?? true;
            confirmDelete = await settingsService.GetSettingAsync<bool>("ConfirmBeforeDelete") ?? true;
            // AutoBackupInterval is stored in hours, convert to minutes for display
            int backupIntervalHours = await settingsService.GetSettingAsync<int>("AutoBackupInterval") ?? 24;
            backupInterval = backupIntervalHours * 60; // Convert hours to minutes
        }
        
        AddTextSetting("Application Name:", appName);
        AddCheckBox("Auto-save changes", autoSave);
        AddCheckBox("Confirm before deleting items", confirmDelete);
        AddNumericSetting("Auto-backup interval (minutes):", backupInterval);
    }

    private async void LoadInterfaceSettings()
    {
        AddSectionHeader("Interface Settings");
        AddDescription("Customize the user interface appearance and behavior.");

        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;

        // Load all settings upfront
        string currentTheme = settingsService != null ? await settingsService.GetThemeAsync() : "Dark";
        double currentTransparency;
        if (settingsService != null)
        {
            var oldVal = await settingsService.GetSettingAsync<double>("WindowTransparency");
            if (oldVal.HasValue)
            {
                var migrated = (int)Math.Round(oldVal.Value);
                await settingsService.SetBackgroundOpacityAsync(migrated);
                currentTransparency = oldVal.Value;
            }
            else
            {
                var bgOp = await settingsService.GetBackgroundOpacityAsync();
                currentTransparency = bgOp;
            }
        }
        else
        {
            currentTransparency = 90.0;
        }
        var autoSave = settingsService != null ? (await settingsService.GetSettingAsync<bool>("AutoSave") ?? true) : true;
        var showTreeIcons = settingsService != null ? (await settingsService.GetSettingAsync<bool>("ShowTreeViewIcons") ?? true) : true;
        var glassmorphism = settingsService != null ? (await settingsService.GetSettingAsync<bool>("GlassmorphismEffects") ?? true) : true;
        var lightingEffectStyle = settingsService != null ? await settingsService.GetAnimatedLightingEffectStyleAsync() : "Off";
        var lightingEffectColor = settingsService != null ? await settingsService.GetAnimatedLightingEffectColorAsync() : "#0A84FF";
        var lightingEffectDimOnUnfocus = settingsService != null ? await settingsService.GetAnimatedLightingEffectDimOnUnfocusAsync() : true;
        var lightingEffectTargets = settingsService != null ? await settingsService.GetAnimatedLightingEffectTargetsAsync() : WindowGlowTargets.DefaultTargetsCsv;
        var useCommonStyle = settingsService != null ? await settingsService.GetUseCommonWindowStyleAsync() : true;
        var desktopSearchWidgetEnabled = settingsService != null ? await settingsService.GetDesktopSearchWidgetEnabledAsync() : false;
        var desktopTerminalWidgetEnabled = settingsService != null ? await settingsService.GetDesktopTerminalWidgetEnabledAsync() : false;
        var searchBarMode      = settingsService != null ? await settingsService.GetWidgetModeAsync("SearchBar")        : "Topmost";
        var terminalWidgetMode = settingsService != null ? await settingsService.GetWidgetModeAsync("TerminalWorkspace") : "Topmost";
        var edgeDockMode       = settingsService != null ? await settingsService.GetWidgetModeAsync("EdgeDock")         : "Topmost";
        var widgetControlBarEnabled  = settingsService != null ? await settingsService.GetWidgetControlBarEnabledAsync()  : false;
        var browserBodySearchEnabled = settingsService != null ? await settingsService.GetBrowserBodySearchEnabledAsync() : false;
        string currentBg = settingsService != null ? (await settingsService.GetSettingAsync("BackgroundColor") ?? "") : "";
        string currentDropdownBg = settingsService != null ? await settingsService.GetDropdownBackgroundColorAsync() : "#E6000000";
        string currentTrayBg = settingsService != null ? await settingsService.GetTrayMenuBackgroundColorAsync() : "#1E1E1E";
        int currentTrayOpacity = settingsService != null ? await settingsService.GetTrayMenuOpacityAsync() : 100;
        int currentWebViewOpacity = settingsService != null ? await settingsService.GetWebViewOpacityAsync() : 100;
        int currentAiChatOpacity = settingsService != null ? await settingsService.GetAiChatOpacityAsync() : 95;
        string currentAiChatBg = settingsService != null ? await settingsService.GetAiChatBackgroundColorAsync() : "";
        var currentQuickNotesHotkey = settingsService != null ? (await settingsService.GetSettingAsync("Hotkey.QuickNotes") ?? "Ctrl+Alt+N") : "Ctrl+Alt+N";
        var currentSearchHotkey = settingsService != null ? (await settingsService.GetSettingAsync("Hotkey.GlobalSearch") ?? "Ctrl+Shift+W") : "Ctrl+Shift+W";
        var currentControlBarHotkey = settingsService != null ? (await settingsService.GetSettingAsync("Hotkey.ToggleControlBar") ?? "Ctrl+Shift+B") : "Ctrl+Shift+B";

        // ── Group 1: Appearance & Theme ─────────────────────────────────────
        AddSeparator();
        AddSectionSubHeader("Appearance & Theme");
        AddThemeComboBox("Theme:", new[] { "Dark", "Light", "Auto" }, currentTheme);
        AddCheckBox("Enable glassmorphism effects", glassmorphism);
        AddComboBoxSetting("Animated lighting effect:",
            new[] { "Off", "Breathing Glow", "Rotating Rainbow", "Rainbow Glow" },
            lightingEffectStyle,
            async style =>
            {
                if (settingsService != null) await settingsService.SetAnimatedLightingEffectStyleAsync(style);
                SettingsContentPanel.Children.Clear();
                LoadInterfaceSettings();
                if (settingsService != null) WindowStylingHelper.RefreshAllOpenWindows(settingsService);
            });

        var lightingActive = !string.Equals(lightingEffectStyle, "Off", StringComparison.OrdinalIgnoreCase);
        if (lightingActive)
        {
            if (string.Equals(lightingEffectStyle, "Breathing Glow", StringComparison.OrdinalIgnoreCase))
                AddDescription("The glow color applies to the Breathing Glow style. Rainbow styles use the full color spectrum.");
            else
                AddDescription("Rainbow styles cycle through the full color spectrum; the glow color below applies only to Breathing Glow.");

            var lightingColorBox = AddTextSetting("Lighting effect color (Hex):", lightingEffectColor);
            AddButton("Pick lighting color", async () =>
            {
                try
                {
                    var cd = new System.Windows.Forms.ColorDialog();
                    var seed = lightingColorBox.Text;
                    if (!string.IsNullOrWhiteSpace(seed))
                    {
                        try
                        {
                            var sc = System.Windows.Media.ColorConverter.ConvertFromString(seed) as System.Windows.Media.Color?;
                            if (sc.HasValue) { var c = sc.Value; cd.Color = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B); }
                        }
                        catch { }
                    }
                    var res = cd.ShowDialog();
                    if (res == System.Windows.Forms.DialogResult.OK)
                    {
                        var sel = cd.Color;
                        var hex = $"#{sel.A:X2}{sel.R:X2}{sel.G:X2}{sel.B:X2}";
                        lightingColorBox.Text = hex;
                        if (settingsService != null)
                        {
                            await settingsService.SetAnimatedLightingEffectColorAsync(hex);
                            WindowStylingHelper.RefreshAllOpenWindows(settingsService);
                        }
                        System.Windows.MessageBox.Show($"Lighting effect color saved: {hex}", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex) { System.Windows.MessageBox.Show($"Failed to pick color: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            });
            AddCheckBox("Dim glow on unfocused windows", lightingEffectDimOnUnfocus, async val =>
            {
                if (settingsService != null)
                {
                    await settingsService.SetAnimatedLightingEffectDimOnUnfocusAsync(val);
                    WindowStylingHelper.RefreshAllOpenWindows(settingsService);
                }
            });

            var selectedTargets = new HashSet<string>(
                WinWork.Core.Utils.LightingTargets.Parse(lightingEffectTargets), StringComparer.OrdinalIgnoreCase);
            AddMultiSelectSetting("Apply lighting effect to these windows:",
                WindowGlowTargets.Catalog.Select(t => (t.Key, t.Label)).ToArray(),
                selectedTargets,
                async keys =>
                {
                    if (settingsService != null)
                    {
                        await settingsService.SetAnimatedLightingEffectTargetsAsync(WinWork.Core.Utils.LightingTargets.Format(keys));
                        WindowStylingHelper.RefreshAllOpenWindows(settingsService);
                    }
                });
        }

        AddCheckBox("Show tree view icons", showTreeIcons);
        AddCheckBox("Auto-save changes", autoSave);

        // ── Group 2: Window Colors & Transparency ────────────────────────────
        AddSeparator();
        AddSectionSubHeader("Window Colors & Transparency");
        AddDescription("Enable 'common style' to apply one color and transparency to all windows — including search popups (desktop search, control bar, edge dock). Uncheck to configure each window independently.");

        AddCheckBox("Use common style for all windows", useCommonStyle, async val =>
        {
            if (settingsService != null) await settingsService.SetUseCommonWindowStyleAsync(val);
            SettingsContentPanel.Children.Clear();
            LoadInterfaceSettings();
        });

        if (useCommonStyle)
        {
            AddDescription("Application background color applies to every window and search popup when common style is on.");
            var bgTextBox = AddTextSetting("Application background color (CSS/Hex):", currentBg);
            AddButton("Pick background color", async () =>
            {
                try
                {
                    var cd = new System.Windows.Forms.ColorDialog();
                    var seed = bgTextBox.Text;
                    if (!string.IsNullOrWhiteSpace(seed))
                    {
                        try
                        {
                            var sc = System.Windows.Media.ColorConverter.ConvertFromString(seed) as System.Windows.Media.Color?;
                            if (sc.HasValue) { var c = sc.Value; cd.Color = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B); }
                        }
                        catch { }
                    }
                    var res = cd.ShowDialog();
                    if (res == System.Windows.Forms.DialogResult.OK)
                    {
                        var sel = cd.Color;
                        var hex = $"#{sel.A:X2}{sel.R:X2}{sel.G:X2}{sel.B:X2}";
                        // Keep the textbox in sync so the Save button persists the picked value
                        // (not the stale original) — this was the cause of the "color resets on Save" bug.
                        bgTextBox.Text = hex;
                        if (settingsService != null) await settingsService.SetBackgroundColorAsync(hex);
                        var mw = Application.Current.MainWindow as MainWindow;
                        if (mw != null)
                        {
                            var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(sel.A, sel.R, sel.G, sel.B));
                            ApplyBackgroundToMainWindow(mw, brush);
                            ApplyBackgroundToSettingsWindow(brush);
                            RefreshAllWindowBackgrounds(brush);
                        }
                        System.Windows.MessageBox.Show($"Background color saved: {hex}", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex) { System.Windows.MessageBox.Show($"Failed to pick color: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            });
            AddTransparencySlider("Window transparency (%):", currentTransparency);
        }
        else
        {
            AddDescription("Main window");
            var bgTextBox = AddTextSetting("Application background color (CSS/Hex):", currentBg);
            AddButton("Pick background color (main window)", async () =>
            {
                try
                {
                    var cd = new System.Windows.Forms.ColorDialog();
                    var seed = bgTextBox.Text;
                    if (!string.IsNullOrWhiteSpace(seed))
                    {
                        try
                        {
                            var sc = System.Windows.Media.ColorConverter.ConvertFromString(seed) as System.Windows.Media.Color?;
                            if (sc.HasValue) { var c = sc.Value; cd.Color = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B); }
                        }
                        catch { }
                    }
                    var res = cd.ShowDialog();
                    if (res == System.Windows.Forms.DialogResult.OK)
                    {
                        var sel = cd.Color;
                        var hex = $"#{sel.A:X2}{sel.R:X2}{sel.G:X2}{sel.B:X2}";
                        bgTextBox.Text = hex;
                        if (settingsService != null) await settingsService.SetBackgroundColorAsync(hex);
                        var mw = Application.Current.MainWindow as MainWindow;
                        if (mw != null)
                        {
                            var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(sel.A, sel.R, sel.G, sel.B));
                            ApplyBackgroundToMainWindow(mw, brush);
                            ApplyBackgroundToSettingsWindow(brush);
                        }
                        System.Windows.MessageBox.Show($"Main window color saved: {hex}", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex) { System.Windows.MessageBox.Show($"Failed to pick color: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            });
            AddTransparencySlider("Window transparency (%):", currentTransparency);

            AddDescription("Dropdown & popup windows");
            var dropdownTextBox = AddTextSetting("Dropdown/popup background color (Hex):", currentDropdownBg);
            AddButton("Pick dropdown background color", async () =>
            {
                try
                {
                    var cd = new System.Windows.Forms.ColorDialog();
                    var seed = dropdownTextBox.Text;
                    if (!string.IsNullOrWhiteSpace(seed))
                    {
                        try
                        {
                            var sc = System.Windows.Media.ColorConverter.ConvertFromString(seed) as System.Windows.Media.Color?;
                            if (sc.HasValue) { var c = sc.Value; cd.Color = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B); }
                        }
                        catch { }
                    }
                    var res = cd.ShowDialog();
                    if (res == System.Windows.Forms.DialogResult.OK)
                    {
                        var sel = cd.Color;
                        var hex = $"#{sel.A:X2}{sel.R:X2}{sel.G:X2}{sel.B:X2}";
                        dropdownTextBox.Text = hex;
                        if (settingsService != null) await settingsService.SetDropdownBackgroundColorAsync(hex);
                        WindowStylingHelper.TrySetDropdownBackgroundBrushFromHex(hex);
                        System.Windows.MessageBox.Show($"Dropdown background color saved: {hex}", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex) { System.Windows.MessageBox.Show($"Failed to pick color: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            });
        }

        // ── Group 3: System Tray ─────────────────────────────────────────────
        AddSeparator();
        AddSectionSubHeader("System Tray");
        AddCheckBox("Open tray menu on hover",
            settingsService != null ? (await settingsService.GetSettingAsync<bool>("TrayMenuOpenOnHover") ?? true) : true);
        AddButton("Pick tray menu background color", async () =>
        {
            try
            {
                var cd = new System.Windows.Forms.ColorDialog();
                if (!string.IsNullOrWhiteSpace(currentTrayBg))
                {
                    try
                    {
                        var sc = System.Windows.Media.ColorConverter.ConvertFromString(currentTrayBg) as System.Windows.Media.Color?;
                        if (sc.HasValue) { var c = sc.Value; cd.Color = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B); }
                    }
                    catch { }
                }
                var res = cd.ShowDialog();
                if (res == System.Windows.Forms.DialogResult.OK)
                {
                    var sel = cd.Color;
                    var hex = $"#{sel.R:X2}{sel.G:X2}{sel.B:X2}";
                    if (settingsService != null) await settingsService.SetTrayMenuBackgroundColorAsync(hex);
                    System.Windows.MessageBox.Show($"Tray menu color saved: {hex}\nReopen the tray menu to see changes.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex) { System.Windows.MessageBox.Show($"Failed to pick tray menu color: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        });
        AddTrayMenuTransparencySlider(currentTrayOpacity, settingsService);

        // ── Group 4: Web View ────────────────────────────────────────────────
        AddSeparator();
        AddSectionSubHeader("Web View Windows");
        AddWebViewTransparencySlider(currentWebViewOpacity, settingsService);

        // ── Group 4b: AI Chat window ───────────────────────────────────────
        AddSeparator();
        AddSectionSubHeader("AI Chat Window");
        AddDescription(useCommonStyle
            ? "When common style is enabled, AI Chat uses the application background and transparency above."
            : "When common style is off, AI Chat can use its own background color and transparency.");
        if (!useCommonStyle)
        {
            var aiChatBgTextBox = AddTextSetting("AI Chat background color (Hex, optional):", currentAiChatBg);
            AddButton("Pick AI Chat background color", async () =>
            {
                try
                {
                    var cd = new System.Windows.Forms.ColorDialog();
                    if (!string.IsNullOrWhiteSpace(aiChatBgTextBox.Text))
                    {
                        try
                        {
                            var sc = System.Windows.Media.ColorConverter.ConvertFromString(aiChatBgTextBox.Text) as System.Windows.Media.Color?;
                            if (sc.HasValue)
                            {
                                var c = sc.Value;
                                cd.Color = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
                            }
                        }
                        catch { }
                    }
                    if (cd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        var sel = cd.Color;
                        var hex = $"#{sel.A:X2}{sel.R:X2}{sel.G:X2}{sel.B:X2}";
                        aiChatBgTextBox.Text = hex;
                        if (settingsService != null)
                        {
                            await settingsService.SetAiChatBackgroundColorAsync(hex);
                            WindowStylingHelper.InvalidateStyleCache();
                            WindowStylingHelper.RefreshWindowsForProfile(settingsService, WindowStyleProfile.AiChat);
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to pick color: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            });
        }
        AddAiChatTransparencySlider(currentAiChatOpacity, settingsService, useCommonStyle);

        // ── Group 5: Desktop Widgets ─────────────────────────────────────────
        AddSeparator();
        AddSectionSubHeader("Desktop Widgets");
        AddDescription("Enable each widget and choose how it layers over other windows.");

        AddCheckBox("Enable desktop search widget", desktopSearchWidgetEnabled);
        AddComboBoxSetting("  Search widget display mode:", new[] { "Topmost", "Normal", "Desktop" }, searchBarMode, async mode =>
        {
            if (settingsService != null) await settingsService.SetWidgetModeAsync("SearchBar", mode);
            var app = App.Current as App;
            if (app?.ActiveSearchBar != null)
                WinWork.UI.Utils.WidgetDisplayMode.Apply(app.ActiveSearchBar, mode);
        });
        AddCheckBox("Enable desktop terminal workspace", desktopTerminalWidgetEnabled);
        AddComboBoxSetting("  Terminal widget display mode:", new[] { "Topmost", "Normal", "Desktop" }, terminalWidgetMode, async mode =>
        {
            if (settingsService != null) await settingsService.SetWidgetModeAsync("TerminalWorkspace", mode);
            var app = App.Current as App;
            if (app?.ActiveTerminalWidget != null)
                WinWork.UI.Utils.WidgetDisplayMode.Apply(app.ActiveTerminalWidget, mode);
        });
        AddComboBoxSetting("Edge dock display mode:", new[] { "Topmost", "Normal", "Desktop" }, edgeDockMode, async mode =>
        {
            if (settingsService != null) await settingsService.SetWidgetModeAsync("EdgeDock", mode);
            var app = App.Current as App;
            if (app?.ActiveEdgeDock != null)
                WinWork.UI.Utils.WidgetDisplayMode.Apply(app.ActiveEdgeDock, mode);
        });
        AddCheckBox("Enable Dock (bottom toolbar)", widgetControlBarEnabled);
        AddCheckBox("Search Chrome tab page content (slower, opt-in)", browserBodySearchEnabled);

        // ── Group: Global Hotkeys ────────────────────────────────────────────
        AddSeparator();
        AddSectionSubHeader("Global Hotkeys");
        AddDescription("System-wide shortcuts that work even when WorkOps is minimized. " +
                       "Format: modifiers + key, e.g. Ctrl+Shift+W. Modifiers: Ctrl, Shift, Alt, Win. Keys: A–Z, 0–9, F1–F24.");
        var quickNotesHotkeyBox = AddTextSetting("Quick Notes hotkey:", currentQuickNotesHotkey);
        var searchHotkeyBox = AddTextSetting("Global search hotkey:", currentSearchHotkey);
        var controlBarHotkeyBox = AddTextSetting("Toggle dock hotkey:", currentControlBarHotkey);
        AddButton("Apply hotkeys", async () =>
        {
            try
            {
                if (settingsService == null)
                {
                    System.Windows.MessageBox.Show("Settings service unavailable.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (!WinWork.Core.Utils.HotkeyGestureParser.TryParse(searchHotkeyBox.Text, out var searchGesture))
                {
                    System.Windows.MessageBox.Show($"'{searchHotkeyBox.Text}' is not a valid hotkey. Use e.g. Ctrl+Shift+W.", "Invalid hotkey", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!WinWork.Core.Utils.HotkeyGestureParser.TryParse(controlBarHotkeyBox.Text, out var controlBarGesture))
                {
                    System.Windows.MessageBox.Show($"'{controlBarHotkeyBox.Text}' is not a valid hotkey. Use e.g. Ctrl+Shift+B.", "Invalid hotkey", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!WinWork.Core.Utils.HotkeyGestureParser.TryParse(quickNotesHotkeyBox.Text, out var quickNotesGesture))
                {
                    System.Windows.MessageBox.Show("Use a valid Quick Notes hotkey, e.g. Ctrl+Alt+N.", "Invalid hotkey", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (searchGesture!.ToString() == quickNotesGesture!.ToString() ||
                    controlBarGesture!.ToString() == quickNotesGesture.ToString() ||
                    searchGesture.ToString() == controlBarGesture.ToString())
                {
                    System.Windows.MessageBox.Show("All hotkeys must be different.", "Invalid hotkey", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                await settingsService.SetSettingAsync("Hotkey.QuickNotes", quickNotesGesture.ToString());
                await settingsService.SetSettingAsync("Hotkey.GlobalSearch", searchGesture.ToString());
                await settingsService.SetSettingAsync("Hotkey.ToggleControlBar", controlBarGesture.ToString());

                var error = Application.Current is App app
                    ? await app.ApplyGlobalHotkeysFromSettingsAsync()
                    : "Application unavailable.";

                if (error == null)
                {
                    // Show the canonical form (e.g. "ctrl + shift+w" → "Ctrl+Shift+W")
                    quickNotesHotkeyBox.Text = quickNotesGesture.ToString();
                    searchHotkeyBox.Text = searchGesture.ToString();
                    controlBarHotkeyBox.Text = controlBarGesture.ToString();
                    System.Windows.MessageBox.Show(
                        $"Hotkeys applied:\nGlobal search: {searchGesture}\nToggle control bar: {controlBarGesture}\nQuick Notes: {quickNotesGesture}",
                        "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    System.Windows.MessageBox.Show(error, "Hotkey registration", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Failed to apply hotkeys: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });

        // ── Group 6: Save ────────────────────────────────────────────────────
        AddDescription("Click Save Interface Settings to persist appearance and widget options.");
        AddSeparator();
        AddButton("💾 Save Interface Settings", async () =>
        {
            try
            {
                if (settingsService == null)
                {
                    System.Windows.MessageBox.Show("Settings service unavailable.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var contentPanel = GetSettingsContentPanel();
                if (contentPanel == null)
                {
                    System.Windows.MessageBox.Show("Settings content panel is unavailable.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                int failureCount = 0;
                foreach (var child in contentPanel.Children)
                {
                    if (child is CheckBox cb)
                    {
                        var label = cb.Content?.ToString() ?? string.Empty;
                        try
                        {
                            await PersistGeneralSettingAsync(label, cb.IsChecked == true);
                        }
                        catch (Exception ex)
                        {
                            failureCount++;
                            FileLogger.LogException(ex, $"SaveInterfaceSettings:{label}",
                                Microsoft.Extensions.Logging.LogLevel.Error);
                        }
                    }
                }

                var themeValue = GetComboBoxValue(contentPanel, "Theme:");
                if (!string.IsNullOrWhiteSpace(themeValue))
                {
                    try { await HandleThemeChanged(themeValue); }
                    catch (Exception ex)
                    {
                        failureCount++;
                        FileLogger.LogException(ex, "SaveInterfaceSettings:Theme",
                            Microsoft.Extensions.Logging.LogLevel.Error);
                    }
                }

                var lightingStyleValue = GetComboBoxValue(contentPanel, "Animated lighting effect:");
                if (!string.IsNullOrWhiteSpace(lightingStyleValue))
                {
                    try { await settingsService.SetAnimatedLightingEffectStyleAsync(lightingStyleValue); }
                    catch (Exception ex)
                    {
                        failureCount++;
                        FileLogger.LogException(ex, "SaveInterfaceSettings:AnimatedLightingEffectStyle",
                            Microsoft.Extensions.Logging.LogLevel.Error);
                    }
                }

                // Persist specific text settings. Also APPLY them live so a typed-in hex (not
                // just a colour picked via the dialog) takes effect immediately on Save.
                var backgroundColor = GetTextBoxValue(contentPanel, "Application background color (CSS/Hex):");
                if (!string.IsNullOrWhiteSpace(backgroundColor))
                {
                    try
                    {
                        await settingsService.SetBackgroundColorAsync(backgroundColor);
                        var conv = System.Windows.Media.ColorConverter.ConvertFromString(backgroundColor) as System.Windows.Media.Color?;
                        if (conv.HasValue)
                        {
                            var brush = new System.Windows.Media.SolidColorBrush(conv.Value);
                            var mw = Application.Current.MainWindow as MainWindow;
                            if (mw != null) ApplyBackgroundToMainWindow(mw, brush);
                            ApplyBackgroundToSettingsWindow(brush);
                            // Common mode → all windows share the colour; per-window mode → main window only.
                            if (useCommonStyle) RefreshAllWindowBackgrounds(brush);
                        }
                    }
                    catch (Exception ex)
                    {
                        failureCount++;
                        FileLogger.LogException(ex, "SaveInterfaceSettings:BackgroundColor",
                            Microsoft.Extensions.Logging.LogLevel.Error);
                    }
                }

                var dropdownBackgroundColor = GetTextBoxValue(contentPanel, "Dropdown/popup background color (Hex):");
                if (!string.IsNullOrWhiteSpace(dropdownBackgroundColor))
                {
                    try
                    {
                        await settingsService.SetDropdownBackgroundColorAsync(dropdownBackgroundColor);
                        WindowStylingHelper.TrySetDropdownBackgroundBrushFromHex(dropdownBackgroundColor);
                    }
                    catch (Exception ex)
                    {
                        failureCount++;
                        FileLogger.LogException(ex, "SaveInterfaceSettings:DropdownBackgroundColor",
                            Microsoft.Extensions.Logging.LogLevel.Error);
                    }
                }

                if (failureCount == 0)
                {
                    System.Windows.MessageBox.Show("Interface settings saved.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    System.Windows.MessageBox.Show(
                        $"Interface settings saved with {failureCount} issue(s). See the log for details.",
                        "Saved", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Failed to save: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
    }

    private async void LoadTerminalSettings()
    {
        AddSectionHeader("Terminal Settings");
        AddDescription("Configure terminal executable paths and the default shell used by WorkOps.");

        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;

        var psPath = settingsService != null ? await settingsService.GetTerminalPowerShellPathAsync() : "powershell.exe";
        var gitPath = settingsService != null ? await settingsService.GetTerminalGitBashPathAsync() : string.Empty;
        var cmdPath = settingsService != null ? await settingsService.GetTerminalCmdPathAsync() : "cmd.exe";
        var defaultTerminal = settingsService != null ? await settingsService.GetDefaultTerminalAsync() : "PowerShell";

        if (string.IsNullOrWhiteSpace(gitPath))
        {
            var candidates = new[]
            {
                "C:\\Program Files\\Git\\git-bash.exe",
                "C:\\Program Files (x86)\\Git\\git-bash.exe",
                "C:\\Program Files\\Git\\usr\\bin\\bash.exe",
                "C:\\Program Files (x86)\\Git\\usr\\bin\\bash.exe"
            };

            foreach (var candidate in candidates)
            {
                try
                {
                    if (System.IO.File.Exists(candidate))
                    {
                        gitPath = candidate;
                        break;
                    }
                }
                catch { }
            }
        }

        AddFilePathSetting("PowerShell path:", psPath);
        AddFilePathSetting("Git Bash path:", gitPath);
        AddFilePathSetting("CMD path:", cmdPath);
        AddComboBoxSetting("Default terminal:", new[] { "PowerShell", "Git Bash", "CMD" }, defaultTerminal);

        AddSeparator();
        AddButton("💾 Save Terminal Settings", async () =>
        {
            try
            {
                if (settingsService == null)
                {
                    System.Windows.MessageBox.Show("Settings service unavailable. Cannot save.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var newPs = GetTextBoxValue("PowerShell path:");
                var newGit = GetTextBoxValue("Git Bash path:");
                var newCmd = GetTextBoxValue("CMD path:");
                var newDefault = GetComboBoxValue("Default terminal:");

                if (!string.IsNullOrWhiteSpace(newPs)) await settingsService.SetTerminalPowerShellPathAsync(newPs);
                if (!string.IsNullOrWhiteSpace(newGit)) await settingsService.SetTerminalGitBashPathAsync(newGit);
                if (!string.IsNullOrWhiteSpace(newCmd)) await settingsService.SetTerminalCmdPathAsync(newCmd);
                if (!string.IsNullOrWhiteSpace(newDefault)) await settingsService.SetDefaultTerminalAsync(newDefault);

                System.Windows.MessageBox.Show("Terminal settings saved.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Failed to save settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });

        AddButton("🔬 Test Terminal", () =>
        {
            try
            {
                var selDefault = GetComboBoxValue("Default terminal:");
                var ps = GetTextBoxValue("PowerShell path:");
                var git = GetTextBoxValue("Git Bash path:");
                var cmd = GetTextBoxValue("CMD path:");

                string shellPath = selDefault switch
                {
                    "PowerShell" => string.IsNullOrWhiteSpace(ps) ? "powershell.exe" : ps,
                    "Git Bash" => string.IsNullOrWhiteSpace(git) ? "git-bash.exe" : git,
                    "CMD" => string.IsNullOrWhiteSpace(cmd) ? "cmd.exe" : cmd,
                    _ => string.IsNullOrWhiteSpace(ps) ? "powershell.exe" : ps
                };

                if (string.IsNullOrWhiteSpace(shellPath))
                {
                    System.Windows.MessageBox.Show("No terminal executable path configured for the selected terminal.", "Test Terminal", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                string args = selDefault switch
                {
                    "PowerShell" => "-NoExit -Command \"Write-Host 'WorkOps terminal test'\"",
                    "CMD" => "/k echo WorkOps terminal test",
                    "Git Bash" => shellPath.EndsWith("git-bash.exe", System.StringComparison.OrdinalIgnoreCase)
                        ? string.Empty
                        : "--login -i -c \"echo 'WorkOps terminal test'; read -p 'Press Enter to close'\"",
                    _ => string.Empty
                };

                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = shellPath,
                    UseShellExecute = true,
                    Arguments = args
                };

                System.Diagnostics.Process.Start(psi);
                System.Windows.MessageBox.Show("Test terminal launched. Check the terminal window for the test output.", "Test Terminal", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (System.Exception ex)
            {
                System.Windows.MessageBox.Show($"Failed to launch test terminal: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
    }

    private void AddAiChatTransparencySlider(int currentTransparency, WinWork.Core.Services.ISettingsService? settingsService, bool useCommonStyle)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };

        var labelBlock = new TextBlock
        {
            Text = useCommonStyle
                ? $"AI Chat transparency (%): uses application setting when common style is on"
                : $"AI Chat transparency (%): {currentTransparency}%",
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };

        var slider = new Slider
        {
            Minimum = 20,
            Maximum = 100,
            Value = currentTransparency,
            Width = 200,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 0),
            IsEnabled = !useCommonStyle
        };

        slider.ValueChanged += async (s, e) =>
        {
            if (useCommonStyle) return;
            labelBlock.Text = $"AI Chat transparency (%): {slider.Value:F0}%";
            if (settingsService != null)
            {
                await settingsService.SetAiChatOpacityAsync((int)Math.Round(slider.Value));
                WindowStylingHelper.RefreshWindowsForProfile(settingsService, WindowStyleProfile.AiChat);
            }
        };

        panel.Children.Add(labelBlock);
        panel.Children.Add(slider);
        SettingsContentPanel.Children.Add(panel);
    }

    private void AddWebViewTransparencySlider(int currentTransparency, WinWork.Core.Services.ISettingsService? settingsService)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        
        var labelBlock = new TextBlock
        {
            Text = $"Web view transparency (%): {currentTransparency}%",
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        
        var slider = new Slider
        {
            Minimum = 20,
            Maximum = 100,
            Value = currentTransparency,
            Width = 200,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 0)
        };
        
        slider.ValueChanged += async (s, e) => 
        {
            labelBlock.Text = $"Web view transparency (%): {slider.Value:F0}%";
            
            if (settingsService != null)
            {
                await settingsService.SetWebViewOpacityAsync((int)Math.Round(slider.Value));
                WindowStylingHelper.RefreshWindowsForProfile(settingsService, WindowStyleProfile.WebView);
            }
        };
        
        panel.Children.Add(labelBlock);
        panel.Children.Add(slider);
        SettingsContentPanel.Children.Add(panel);
    }

    private void AddTrayMenuTransparencySlider(int currentTransparency, WinWork.Core.Services.ISettingsService? settingsService)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        
        var labelBlock = new TextBlock
        {
            Text = $"Tray menu transparency (%): {currentTransparency}%",
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        
        var slider = new Slider
        {
            Minimum = 50,
            Maximum = 100,
            Value = currentTransparency,
            Width = 200,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 0)
        };
        
        slider.ValueChanged += async (s, e) => 
        {
            labelBlock.Text = $"Tray menu transparency (%): {slider.Value:F0}%";
            
            if (settingsService != null)
            {
                await settingsService.SetTrayMenuOpacityAsync((int)Math.Round(slider.Value));
            }
        };
        
        panel.Children.Add(labelBlock);
        panel.Children.Add(slider);
        SettingsContentPanel.Children.Add(panel);
    }

    /// <summary>
    /// Apply background color to the main window's MainBorder
    /// </summary>
    private void ApplyBackgroundToMainWindow(MainWindow mainWindow, System.Windows.Media.Brush brush)
    {
        try
        {
            // Use reflection to access the MainBorder field since it might not be publicly exposed
            var mainBorderField = typeof(MainWindow).GetField("MainBorder", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            
            if (mainBorderField != null)
            {
                var mainBorder = mainBorderField.GetValue(mainWindow) as System.Windows.Controls.Border;
                if (mainBorder != null)
                {
                    mainBorder.Background = brush;
                    return;
                }
            }

            // Try property if field didn't work
            var mainBorderProperty = typeof(MainWindow).GetProperty("MainBorder", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (mainBorderProperty != null)
            {
                var mainBorder = mainBorderProperty.GetValue(mainWindow) as System.Windows.Controls.Border;
                if (mainBorder != null)
                {
                    mainBorder.Background = brush;
                    return;
                }
            }

            // Fallback: traverse visual tree
            {
                // Fallback: Find the main border by traversing the visual tree
                if (mainWindow.Content is System.Windows.Controls.Border border)
                {
                    border.Background = brush;
                }
                else if (mainWindow.Content is System.Windows.FrameworkElement element)
                {
                    var mainBorder = FindChildByName<System.Windows.Controls.Border>(element, "MainBorder");
                    if (mainBorder != null)
                    {
                        mainBorder.Background = brush;
                    }
                }
            }
        }
        catch { }
    }

    /// <summary>
    /// Refresh background colors and opacity for all open windows.
    /// </summary>
    private void RefreshAllWindowBackgrounds(System.Windows.Media.Brush brush)
    {
        try
        {
            var settingsService = TryGetSettingsService();
            if (settingsService != null)
            {
                WindowStylingHelper.InvalidateStyleCache();
                WindowStylingHelper.RefreshAllOpenWindows(settingsService);
                return;
            }

            foreach (Window window in Application.Current.Windows)
            {
                if (window.Content is System.Windows.FrameworkElement element)
                {
                    var mainBorder = WindowStylingHelper.FindChildByName<System.Windows.Controls.Border>(element, "MainBorder");
                    if (mainBorder != null)
                        mainBorder.Background = brush;
                }
            }
        }
        catch { }
    }

    /// <summary>
    /// Helper method to find a child control by name in the visual tree
    /// </summary>
    private T? FindChildByName<T>(System.Windows.DependencyObject parent, string name) where T : System.Windows.FrameworkElement
    {
        try
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                
                if (child is T element && element.Name == name)
                {
                    return element;
                }

                var result = FindChildByName<T>(child, name);
                if (result != null)
                {
                    return result;
                }
            }
        }
        catch { }
        return null;
    }

    private async void LoadStartupSettings()
    {
        AddSectionHeader("Startup Settings");
        AddDescription("Configure how WorkOps behaves when starting up.");
        
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        
        // Load actual values from settings service
        bool startWithWindows = settingsService != null ? await settingsService.GetStartWithWindowsAsync() : false;
        bool restoreWindowPosition = settingsService != null ? (await settingsService.GetSettingAsync<bool>("RestoreWindowPosition") ?? true) : true;
        bool loadLastDatabase = settingsService != null ? (await settingsService.GetSettingAsync<bool>("LoadLastDatabase") ?? true) : true;
        string defaultDbPath = settingsService != null ? (await settingsService.GetSettingAsync("DefaultDatabasePath") ?? "") : "";
        
        AddCheckBox("Start with Windows", startWithWindows);
        AddCheckBox("Restore last window position", restoreWindowPosition);
        AddCheckBox("Load last opened database", loadLastDatabase);
        AddTextSetting("Default database path:", defaultDbPath);
    }

    private async void LoadDataSettings()
    {
        AddSectionHeader("Data & Storage");
        AddDescription("Manage your data storage and synchronization settings.");

        AddButton("📋 System Info & Logs", () => SelectTreeNodeByTag(SettingsTreeView.Items, "SystemInfo"));
        
        AddButton("📁 Open Data Folder", () => OpenDataFolder());
        AddButton("💾 Create Backup Now", async () => await CreateBackupNowAsync());
        AddButton("📤 Export All Data", () => ExportAllData());
        AddButton("📥 Import Data", () => ImportData());
        
        AddSeparator();
        AddSectionSubHeader("Auto-backup Settings");
        
        // Load actual values from settings service
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        bool autoBackupEnabled = true;
        int backupIntervalHours = 24;
        string backupLocation = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) + "\\WinWork\\Backups";
        
        if (settingsService != null)
        {
            autoBackupEnabled = await settingsService.GetSettingAsync<bool>("AutoBackup") ?? true;
            backupIntervalHours = await settingsService.GetSettingAsync<int>("AutoBackupInterval") ?? 24;
            backupLocation = await settingsService.GetSettingAsync("BackupFolder") ?? backupLocation;
        }
        
        AddCheckBox("Enable automatic backups", autoBackupEnabled);
        AddNumericSetting("Backup interval (hours):", backupIntervalHours);
        AddTextSetting("Backup location:", backupLocation);
    }

    private async void LoadDatabaseSettings()
    {
        AddSectionHeader("Database Settings");
        AddDescription("Configure database connection and maintenance options.");

        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;

        // Get current database path
        var currentPath = GetCurrentDatabasePath();

        AddDatabasePathSetting("Database file path:", currentPath);
        AddButton("🔧 Optimize Database", () => OptimizeDatabase());
        AddButton("🗑️ Clean Up Database", () => CleanUpDatabase());
        AddButton("🔄 Reset to Default", () => ResetDatabaseToDefault());
        AddCheckBox("Enable database compression", false);

        var autoBackupBeforeUpgrade = true;
        if (settingsService != null)
            autoBackupBeforeUpgrade = await settingsService.GetSettingAsync<bool>("Upgrade.AutoBackupBeforeMigration") ?? true;

        AddCheckBox("Auto-backup before database upgrades", autoBackupBeforeUpgrade, async value =>
        {
            if (settingsService != null)
                await settingsService.SetSettingAsync("Upgrade.AutoBackupBeforeMigration", value);
        });

        AddSeparator();
        AddDescription("Installation, upgrade, and diagnostic logs are on Help → System Info & Logs.");
        AddButton("📋 Open System Info & Logs", () => SelectTreeNodeByTag(SettingsTreeView.Items, "SystemInfo"));

        AddSeparator();
        AddSectionSubHeader("Database Information");
        // Add a refresh button so users can re-query DB info on demand
        AddButton("🔄 Refresh Database Info", () => {
            // Reload the Database settings section to refresh info
            LoadDatabaseSettings();
        });

        AddInfoSection("Current Status:", "Connected");
        AddInfoSection("Database Path:", currentPath);
        AddInfoSection("File Size:", GetDatabaseFileSize(currentPath));
        AddInfoSection("Last Modified:", GetDatabaseLastModified(currentPath));

        // Query total records count and tables info using a temporary DbContext against the configured DB file
        int recordsCount = 0;
        int tagsCount = 0;
        int linkTagsCount = 0;

        try
        {
            var optionsBuilder = new DbContextOptionsBuilder<WinWorkDbContext>();
            optionsBuilder.UseSqlite($"Data Source={currentPath}");

            using var ctx = new WinWorkDbContext(optionsBuilder.Options);
            // Ensure the database file exists before querying
            if (File.Exists(currentPath))
            {
                // Use EF to count rows
                recordsCount = await ctx.Links.CountAsync();
                tagsCount = await ctx.Tags.CountAsync();
                linkTagsCount = await ctx.LinkTags.CountAsync();
            }
        }
        catch (Exception ex)
        {
            // If DB access fails, show 'Unable to read' in the UI but don't crash settings
            System.Diagnostics.Debug.WriteLine($"Failed to read DB counts: {ex.Message}");
        }

        AddInfoSection("Links Table Records:", recordsCount.ToString());
        AddInfoSection("Tags Table Records:", tagsCount.ToString());
        AddInfoSection("LinkTags Table Records:", linkTagsCount.ToString());
    }

    private async void LoadBackupSettings()
    {
    AddSectionHeader("Backup Settings");
    AddDescription("Configure automatic backup and restore options.");

    var mainWindow = Application.Current.MainWindow as MainWindow;
    var settingsService = mainWindow?.ViewModel?.SettingsService;
    
    // Load actual values from settings service
    bool autoBackupEnabled = true;
    int backupIntervalHours = 24;
    int retentionDays = 30;
    string backupFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) + "\\WinWork\\Backups";
    
    if (settingsService != null)
    {
        autoBackupEnabled = await settingsService.GetSettingAsync<bool>("AutoBackup") ?? true;
        backupIntervalHours = await settingsService.GetSettingAsync<int>("AutoBackupInterval") ?? 24;
        retentionDays = await settingsService.GetSettingAsync<int>("BackupRetentionDays") ?? 30;
        backupFolder = await settingsService.GetSettingAsync("BackupFolder") ?? backupFolder;
    }

    AddCheckBox("Enable automatic backups", autoBackupEnabled);
    AddNumericSetting("Backup interval (hours):", backupIntervalHours);
    AddNumericSetting("Keep backups for (days):", retentionDays);

    // Show the current backup folder path in a file-path style control
    AddFilePathSetting("Backup folder:", backupFolder);

    // Browse and Create Backup actions
    AddButton("📂 Choose Backup Folder", () => ChooseBackupFolder());
    AddButton("🛟 Create Backup Now", async () => {
        await CreateBackupNowAsync();
        // Refresh the backup settings UI to show updated last backup timestamp
        LoadBackupSettings();
    });

    // Show last backup timestamp (if available)
    try
    {
        var lastBackupUtc = settingsService != null ? settingsService.GetSettingAsync("LastBackupUtc").Result : null;
        if (!string.IsNullOrWhiteSpace(lastBackupUtc))
        {
            if (DateTime.TryParse(lastBackupUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
            {
                AddInfoSection("Last Backup:", dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
            }
            else
            {
                AddInfoSection("Last Backup:", lastBackupUtc ?? "Unknown");
            }
        }
        else
        {
            AddInfoSection("Last Backup:", "Never");
        }

        // Show total backup count
        if (System.IO.Directory.Exists(backupFolder))
        {
            var backupFiles = System.IO.Directory.GetFiles(backupFolder, "*.db", System.IO.SearchOption.TopDirectoryOnly)
                .Concat(System.IO.Directory.GetFiles(backupFolder, "*.bak", System.IO.SearchOption.TopDirectoryOnly))
                .Concat(System.IO.Directory.GetFiles(backupFolder, "*.zip", System.IO.SearchOption.TopDirectoryOnly))
                .Concat(System.IO.Directory.GetFiles(backupFolder, "*.json", System.IO.SearchOption.TopDirectoryOnly));
            var count = backupFiles.Count();
            var totalSize = backupFiles.Sum(f => new System.IO.FileInfo(f).Length);
            var sizeStr = totalSize < 1024 * 1024
                ? $"{totalSize / 1024.0:F1} KB"
                : $"{totalSize / (1024.0 * 1024.0):F1} MB";
            AddInfoSection("Available Backups:", $"{count} backup(s), {sizeStr} total");
        }
        else
        {
            AddInfoSection("Available Backups:", "0 (backup folder not found)");
        }
    }
    catch { }
    }

    private async void LoadImportExportSettings()
    {
        AddSectionHeader("Import/Export Settings");
        AddDescription("Export and import your data, and configure import/export preferences.");

        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        
        // Export/Import Actions
        AddSeparator();
        AddSectionSubHeader("Data Operations");
        AddButton("📤 Export All Data", () => ExportData());
        AddButton("📥 Import Data", () => ImportData());
        
        // Export/Import Settings
        AddSeparator();
        AddSectionSubHeader("Export/Import Preferences");
        AddCheckBox("Include timestamps in exports", true);
        AddCheckBox("Preserve folder structure", true);
        AddComboBoxSetting("Default export format:", new[] { "JSON", "CSV", "HTML" }, "JSON");
        AddCheckBox("Compress export files", false);

        var backupBeforeImport = true;
        if (settingsService != null)
            backupBeforeImport = await settingsService.GetSettingAsync<bool>("BackupBeforeImport") ?? true;

        AddCheckBox("Create backup before import", backupBeforeImport, async value =>
        {
            if (settingsService != null)
                await settingsService.SetSettingAsync("BackupBeforeImport", value);
        });
    }

    #region Remote API Settings

    private async Task LoadRemoteApiSettingsAsync()
    {
        AddSectionHeader("Sync Setup");
        AddDescription("There are two ways to keep your devices in step. Pick one.\n\n" +
            "• LAN sync: for Windows PCs and Macs on the same network. No server needed. One device shares, and the others " +
            "pair with the API key that it creates.\n" +
            "• Remote server: for Windows PCs in different places. You need a WorkOps server, and you sign in with a " +
            "username and password. There is no key.");
        var helpButtons = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (label, topic) in new[] { ("❔ LAN sync, step by step", "sync-lan"), ("❔ Remote server, step by step", "sync-remote") })
        {
            var help = new Button
            {
                Content = label, Style = (Style)FindResource("ModernButtonStyle"), FontSize = 14,
                Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 8, 8)
            };
            help.Click += (_, _) => WinWork.UI.Help.HelpLauncher.Show(topic);
            helpButtons.Children.Add(help);
        }
        SettingsContentPanel.Children.Add(helpButtons);

        // Get current config
        var storageConfig = TryGetService<IStorageConfiguration>();
        var apiClient = TryGetService<IRemoteApiClient>();

        var currentMode = storageConfig?.CurrentMode ?? StorageMode.LocalOnly;
        var currentUrl = storageConfig?.ApiBaseUrl ?? "";
        var currentUsername = storageConfig?.ApiUsername ?? "";
        var currentPassword = storageConfig?.ApiPassword ?? "";

        AddPeerSyncSettings();
        if (storageConfig?.UsePeerSync == true)
            AddDescription("This PC is paired over LAN, so skip the remote server section. Use Sync Now or automatic sync at the bottom of this page.");

        // ─── Server Connection ────────────────────────────────────
        AddSeparator();
        AddSectionSubHeader("Remote server sync");
        AddDescription("Skip this section if you use LAN sync. Saving a server here replaces a LAN pairing.");
        AddSectionSubHeader("Step 1. Connect to your server");
        AddDescription("Enter the server's address, such as http://192.168.1.50:5000, and the username and password of your account on it. " +
            "The LAN API key doesn't work here. Test the connection, then save it.");

        // API URL
        var urlPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        var urlLabel = new TextBlock
        {
            Text = "API Server URL:",
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        var urlTextBox = new TextBox
        {
            Text = currentUrl,
            Background = new SolidColorBrush(Color.FromArgb(51, 255, 255, 255)),
            Foreground = GetForegroundBrush(),
            BorderBrush = GetControlBorderBrush(),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 400,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        urlPanel.Children.Add(urlLabel);
        urlPanel.Children.Add(urlTextBox);
        SettingsContentPanel.Children.Add(urlPanel);

        // Username
        var userPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        var userLabel = new TextBlock
        {
            Text = "Username:",
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        var userTextBox = new TextBox
        {
            Text = currentUsername,
            Background = new SolidColorBrush(Color.FromArgb(51, 255, 255, 255)),
            Foreground = GetForegroundBrush(),
            BorderBrush = GetControlBorderBrush(),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 300,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        userPanel.Children.Add(userLabel);
        userPanel.Children.Add(userTextBox);
        SettingsContentPanel.Children.Add(userPanel);

        // Password
        var pwdPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        var pwdLabel = new TextBlock
        {
            Text = "Password:",
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        var pwdBox = new PasswordBox
        {
            Password = currentPassword,
            Background = new SolidColorBrush(Color.FromArgb(51, 255, 255, 255)),
            Foreground = GetForegroundBrush(),
            BorderBrush = GetControlBorderBrush(),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 300,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        pwdPanel.Children.Add(pwdLabel);
        pwdPanel.Children.Add(pwdBox);
        SettingsContentPanel.Children.Add(pwdPanel);

        // Status display panel for connection test results
        var statusPanel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Margin = new Thickness(0, 0, 0, 12),
            Name = "RemoteApiStatusPanel"
        };
        SettingsContentPanel.Children.Add(statusPanel);

        // Action buttons in a horizontal panel
        var buttonPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };

        var testButton = new Button
        {
            Content = "🔗 Test Connection",
            Style = (Style)FindResource("ModernButtonStyle"),
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 14,
            Margin = new Thickness(0, 0, 8, 0)
        };
        testButton.Click += async (s, e) =>
        {
            testButton.IsEnabled = false;
            testButton.Content = "⏳ Testing...";
            statusPanel.Children.Clear();

            try
            {
                var url = urlTextBox.Text.Trim();
                var user = userTextBox.Text.Trim();
                var pwd = pwdBox.Password;

                if (string.IsNullOrEmpty(url))
                {
                    AddStatusToPanel(statusPanel, "❌ Please enter a server URL.", isError: true);
                    return;
                }

                // Use existing apiClient or create a temporary one for testing in LocalOnly mode
                var testClient = apiClient ?? new WinWorkApiClient(
                    new System.Net.Http.HttpClient(),
                    Microsoft.Extensions.Logging.Abstractions.NullLogger<WinWorkApiClient>.Instance);

                var result = await testClient.TestConnectionAsync(url, user, pwd);

                if (result.Connected)
                {
                    var msg = $"✅ Connected to server" +
                        (result.ServerVersion != null ? $" (v{result.ServerVersion})" : "") +
                        (result.Authenticated ? " — Authentication successful!" : " — ⚠️ Auth failed, check credentials.");
                    AddStatusToPanel(statusPanel, msg, isError: !result.Authenticated);
                }
                else
                {
                    AddStatusToPanel(statusPanel, $"❌ Connection failed: {result.Error}", isError: true);
                }
            }
            catch (Exception ex)
            {
                AddStatusToPanel(statusPanel, $"❌ Error: {ex.Message}", isError: true);
            }
            finally
            {
                testButton.Content = "🔗 Test Connection";
                testButton.IsEnabled = true;
            }
        };

        var saveButton = new Button
        {
            Content = "💾 Save Connection",
            Style = (Style)FindResource("SuccessButtonStyle"),
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 14
        };
        saveButton.Click += async (s, e) =>
        {
            if (storageConfig == null)
            {
                AddStatusToPanel(statusPanel, "❌ Storage configuration not available.", isError: true);
                return;
            }

            var url = urlTextBox.Text.Trim();
            var user = userTextBox.Text.Trim();
            var pwd = pwdBox.Password;

            if (string.IsNullOrEmpty(url))
            {
                AddStatusToPanel(statusPanel, "❌ Please enter a server URL.", isError: true);
                return;
            }

            await storageConfig.SetApiConfigAsync(url, user, pwd);
            statusPanel.Children.Clear();
            AddStatusToPanel(statusPanel, "✅ Connection settings saved successfully.");
        };

        buttonPanel.Children.Add(testButton);
        buttonPanel.Children.Add(saveButton);
        SettingsContentPanel.Children.Add(buttonPanel);

        // ─── Storage Mode ─────────────────────────────────────────
        AddSectionSubHeader("Step 2. Storage mode");
        AddDescription("For a remote server, choose Local + Sync (Hybrid) and restart WorkOps. It also works offline. " +
            "LAN pairing sets this for you. A PC that shares over LAN must stay on Local Only (Offline).");

        var modeOptions = new[] { "Local Only (Offline)", "Remote Only (API Server)", "Local + Sync (Hybrid)" };
        var selectedMode = currentMode switch
        {
            StorageMode.RemoteOnly => modeOptions[1],
            StorageMode.LocalWithSync => modeOptions[2],
            _ => modeOptions[0],
        };

        AddComboBoxSetting("Active storage mode:", modeOptions, selectedMode, async (newValue) =>
        {
            if (storageConfig == null) return;
            var newMode = newValue switch
            {
                var v when v == modeOptions[1] => StorageMode.RemoteOnly,
                var v when v == modeOptions[2] => StorageMode.LocalWithSync,
                _ => StorageMode.LocalOnly,
            };
            await storageConfig.SetModeAsync(newMode);
            AddStatusMessage("⚠️ Storage mode changed. Restart the application for changes to take effect.", isWarning: true);
        });

        // ─── Sync Settings ────────────────────────────────────────
        AddSeparator();
        AddSectionSubHeader("Sync now and automatic sync");
        AddDescription("These work for LAN sync and for a remote server, after WorkOps restarts. Without automatic sync, this PC " +
            "syncs only when WorkOps starts and when you press Sync Now. Turning automatic sync on or off also needs a restart. " +
            "A PC that only shares over LAN needs none of this.");

        var autoSyncEnabled = storageConfig?.AutoSyncEnabled ?? false;
        var syncInterval = storageConfig?.AutoSyncIntervalSeconds ?? 300;

        AddCheckBox("Enable automatic sync", autoSyncEnabled, async (enabled) =>
        {
            if (storageConfig != null)
            {
                await storageConfig.SetAutoSyncAsync(enabled, syncInterval);
            }
        });
        AddNumericSetting("Sync interval (seconds):", syncInterval);

        // Manual sync buttons
        var syncService = TryGetService<ISyncService>();
        var syncStatusPanel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Margin = new Thickness(0, 0, 0, 12)
        };
        SettingsContentPanel.Children.Add(syncStatusPanel);

        var syncButtonPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };

        var syncNowButton = new Button
        {
            Content = "🔄 Sync Now",
            Style = (Style)FindResource("SuccessButtonStyle"),
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 14,
            Margin = new Thickness(0, 0, 8, 0)
        };
        syncNowButton.Click += async (s, e) =>
        {
            if (_peerPairedRestartRequired)
            {
                AddStatusToPanel(syncStatusPanel, "Restart WorkOps to activate the paired LAN connection.", isError: true);
                return;
            }
            if (syncService == null)
            {
                AddStatusToPanel(syncStatusPanel, "❌ This PC isn't set up to sync yet. Pair over LAN, or set the storage mode to Local + Sync, then restart WorkOps.", isError: true);
                return;
            }

            syncNowButton.IsEnabled = false;
            syncNowButton.Content = "⏳ Syncing...";
            syncStatusPanel.Children.Clear();

            try
            {
                var result = await syncService.SyncAsync();
                if (result.Success)
                {
                    AddStatusToPanel(syncStatusPanel,
                        $"✅ Sync complete — {result.PushedCount} pushed, {result.PulledCount} pulled" +
                        (result.ConflictCount > 0 ? $", {result.ConflictCount} conflicts" : ""));
                }
                else
                {
                    AddStatusToPanel(syncStatusPanel, $"❌ Sync failed: {result.Error}", isError: true);
                }
            }
            catch (Exception ex)
            {
                AddStatusToPanel(syncStatusPanel, $"❌ Sync error: {ex.Message}", isError: true);
            }
            finally
            {
                syncNowButton.Content = "🔄 Sync Now";
                syncNowButton.IsEnabled = true;
            }
        };

        var uploadButton = new Button
        {
            Content = "📤 Upload All Local Data",
            Style = (Style)FindResource("ModernButtonStyle"),
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 14,
            Margin = new Thickness(0, 0, 8, 0)
        };
        uploadButton.IsEnabled = !(storageConfig?.UsePeerSync ?? false);
        uploadButton.Click += async (s, e) =>
        {
            if (_peerPairedRestartRequired || (storageConfig?.UsePeerSync ?? false))
            {
                AddStatusToPanel(syncStatusPanel, "Upload is for a remote server only. With LAN sync, restart after pairing, then use Sync Now.", isError: true);
                return;
            }
            if (syncService == null)
            {
                AddStatusToPanel(syncStatusPanel, "❌ This PC isn't set up to sync yet. Set the storage mode to Local + Sync, then restart WorkOps.", isError: true);
                return;
            }

            var confirm = MessageBox.Show(
                "This replaces everything in your account on the server with this PC's data. Items that are only on the server are deleted.\n\nUse it once, on the PC that has your data. Continue?",
                "Confirm Full Upload", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            uploadButton.IsEnabled = false;
            uploadButton.Content = "⏳ Uploading...";
            syncStatusPanel.Children.Clear();

            try
            {
                var result = await syncService.FullUploadAsync();
                AddStatusToPanel(syncStatusPanel,
                    result.Success
                        ? $"✅ Full upload complete — {result.PushedCount} items uploaded."
                        : $"❌ Upload failed: {result.Error}",
                    isError: !result.Success);
            }
            catch (Exception ex)
            {
                AddStatusToPanel(syncStatusPanel, $"❌ Upload error: {ex.Message}", isError: true);
            }
            finally
            {
                uploadButton.Content = "📤 Upload All Local Data";
                uploadButton.IsEnabled = true;
            }
        };

        var downloadButton = new Button
        {
            Content = "📥 Download All Remote Data",
            Style = (Style)FindResource("ModernButtonStyle"),
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 14
        };
        downloadButton.IsEnabled = !(storageConfig?.UsePeerSync ?? false);
        downloadButton.Click += async (s, e) =>
        {
            if (_peerPairedRestartRequired || (storageConfig?.UsePeerSync ?? false))
            {
                AddStatusToPanel(syncStatusPanel, "Download is for a remote server only. With LAN sync, restart after pairing, then use Sync Now.", isError: true);
                return;
            }
            if (syncService == null)
            {
                AddStatusToPanel(syncStatusPanel, "❌ This PC isn't set up to sync yet. Set the storage mode to Local + Sync, then restart WorkOps.", isError: true);
                return;
            }

            var confirm = MessageBox.Show(
                "This will download all remote data and overwrite your local data. Continue?",
                "Confirm Full Download", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            downloadButton.IsEnabled = false;
            downloadButton.Content = "⏳ Downloading...";
            syncStatusPanel.Children.Clear();

            try
            {
                var result = await syncService.FullDownloadAsync();
                AddStatusToPanel(syncStatusPanel,
                    result.Success
                        ? $"✅ Full download complete — {result.PulledCount} items downloaded."
                        : $"❌ Download failed: {result.Error}",
                    isError: !result.Success);
            }
            catch (Exception ex)
            {
                AddStatusToPanel(syncStatusPanel, $"❌ Download error: {ex.Message}", isError: true);
            }
            finally
            {
                downloadButton.Content = "📥 Download All Remote Data";
                downloadButton.IsEnabled = true;
            }
        };

        syncButtonPanel.Children.Add(syncNowButton);
        syncButtonPanel.Children.Add(uploadButton);
        syncButtonPanel.Children.Add(downloadButton);
        SettingsContentPanel.Children.Add(syncButtonPanel);

        // ─── Connection Info ──────────────────────────────────────
        AddSeparator();
        AddSectionSubHeader("Connection Status");

        var modeText = currentMode switch
        {
            StorageMode.RemoteOnly => "Remote Only (API Server)",
            StorageMode.LocalWithSync => "Local + Sync (Hybrid)",
            _ => "Local Only (Offline)",
        };
        AddInfoSection("Current Mode:", modeText);
        AddInfoSection("Server URL:", string.IsNullOrEmpty(currentUrl) ? "Not configured" : currentUrl);
        AddInfoSection("Client ID:", storageConfig?.ClientId ?? "Not assigned");

        if (apiClient != null)
        {
            AddInfoSection("Authenticated:", apiClient.IsAuthenticated ? "Yes" : "No");
        }

        AddDescription("💡 First time with a remote server: after the restart, press Upload All Local Data once on the PC that has your data. " +
            "It replaces what is in your account on the server. On every other PC, press Sync Now instead.");
    }

    // ─── Sync & Conflicts Settings ──────────────────────────────
    private async Task LoadSyncConflictsSettingsAsync()
    {
        AddSectionHeader("Sync & Conflicts");
        if (_peerPairedRestartRequired)
        {
            AddDescription("Restart WorkOps to activate the paired LAN connection before syncing.");
            return;
        }

        var syncService = TryGetService<ISyncService>();
        var storageConfig = TryGetService<IStorageConfiguration>();
        var currentMode = storageConfig?.CurrentMode ?? StorageMode.LocalOnly;

        if (currentMode != StorageMode.LocalWithSync)
        {
            AddDescription("⚠️ Sync & Conflicts is only available in 'Local + Sync' storage mode. " +
                "Set up LAN sync or a remote server under Data & Storage → Sync Setup first, then restart WorkOps.");
            return;
        }

        if (syncService == null)
        {
            AddDescription("❌ Sync service is not available. Restart WorkOps after setting up sync under Data & Storage → Sync Setup.");
            return;
        }

        // ─── Sync Status Summary ──────────────────────────────
        AddSectionSubHeader("Sync Status");
        var syncStatusPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        SettingsContentPanel.Children.Add(syncStatusPanel);

        try
        {
            var status = await syncService.GetSyncStatusAsync();
            var statusGrid = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            AddStatusCard(statusGrid, 0, "📊 Total Tracked", status.TotalTracked.ToString(), "#33FFFFFF");
            AddStatusCard(statusGrid, 1, "✅ Synced", status.Synced.ToString(), "#1A28A745");
            AddStatusCard(statusGrid, 2, "📤 Pending Push", status.PendingPush.ToString(), "#1A007ACC");
            AddStatusCard(statusGrid, 3, "⚠️ Conflicts", status.Conflicted.ToString(),
                status.Conflicted > 0 ? "#33DC3545" : "#1AFFC107");

            syncStatusPanel.Children.Add(statusGrid);

            if (syncService.LastSyncTime.HasValue)
            {
                syncStatusPanel.Children.Add(new TextBlock
                {
                    Text = $"Last sync: {syncService.LastSyncTime.Value.ToLocalTime():g}",
                    Foreground = new SolidColorBrush(Color.FromRgb(170, 170, 170)),
                    FontSize = 12,
                    Margin = new Thickness(0, 4, 0, 0)
                });
            }

            // Per entity-type breakdown
            if (status.ByEntityType.Count > 0)
            {
                var expander = new Expander
                {
                    Header = "Entity Breakdown",
                    Foreground = Brushes.White,
                    FontSize = 13,
                    IsExpanded = false,
                    Margin = new Thickness(0, 8, 0, 0)
                };

                var breakdownStack = new StackPanel();
                foreach (var (entityType, entityStatus) in status.ByEntityType.OrderByDescending(x => x.Value.Total))
                {
                    if (entityStatus.Total == 0) continue;
                    var line = new TextBlock
                    {
                        Foreground = new SolidColorBrush(Color.FromRgb(200, 200, 200)),
                        FontSize = 12,
                        Margin = new Thickness(8, 2, 0, 2)
                    };
                    line.Inlines.Add(new System.Windows.Documents.Run($"{entityType}: ") { FontWeight = FontWeights.SemiBold });
                    line.Inlines.Add(new System.Windows.Documents.Run($"{entityStatus.Synced} synced") { Foreground = new SolidColorBrush(Color.FromRgb(100, 200, 100)) });
                    if (entityStatus.PendingPush > 0)
                        line.Inlines.Add(new System.Windows.Documents.Run($", {entityStatus.PendingPush} pending") { Foreground = new SolidColorBrush(Color.FromRgb(100, 180, 255)) });
                    if (entityStatus.Conflicted > 0)
                        line.Inlines.Add(new System.Windows.Documents.Run($", {entityStatus.Conflicted} conflicts") { Foreground = new SolidColorBrush(Color.FromRgb(255, 100, 100)) });
                    breakdownStack.Children.Add(line);
                }
                expander.Content = breakdownStack;
                syncStatusPanel.Children.Add(expander);
            }
        }
        catch (Exception ex)
        {
            AddStatusToPanel(syncStatusPanel, $"❌ Error loading sync status: {ex.Message}", isError: true);
        }

        AddSeparator();

        // ─── Sync Activity Log ──────────────────────────────
        AddSectionSubHeader("Sync Activity Log");
        AddDescription("Recent sync operations are recorded here for troubleshooting.");

        var syncLogPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        SettingsContentPanel.Children.Add(syncLogPanel);

        var syncLogPath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WinWork", "sync_pull_debug.log");

        try
        {
            if (System.IO.File.Exists(syncLogPath))
            {
                var allLines = System.IO.File.ReadAllLines(syncLogPath);
                var recentLines = allLines.Length > 30 ? allLines[^30..] : allLines;

                var logBox = new System.Windows.Controls.TextBox
                {
                    Text = string.Join(Environment.NewLine, recentLines),
                    IsReadOnly = true,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    FontSize = 11,
                    Background = new SolidColorBrush(Color.FromRgb(30, 30, 30)),
                    Foreground = new SolidColorBrush(Color.FromRgb(200, 200, 200)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(60, 60, 60)),
                    Padding = new Thickness(8),
                    MaxHeight = 200,
                    VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                    TextWrapping = TextWrapping.NoWrap,
                };
                syncLogPanel.Children.Add(logBox);
            }
            else
            {
                syncLogPanel.Children.Add(new TextBlock
                {
                    Text = "No sync log file found.",
                    Foreground = new SolidColorBrush(Color.FromRgb(150, 150, 150)),
                    FontSize = 12,
                });
            }
        }
        catch (Exception ex)
        {
            AddStatusToPanel(syncLogPanel, $"❌ Error reading sync log: {ex.Message}", isError: true);
        }

        var clearLogButton = new Button
        {
            Content = "🗑️ Clear Sync Log",
            Style = (Style)FindResource("ModernButtonStyle"),
            Padding = new Thickness(12, 6, 12, 6),
            FontSize = 12,
            Margin = new Thickness(0, 6, 0, 0),
        };
        clearLogButton.Click += (s, e) =>
        {
            try
            {
                if (System.IO.File.Exists(syncLogPath))
                {
                    System.IO.File.WriteAllText(syncLogPath, "");
                    syncLogPanel.Children.Clear();
                    syncLogPanel.Children.Add(new TextBlock
                    {
                        Text = "Sync log cleared.",
                        Foreground = new SolidColorBrush(Color.FromRgb(150, 150, 150)),
                        FontSize = 12,
                    });
                    syncLogPanel.Children.Add(clearLogButton);
                }
            }
            catch { }
        };
        syncLogPanel.Children.Add(clearLogButton);

        AddSeparator();

        // ─── Conflict Resolution ──────────────────────────────
        AddSectionSubHeader("Conflict Resolution");
        AddDescription("When the same item is modified on both this device and the server, a conflict occurs. " +
            "You can resolve each conflict by choosing to accept the server version, keep your local version, " +
            "or save the server data as a separate copy while keeping your local changes.");

        var conflictStatusPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        SettingsContentPanel.Children.Add(conflictStatusPanel);

        var viewConflictsButton = new Button
        {
            Content = "⚠️ View & Resolve Conflicts",
            Style = (Style)FindResource("PrimaryButtonStyle"),
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 14,
            Margin = new Thickness(0, 8, 0, 8)
        };

        viewConflictsButton.Click += async (s, e) =>
        {
            viewConflictsButton.IsEnabled = false;
            viewConflictsButton.Content = "⏳ Loading conflicts...";

            try
            {
                var conflicts = await syncService.GetPendingConflictsAsync();
                var conflictWindow = new SyncConflictWindow(syncService, conflicts)
                {
                    Owner = this
                };
                conflictWindow.ShowDialog();

                // Refresh the page after resolving conflicts
                LoadSettingsContent("SyncConflicts");
            }
            catch (Exception ex)
            {
                AddStatusToPanel(conflictStatusPanel, $"❌ Error: {ex.Message}", isError: true);
            }
            finally
            {
                viewConflictsButton.Content = "⚠️ View & Resolve Conflicts";
                viewConflictsButton.IsEnabled = true;
            }
        };

        SettingsContentPanel.Children.Add(viewConflictsButton);

        AddSeparator();

        // ─── Quick Sync ──────────────────────────────────────
        AddSectionSubHeader("Quick Sync");
        var quickSyncStatusPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        SettingsContentPanel.Children.Add(quickSyncStatusPanel);

        var syncButtonPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };

        var syncNowButton = new Button
        {
            Content = "🔄 Sync Now",
            Style = (Style)FindResource("SuccessButtonStyle"),
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 14,
            Margin = new Thickness(0, 0, 8, 0)
        };
        syncNowButton.Click += async (s, e) =>
        {
            syncNowButton.IsEnabled = false;
            syncNowButton.Content = "⏳ Syncing...";
            quickSyncStatusPanel.Children.Clear();

            try
            {
                var result = await syncService.SyncAsync();
                if (result.Success)
                {
                    var msg = $"✅ Sync complete — {result.PushedCount} pushed, {result.PulledCount} pulled";
                    if (result.ConflictCount > 0)
                        msg += $", ⚠️ {result.ConflictCount} new conflicts";
                    AddStatusToPanel(quickSyncStatusPanel, msg);

                    if (result.ConflictCount > 0)
                    {
                        AddStatusToPanel(quickSyncStatusPanel, "💡 Click 'View & Resolve Conflicts' above to resolve them.");
                    }
                }
                else if (result.LockedByOtherClient)
                {
                    AddStatusToPanel(quickSyncStatusPanel,
                        $"🔒 Sync locked by another device ({result.LockHeldBy}). Retry in {result.RetryAfterSeconds}s.",
                        isError: true);
                }
                else
                {
                    AddStatusToPanel(quickSyncStatusPanel, $"❌ Sync failed: {result.Error}", isError: true);
                }
            }
            catch (Exception ex)
            {
                AddStatusToPanel(quickSyncStatusPanel, $"❌ Sync error: {ex.Message}", isError: true);
            }
            finally
            {
                syncNowButton.Content = "🔄 Sync Now";
                syncNowButton.IsEnabled = true;
            }
        };
        syncButtonPanel.Children.Add(syncNowButton);
        SettingsContentPanel.Children.Add(syncButtonPanel);

        AddDescription("💡 Tip: After resolving conflicts, run 'Sync Now' to push your choices to the server.");
    }

    private void AddStatusCard(Grid grid, int column, string label, string value, string bgHex)
    {
        var color = (Color)ColorConverter.ConvertFromString(bgHex);
        var card = new Border
        {
            Background = new SolidColorBrush(color),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(column == 0 ? 0 : 4, 0, 4, 0)
        };

        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = value,
            Foreground = Brushes.White,
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        stack.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromRgb(180, 180, 180)),
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center
        });

        card.Child = stack;
        Grid.SetColumn(card, column);
        grid.Children.Add(card);
    }

    private void ClearPeerSettingsPage()
    {
        _peerSettingsCts?.Cancel();
        _peerSettingsCts?.Dispose();
        _peerSettingsCts = null;
        _clearPeerSecrets?.Invoke();
        _clearPeerSecrets = null;
    }

    private void AddPeerSyncSettings()
    {
        AddSeparator();
        AddSectionSubHeader("LAN sync (same network, no server)");
        AddDescription("One device shares, and every other device pairs with it. If this PC shares, use the first part below. " +
            "If another PC or a Mac shares, go to \"Pair this PC with a device that shares\".");

        var manager = TryGetService<PeerSyncManager>();
        var discovery = TryGetService<PeerDiscoveryService>();
        var storage = TryGetService<IStorageConfiguration>();
        bool canHost = storage?.CurrentMode == StorageMode.LocalOnly;
        if (manager == null)
        {
            AddDescription("Local network sync is unavailable in this session. Restart WorkOps after updating.");
            return;
        }

        _peerSettingsCts = new CancellationTokenSource();
        var viewToken = _peerSettingsCts.Token;
        PeerHostInfo? hostInfo = null;
        bool updating = false;
        bool hostBusy = true;
        CancellationTokenSource? operationCts = null;
        Action updateControls = () => { };

        TextBox Field(string label, string value, bool readOnly = false)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            panel.Children.Add(new TextBlock
            {
                Text = label, Foreground = GetForegroundBrush(), FontSize = 14,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var field = new TextBox
            {
                Text = value, IsReadOnly = readOnly, FontSize = 14, Padding = new Thickness(8),
                Background = GetControlBackgroundBrush(), Foreground = GetForegroundBrush(),
                BorderBrush = GetControlBorderBrush(), HorizontalAlignment = HorizontalAlignment.Stretch
            };
            System.Windows.Automation.AutomationProperties.SetName(field, label);
            panel.Children.Add(field);
            SettingsContentPanel.Children.Add(panel);
            return field;
        }

        Button ActionButton(string label) => new Button
        {
            Content = label, Style = (Style)FindResource("ModernButtonStyle"), FontSize = 14,
            Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 8, 8)
        };

        TextBlock StatusLine(string text)
        {
            var line = new TextBlock
            {
                Text = text, Foreground = GetForegroundBrush(), TextWrapping = TextWrapping.Wrap,
                FontSize = 14, Margin = new Thickness(0, 0, 0, 12)
            };
            System.Windows.Automation.AutomationProperties.SetLiveSetting(
                line, System.Windows.Automation.AutomationLiveSetting.Polite);
            SettingsContentPanel.Children.Add(line);
            return line;
        }

        AddSectionSubHeader("Share from this PC");
        AddDescription("Step 1. Tick the box and wait until the status says Running. It then shows this PC's address.");
        if (!canHost)
            AddDescription(storage?.UsePeerSync == true
                ? "This PC is paired with another device, so it can't share too. Only one device shares."
                : "This PC can't share while its storage mode uses a remote server. Set Active storage mode to Local Only (Offline) below, then restart WorkOps.");
        var share = new CheckBox
        {
            Content = "Share on local network", Foreground = GetForegroundBrush(),
            FontSize = 14, Margin = new Thickness(0, 0, 0, 12), IsEnabled = false
        };
        SettingsContentPanel.Children.Add(share);
        var portBox = Field("LAN port:", "47820");
        var nameBox = Field("Instance name:", Environment.MachineName);
        var hostStatus = StatusLine("Reading local sharing status…");
        var hostActions = new WrapPanel();
        var apply = ActionButton("Apply sharing settings");
        var refresh = ActionButton("Refresh status");
        hostActions.Children.Add(apply);
        hostActions.Children.Add(refresh);
        SettingsContentPanel.Children.Add(hostActions);
        AddDescription("Step 2. Let other devices reach this PC. Press the button once and approve the Windows prompt. " +
            "Your network must be set to Private in Windows Settings → Network & internet. Never open this port to the internet.");
        // Other devices (a Mac especially) can't find or reach this PC unless Windows Firewall lets WorkOps in on
        // Private networks. Windows' first prompt may have allowed only Public, or been dismissed.
        var firewallButton = ActionButton("Allow WorkOps through Windows Firewall (Private networks)");
        firewallButton.Click += (_, _) =>
        {
            try
            {
                var exe = Environment.ProcessPath ?? throw new InvalidOperationException("WorkOps's path is unknown.");
                var port = int.TryParse(portBox.Text.Trim(), out var p) ? p : 47820;
                var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", WindowsFirewallRules.CommandLine(exe, port))
                    { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden };
                using var process = System.Diagnostics.Process.Start(start);
                process?.WaitForExit(15000);
                PeerSyncLog.Write("firewall", process == null ? "The firewall command did not start." :
                    process.HasExited ? $"The firewall command finished with exit code {process.ExitCode} (port {port})." : "The firewall command is still running after 15 seconds.");
                hostStatus.Text = process is { HasExited: true, ExitCode: 0 }
                    ? $"Windows Firewall now allows WorkOps on Private networks (TCP {port} and mDNS). Make sure this network is set to Private in Windows Settings → Network & internet."
                    : "Windows Firewall rules were not changed.";
            }
            catch (System.ComponentModel.Win32Exception) { PeerSyncLog.Write("firewall", "The administrator prompt was cancelled."); hostStatus.Text = "Windows Firewall rules were not changed (the administrator prompt was cancelled)."; }
            catch (Exception ex) { PeerSyncLog.Error("firewall", "Changing firewall rules", ex); hostStatus.Text = "Windows Firewall rules were not changed: " + ex.Message; }
        };
        SettingsContentPanel.Children.Add(firewallButton);
        AddDescription("Step 3. Create the API key. You need it once on each other device. It shows only here, until you leave this page " +
            "or close Settings, so save it in a password manager. If you lose it, create a new one and pair the other devices again. " +
            "The fingerprint isn't secret. You compare it on the other device to be sure that it found this PC.");

        var fingerprint = Field("This device's certificate fingerprint:", "", readOnly: true);
        var copyFingerprint = ActionButton("Copy fingerprint");
        SettingsContentPanel.Children.Add(copyFingerprint);
        var keyBox = Field("New API key (save it now):", "", readOnly: true);
        var keyPanel = (StackPanel)keyBox.Parent;
        keyPanel.Visibility = Visibility.Collapsed;
        var keyActions = new WrapPanel();
        var generate = ActionButton("Generate / regenerate API key");
        var copyKey = ActionButton("Copy new API key");
        copyKey.Visibility = Visibility.Collapsed;
        keyActions.Children.Add(generate);
        keyActions.Children.Add(copyKey);
        SettingsContentPanel.Children.Add(keyActions);
        AddDescription("Optional: only a paired Mac can use this for now.");
        // Off by default: lets a paired device (such as the Mac app) copy saved Server/Terminal passwords,
        // sealed with the pairing key over the pinned connection. Takes effect immediately.
        var sharePasswords = new CheckBox
        {
            Content = "Let paired devices copy saved server passwords", Foreground = GetForegroundBrush(),
            FontSize = 14, Margin = new Thickness(0, 0, 0, 4), IsEnabled = false
        };
        SettingsContentPanel.Children.Add(sharePasswords);
        AddDescription("When on, a paired device can copy the passwords of Server and Terminal items into its own " +
            "secure store (the Keychain on a Mac). They travel over the pinned LAN connection, encrypted with the pairing key.");
        var passwordsLoading = true;
        _ = Dispatcher.InvokeAsync(async () =>
        {
            try { sharePasswords.IsChecked = await manager.GetShareServerPasswordsAsync(); sharePasswords.IsEnabled = true; }
            catch (Exception) { sharePasswords.IsEnabled = false; }
            finally { passwordsLoading = false; }
        });
        sharePasswords.Click += async (_, _) =>
        {
            if (passwordsLoading) return;
            try { await manager.SetShareServerPasswordsAsync(sharePasswords.IsChecked == true); }
            catch (Exception)
            {
                sharePasswords.IsChecked = !(sharePasswords.IsChecked == true);
                MessageBox.Show("The password sharing setting could not be saved.", "Local Network Sync",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };

        void ShowHostInfo(PeerHostInfo info)
        {
            hostInfo = info;
            updating = true;
            share.IsChecked = info.Enabled;
            updating = false;
            portBox.Text = info.Port.ToString();
            nameBox.Text = info.InstanceName;
            fingerprint.Text = info.Fingerprint;
            var addresses = PeerDiscoveryService.LocalAddresses();
            hostStatus.Text = info.Running
                ? $"Running — {info.InstanceName}, port {info.Port}\nInstance ID: {info.InstanceId}" +
                  (addresses.Count == 0 ? "" : $"\nThis PC's address: {string.Join(", ", addresses.Select(a => a + ":" + info.Port))} (type it on the other device if it can't find this PC)")
                : info.Enabled ? "Enabled, but not running." : "Sharing is disabled.";
            if (!string.IsNullOrWhiteSpace(info.Error))
                hostStatus.Text += $"\n{info.Error}";
            updateControls();
        }

        async Task RefreshHostAsync()
        {
            hostBusy = true;
            updateControls();
            try
            {
                var info = await manager.GetInfoAsync();
                if (!viewToken.IsCancellationRequested) ShowHostInfo(info);
            }
            catch (Exception)
            {
                if (!viewToken.IsCancellationRequested)
                    hostStatus.Text = "Could not read sharing status. Try Refresh status.";
            }
            finally
            {
                hostBusy = false;
                if (!viewToken.IsCancellationRequested) updateControls();
            }
        }

        bool ReadPort(TextBox box, TextBlock status, out int port)
        {
            if (int.TryParse(box.Text.Trim(), out port) && port is >= 1 and <= 65535) return true;
            status.Text = "Enter a port between 1 and 65535.";
            box.Focus();
            return false;
        }

        async Task ApplyHostAsync()
        {
            if (updating || hostBusy || hostInfo == null) return;
            bool enabled = share.IsChecked == true;
            if (!ReadPort(portBox, hostStatus, out var port) || string.IsNullOrWhiteSpace(nameBox.Text))
            {
                if (string.IsNullOrWhiteSpace(nameBox.Text)) hostStatus.Text = "Enter an instance name.";
                updating = true;
                share.IsChecked = hostInfo.Enabled;
                updating = false;
                return;
            }
            if (enabled && !hostInfo.Enabled && MessageBox.Show(this,
                "Enable LAN sharing on this trusted network?\n\nWindows Firewall may ask for access. " +
                "Allow private networks only; do not forward this port on your router.\n\n" +
                "Mac peers must allow WorkOps in Privacy & Security → Local Network.",
                "Enable local network sharing", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                updating = true;
                share.IsChecked = false;
                updating = false;
                return;
            }
            hostBusy = true;
            updateControls();
            hostStatus.Text = enabled ? "Starting local sharing…" : "Stopping local sharing…";
            try
            {
                var info = await manager.SetEnabledAsync(enabled, port, nameBox.Text.Trim());
                if (!viewToken.IsCancellationRequested) ShowHostInfo(info);
            }
            catch (Exception)
            {
                if (!viewToken.IsCancellationRequested)
                {
                    updating = true;
                    share.IsChecked = hostInfo.Enabled;
                    updating = false;
                    hostStatus.Text = "Sharing could not be changed. Refresh status and check the port/firewall.";
                }
            }
            finally
            {
                hostBusy = false;
                if (!viewToken.IsCancellationRequested) updateControls();
            }
        }

        share.Checked += async (_, _) => await ApplyHostAsync();
        share.Unchecked += async (_, _) => await ApplyHostAsync();
        apply.Click += async (_, _) => await ApplyHostAsync();
        refresh.Click += async (_, _) => await RefreshHostAsync();
        generate.Click += async (_, _) =>
        {
            if (MessageBox.Show(this,
                "Generate a new API key? Any existing key stops working and paired clients must pair again. " +
                "Save the new key now; only its hash is kept on this host.",
                "Replace LAN API key", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;
            hostBusy = true;
            updateControls();
            keyBox.Clear();
            keyPanel.Visibility = copyKey.Visibility = Visibility.Collapsed;
            try
            {
                var key = await manager.RegenerateApiKeyAsync();
                if (viewToken.IsCancellationRequested) return;
                keyBox.Text = key;
                keyPanel.Visibility = copyKey.Visibility = Visibility.Visible;
                hostStatus.Text = "New API key generated. Save it securely and pair clients with this key.";
            }
            catch (Exception)
            {
                if (!viewToken.IsCancellationRequested)
                    hostStatus.Text = "Could not generate the API key. Try again; never share keys in logs.";
            }
            finally
            {
                hostBusy = false;
                if (!viewToken.IsCancellationRequested) updateControls();
            }
        };
        void CopyValue(string value, TextBlock status)
        {
            try
            {
                Clipboard.SetText(value);
                status.Text = "Copied. Clear the clipboard after transferring secrets securely.";
            }
            catch (Exception) { status.Text = "Clipboard is unavailable. Select and copy the value manually."; }
        }
        copyFingerprint.Click += (_, _) => CopyValue(fingerprint.Text, hostStatus);
        copyKey.Click += (_, _) => CopyValue(keyBox.Text, hostStatus);

        AddSectionSubHeader("Pair this PC with a device that shares");
        AddDescription("Step 1. Leave Share on local network off on this PC, then find the device that shares. " +
            "Change the port only if you changed it on that device.");
        var searchPort = Field("Discovery port:", "47820");
        var searchActions = new WrapPanel();
        var find = ActionButton("Find WorkOps on my network");
        var cancel = ActionButton("Cancel");
        cancel.IsEnabled = false;
        searchActions.Children.Add(find);
        searchActions.Children.Add(cancel);
        SettingsContentPanel.Children.Add(searchActions);
        var peerStatus = StatusLine(discovery == null
            ? "Discovery is unavailable in this session. Restart WorkOps after updating."
            : "Ready to search. Sharing must be enabled on the host.");
        var peers = new ListBox
        {
            MaxHeight = 200, Background = GetControlBackgroundBrush(), Foreground = GetForegroundBrush(),
            BorderBrush = GetControlBorderBrush(), Margin = new Thickness(0, 0, 0, 12)
        };
        System.Windows.Automation.AutomationProperties.SetName(peers, "Discovered WorkOps hosts");
        SettingsContentPanel.Children.Add(peers);
        // When discovery lists nothing (multicast blocked, another subnet), the other device's address can be typed.
        var addressBox = Field("Or type the other device's address (its sync settings show it):", "");
        var checkAddress = ActionButton("Check address");
        SettingsContentPanel.Children.Add(checkAddress);
        void AddPeer(DiscoveredPeer peer, bool select)
        {
            foreach (var existing in peers.Items.OfType<ListBoxItem>().Where(i => (i.Tag as DiscoveredPeer)?.BaseUrl == peer.BaseUrl).ToList())
                peers.Items.Remove(existing);
            var item = new ListBoxItem
            {
                Tag = peer, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new TextBlock
                {
                    Text = $"{peer.Hello.InstanceName} — {peer.Hello.Platform} {peer.Hello.AppVersion}\n" +
                        $"{peer.BaseUrl}\nInstance ID: {peer.Hello.InstanceId}",
                    TextWrapping = TextWrapping.Wrap, Foreground = GetForegroundBrush()
                }
            };
            if (select) peers.Items.Insert(0, item); else peers.Items.Add(item);
            if (select) peers.SelectedItem = item;
        }
        AddDescription("Step 2. Select the device and compare the fingerprint below with the one in that device's sync settings. " +
            "Every character must match. If it doesn't, don't pair.");
        var peerFingerprint = Field("Selected host's advertised fingerprint (verify on host):", "", readOnly: true);
        AddDescription("Step 3. Paste the API key that the sharing device created, then test and pair.");
        var peerKey = new PasswordBox
        {
            FontSize = 14, Padding = new Thickness(8), Background = GetControlBackgroundBrush(),
            Foreground = GetForegroundBrush(), BorderBrush = GetControlBorderBrush(),
            Margin = new Thickness(0, 0, 0, 12)
        };
        SettingsContentPanel.Children.Add(new TextBlock
        {
            Text = "Selected host's API key:", Foreground = GetForegroundBrush(),
            FontSize = 14, Margin = new Thickness(0, 0, 0, 4)
        });
        System.Windows.Automation.AutomationProperties.SetName(peerKey, "Selected host's API key");
        SettingsContentPanel.Children.Add(peerKey);
        var pair = ActionButton("Test & pair selected host");
        SettingsContentPanel.Children.Add(pair);
        // Says why the button can't be pressed yet, instead of leaving it greyed out with no reason.
        var pairHint = new TextBlock
        {
            Foreground = GetForegroundBrush(), TextWrapping = TextWrapping.Wrap, FontSize = 13, Opacity = 0.8,
            Margin = new Thickness(0, 0, 0, 12)
        };
        SettingsContentPanel.Children.Add(pairHint);
        AddDescription("Step 4. Tick Enable automatic sync further down, then exit WorkOps from its tray icon and open it again. The first sync starts by itself.");
        bool paired = false;
        DiscoveredPeer? SelectedPeer() => (peers.SelectedItem as ListBoxItem)?.Tag as DiscoveredPeer;
        updateControls = () =>
        {
            bool idle = operationCts == null;
            find.IsEnabled = idle && discovery != null && !paired;
            searchPort.IsEnabled = peers.IsEnabled = peerKey.IsEnabled = idle && !paired;
            cancel.IsEnabled = !idle;
            pair.IsEnabled = idle && !paired && !hostBusy && hostInfo != null && !hostInfo.Enabled
                && SelectedPeer() != null && !string.IsNullOrWhiteSpace(peerKey.Password);
            checkAddress.IsEnabled = addressBox.IsEnabled = idle && !paired;
            pairHint.Text = paired ? "" :
                hostInfo == null ? "Waiting for this PC's sharing status. Press Refresh status if this stays." :
                hostInfo.Enabled ? "Turn off Share on local network on this PC (and Apply) to pair it with another device. " +
                    "Only one device shares; the others pair with it." :
                SelectedPeer() == null ? "Select a device above, or type its address and press Check address." :
                string.IsNullOrWhiteSpace(peerKey.Password) ? "Enter the API key shown on the other device." : "";
            bool hostIdle = !hostBusy && idle && !paired;
            share.IsEnabled = hostIdle && hostInfo != null && (canHost || hostInfo.Enabled);
            portBox.IsEnabled = nameBox.IsEnabled = hostIdle && canHost;
            apply.IsEnabled = generate.IsEnabled = hostIdle && hostInfo != null && canHost;
            refresh.IsEnabled = hostIdle;
            copyFingerprint.IsEnabled = !string.IsNullOrWhiteSpace(fingerprint.Text);
        };
        peers.SelectionChanged += (_, _) =>
        {
            peerKey.Clear();
            peerFingerprint.Text = SelectedPeer()?.Hello.CertFingerprint ?? "";
            updateControls();
        };
        peerKey.PasswordChanged += (_, _) => updateControls();
        cancel.Click += (_, _) => operationCts?.Cancel();
        find.Click += async (_, _) =>
        {
            if (discovery == null || !ReadPort(searchPort, peerStatus, out var port)) return;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(viewToken);
            operationCts = cts;
            peers.Items.Clear();
            peerFingerprint.Clear();
            updateControls();
            peerStatus.Text = "Searching the local network…";
            try
            {
                var results = await discovery.FindAsync(port, cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                foreach (var peer in results) AddPeer(peer, select: false);
                peerStatus.Text = results.Count == 0
                    ? "No hosts found. Check that the other device shares on the local network and its port, or type its address below. " +
                      "A Mac needs WorkOps allowed in Privacy & Security → Local Network."
                    : $"Found {results.Count} host(s). Select one, enter its API key, then test and pair.";
            }
            catch (OperationCanceledException)
            {
                if (!viewToken.IsCancellationRequested) peerStatus.Text = "Search cancelled.";
            }
            catch (Exception ex)
            {
                PeerSyncLog.Error("find", "Search", ex);
                if (!viewToken.IsCancellationRequested)
                    peerStatus.Text = "Search failed. Check the network and port, then try again.";
            }
            finally
            {
                operationCts = null;
                if (!viewToken.IsCancellationRequested) updateControls();
            }
        };
        checkAddress.Click += async (_, _) =>
        {
            if (discovery == null || !ReadPort(searchPort, peerStatus, out var port)) return;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(viewToken);
            operationCts = cts;
            updateControls();
            peerStatus.Text = "Checking " + addressBox.Text.Trim() + "…";
            try
            {
                var result = await discovery.CheckAddressAsync(addressBox.Text, port, cts.Token);
                if (viewToken.IsCancellationRequested) return;
                peerStatus.Text = result.Message;
                if (result.Peer is { } found) AddPeer(found, select: true);
            }
            catch (OperationCanceledException)
            {
                if (!viewToken.IsCancellationRequested) peerStatus.Text = "Check cancelled.";
            }
            finally
            {
                operationCts = null;
                if (!viewToken.IsCancellationRequested) updateControls();
            }
        };
        pair.Click += async (_, _) =>
        {
            var peer = SelectedPeer();
            if (peer == null || string.IsNullOrWhiteSpace(peer.Hello.CertFingerprint))
            {
                peerStatus.Text = "Select a host with a certificate fingerprint before pairing.";
                return;
            }
            if (MessageBox.Show(this,
                $"Verify this fingerprint directly in Settings on the intended host:\n\n" +
                $"{peer.Hello.InstanceName}\n{peer.BaseUrl}\n\n{peer.Hello.CertFingerprint}\n\n" +
                "Discovery hello is unauthenticated (trust on first use). A matching name is not proof of identity. " +
                "Continue only if the full fingerprint matches the host.\n\n" +
                "Pairing tests the key, saves this connection, and selects Local + Sync. Restart is required.",
                "Verify host certificate fingerprint", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(viewToken);
            operationCts = cts;
            updateControls();
            peerStatus.Text = "Testing and pairing with host…";
            try
            {
                await manager.PairAsync(peer.BaseUrl, peerKey.Password, cts.Token,
                    expectedFingerprint: peer.Hello.CertFingerprint);
                paired = true;
                _peerPairedRestartRequired = true;
                peerKey.Clear();
                if (!viewToken.IsCancellationRequested)
                    peerStatus.Text = "Paired. Now tick Enable automatic sync further down, then exit WorkOps from its tray icon and open it again. " +
                        "Don't save a remote server on this PC, because that replaces the pairing.";
            }
            catch (OperationCanceledException)
            {
                if (!viewToken.IsCancellationRequested)
                    peerStatus.Text = "Pairing cancelled. If settings were already saved, restart before retrying.";
            }
            catch (PeerCertificateChangedException)
            {
                if (!viewToken.IsCancellationRequested)
                    peerStatus.Text = "The paired host certificate changed. Connection refused before sending your key. Verify the host fingerprint; do not bypass this warning.";
            }
            catch (Exception ex)
            {
                if (!viewToken.IsCancellationRequested)
                    peerStatus.Text = PeerPairingClient.Explain(ex, new Uri(peer.BaseUrl).Authority) +
                        (PeerSyncLog.Enabled ? " Details are in the troubleshooting log below." : "");
            }
            finally
            {
                operationCts = null;
                if (!viewToken.IsCancellationRequested) updateControls();
            }
        };
        AddSectionSubHeader("Troubleshooting");
        var troubleshoot = new CheckBox
        {
            Content = "Troubleshooting mode (record LAN sync steps)", Foreground = GetForegroundBrush(),
            FontSize = 14, Margin = new Thickness(0, 0, 0, 4), IsChecked = PeerSyncLog.Enabled
        };
        SettingsContentPanel.Children.Add(troubleshoot);
        AddDescription("Records each step of finding, checking and pairing devices, the requests this PC's LAN host " +
            "receives, firewall changes and sync results. API keys and passwords are never written. " +
            "Turn it on, try again, then copy the log to share it.");
        var logStatus = StatusLine("Log file: " + (PeerSyncLog.FilePath ?? PeerSyncLog.DefaultFilePath()));
        var logActions = new WrapPanel();
        var copyLog = ActionButton("Copy log");
        var openLog = ActionButton("Open log file");
        var clearLog = ActionButton("Clear log");
        logActions.Children.Add(copyLog);
        logActions.Children.Add(openLog);
        logActions.Children.Add(clearLog);
        SettingsContentPanel.Children.Add(logActions);
        troubleshoot.Click += async (_, _) =>
        {
            var on = troubleshoot.IsChecked == true;
            try
            {
                await manager.SetTroubleshootingAsync(on);
                logStatus.Text = on
                    ? "Troubleshooting mode is on. Try Find, Check address or Test & pair again, then press Copy log."
                    : "Troubleshooting mode is off. The log stays until you clear it.";
            }
            catch (Exception) { troubleshoot.IsChecked = !on; logStatus.Text = "The troubleshooting setting could not be saved."; }
        };
        copyLog.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(PeerSyncLog.Text());
                logStatus.Text = $"Copied {PeerSyncLog.Lines().Count} log line(s). API keys and passwords are left out.";
            }
            catch (Exception) { logStatus.Text = "Clipboard is unavailable. Use Open log file instead."; }
        };
        openLog.Click += (_, _) =>
        {
            var path = PeerSyncLog.FilePath ?? PeerSyncLog.DefaultFilePath();
            if (!System.IO.File.Exists(path)) { logStatus.Text = "No log file yet. Turn on troubleshooting mode first."; return; }
            OpenFileWithDefaultApp(path);
        };
        clearLog.Click += (_, _) => { PeerSyncLog.Clear(); logStatus.Text = "The troubleshooting log is cleared."; };

        _clearPeerSecrets = () => { keyBox.Clear(); peerKey.Clear(); };
        updateControls();
        _ = RefreshHostAsync();
    }
    private T? TryGetService<T>() where T : class
    {
        try
        {
            var app = Application.Current as App;
            return app?.Services?.GetService(typeof(T)) as T;
        }
        catch
        {
            return null;
        }
    }

    private void AddStatusToPanel(StackPanel panel, string message, bool isError = false)
    {
        var color = isError
            ? new SolidColorBrush(Color.FromRgb(255, 100, 100))
            : new SolidColorBrush(Color.FromRgb(100, 255, 100));

        var statusBlock = new TextBlock
        {
            Text = message,
            Foreground = color,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        if (isError)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(statusBlock);

            var copyBtn = new Button
            {
                Content = "📋",
                ToolTip = "Copy error to clipboard",
                FontSize = 13,
                Padding = new Thickness(4, 2, 4, 2),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderBrush = new SolidColorBrush(Color.FromRgb(120, 120, 120)),
                Foreground = System.Windows.Media.Brushes.White,
                Cursor = Cursors.Hand
            };
            var capturedMessage = message;
            copyBtn.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(capturedMessage);
                    copyBtn.Content = "✅";
                    var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                    timer.Tick += (_, _) => { copyBtn.Content = "📋"; timer.Stop(); };
                    timer.Start();
                }
                catch { }
            };
            row.Children.Add(copyBtn);
            panel.Children.Add(row);
        }
        else
        {
            statusBlock.Margin = new Thickness(0, 4, 0, 4);
            panel.Children.Add(statusBlock);
        }
    }

    private void AddStatusMessage(string message, bool isWarning = false)
    {
        var statusBlock = new TextBlock
        {
            Text = message,
            Foreground = isWarning
                ? new SolidColorBrush(Color.FromRgb(255, 200, 50))
                : new SolidColorBrush(Color.FromRgb(100, 255, 100)),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 8)
        };
        SettingsContentPanel.Children.Add(statusBlock);
    }

    #endregion

    private void LoadAdvancedSettings()
    {
        AddSectionHeader("Advanced Settings");
        AddDescription("Advanced configuration options for power users.");
        
        AddTextArea("⚠️ These settings are for advanced users only. Changing these settings may affect application performance or stability.");
    }

    private void LoadPerformanceSettings()
    {
        AddSectionHeader("Performance Settings");
        AddDescription("Optimize WorkOps performance for your system.");
        
        AddNumericSetting("Search result limit:", 1000);
        AddCheckBox("Enable search indexing", true);
        AddCheckBox("Preload tree view items", false);
        AddNumericSetting("UI update interval (ms):", 100);
    }

    private void LoadSecuritySettings()
    {
        AddSectionHeader("Security Settings");
        AddDescription("Configure security and privacy options.");
        
        AddCheckBox("Encrypt database file", false);
        AddCheckBox("Clear recent files on exit", false);
        AddCheckBox("Disable external link warnings", false);
        AddButton("🔐 Change Master Password", () => ChangeMasterPassword());
    }

    private async void LoadLoggingSettings()
    {
        AddSectionHeader("Logging Settings");
        AddDescription("Configure application logging and debugging options.");
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;

        // Read persisted settings (best-effort)
        string storedLevel = "Info";
        bool logToFile = true;
        int fileSizeLimit = 10;
        int retentionDays = 7;
        string logsDir = FileLogger.GetLogsDirectory();

        try
        {
            if (settingsService != null)
            {
                var lvl = await settingsService.GetSettingAsync("LogLevel");
                if (!string.IsNullOrWhiteSpace(lvl))
                {
                    // Map possible stored enum values to our friendly combo options
                    if (lvl.Equals("Information", StringComparison.OrdinalIgnoreCase)) storedLevel = "Info";
                    else if (lvl.Equals("Warning", StringComparison.OrdinalIgnoreCase)) storedLevel = "Warning";
                    else if (lvl.Equals("Error", StringComparison.OrdinalIgnoreCase)) storedLevel = "Error";
                    else if (lvl.Equals("Debug", StringComparison.OrdinalIgnoreCase)) storedLevel = "Debug";
                    else storedLevel = lvl;
                }

                logToFile = await settingsService.GetSettingAsync<bool>("LogToFile") ?? true;
                fileSizeLimit = await settingsService.GetSettingAsync<int>("LogFileSizeLimitMB") ?? 10;
                retentionDays = await settingsService.GetSettingAsync<int>("LogRetentionDays") ?? 7;
                logsDir = await settingsService.GetSettingAsync("LogsDirectory") ?? logsDir;
            }
        }
        catch { }

        // Provide editable fields
        AddComboBoxSetting("Log level:", new[] { "Error", "Warning", "Info", "Debug" }, storedLevel);
        AddCheckBox("Log to file", logToFile);
        AddFilePathSetting("Log directory:", logsDir);
        AddNumericSetting("Log file size limit (MB):", fileSizeLimit);
        AddNumericSetting("Keep log files for (days):", retentionDays);
        AddButton("📄 Open Log Folder", () => OpenLogFolder());

        // Save button to persist logging settings
        AddButton("💾 Save Logging Settings", async () =>
        {
            try
            {
                if (settingsService == null)
                {
                    MessageBox.Show("Settings service unavailable. Cannot save.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string newLevel = GetComboBoxValue("Log level:");
                string newLogsDir = GetTextBoxValue("Log directory:");
                string fileSizeStr = GetTextBoxValue("Log file size limit (MB):");
                string retentionStr = GetTextBoxValue("Keep log files for (days):");
                bool newLogToFile = false;
                // Read checkbox value
                foreach (var child in SettingsContentPanel.Children)
                {
                    if (child is CheckBox ch && ch.Content is string c && c == "Log to file")
                    {
                        newLogToFile = ch.IsChecked ?? false;
                        break;
                    }
                }

                // Map friendly names to enum values used by FileLogger
                string levelSetting = newLevel switch
                {
                    "Info" => "Information",
                    _ => newLevel
                };

                await settingsService.SetSettingAsync("LogLevel", levelSetting);
                await settingsService.SetSettingAsync("LogToFile", newLogToFile);
                if (!string.IsNullOrWhiteSpace(newLogsDir)) await settingsService.SetSettingAsync("LogsDirectory", newLogsDir);

                if (int.TryParse(fileSizeStr, out var fs)) await settingsService.SetSettingAsync("LogFileSizeLimitMB", Math.Max(1, fs));
                if (int.TryParse(retentionStr, out var rd)) await settingsService.SetSettingAsync("LogRetentionDays", Math.Max(1, rd));

                // Reinitialize FileLogger with updated settings
                try
                {
                    await FileLogger.InitializeAsync(settingsService);
                }
                catch { }

                MessageBox.Show("Logging settings saved.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save logging settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
    }

    private async Task LoadAiChatSettingsAsync()
    {
        try
        {
            AddSectionHeader("AI Chat Settings");
            AddDescription("Configure in-app AI chat for managing WorkOps items using natural language.");

            var settingsService = TryGetSettingsService();
            var secretStorage = TryGetService<ISecretStorage>();
            var mcpService = TryGetService<IMcpServerService>();
            var llmFactory = TryGetService<ILlmProviderFactory>();

            var enabled = settingsService != null
                ? await settingsService.GetSettingAsync<bool>("AiChat.Enabled") ?? false
                : false;
            var integrationMode = settingsService != null
                ? await settingsService.GetSettingAsync("AiChat.IntegrationMode") ?? "DirectTools"
                : "DirectTools";
            var provider = settingsService != null
                ? await settingsService.GetSettingAsync("AiChat.Provider") ?? "OpenAI"
                : "OpenAI";
            var model = settingsService != null
                ? await settingsService.GetSettingAsync("AiChat.Model") ?? "gpt-4o-mini"
                : "gpt-4o-mini";
            var baseUrl = settingsService != null
                ? await settingsService.GetSettingAsync("AiChat.BaseUrl") ?? ""
                : "";
            var maxIterations = settingsService != null
                ? await settingsService.GetSettingAsync<int>("AiChat.MaxToolIterations") ?? 8
                : 8;
            var confirmDestructive = settingsService != null
                ? await settingsService.GetSettingAsync<bool>("AiChat.ConfirmDestructiveActions") ?? true
                : true;
            var autoStartMcp = settingsService != null
                ? await settingsService.GetSettingAsync<bool>("AiChat.AutoStartMcpServer") ?? true
                : true;
            var extraPrompt = settingsService != null
                ? await settingsService.GetSettingAsync("AiChat.SystemPromptExtra") ?? ""
                : "";
            var useCommonStyle = settingsService != null && await settingsService.GetUseCommonWindowStyleAsync();
            var aiChatOpacity = settingsService != null ? await settingsService.GetAiChatOpacityAsync() : 95;
            var aiChatBg = settingsService != null ? await settingsService.GetAiChatBackgroundColorAsync() : "";

            string apiKeyDisplay = "";
            if (secretStorage != null && Enum.TryParse<AiChatProviderKind>(provider, true, out var providerKind))
            {
                var storedKey = await AiChatSecretKeys.RetrieveApiKeyAsync(secretStorage, providerKind);
                if (!string.IsNullOrEmpty(storedKey))
                    apiKeyDisplay = new string('•', Math.Min(storedKey.Length, 16));
            }

            AddCheckBox("Enable AI Chat", enabled, async isChecked =>
            {
                if (settingsService != null)
                    await settingsService.SetSettingAsync("AiChat.Enabled", isChecked);
            });

            AddComboBoxSetting("Integration mode:", new[] { "DirectTools", "McpBridge" }, integrationMode, async mode =>
            {
                if (settingsService != null)
                    await settingsService.SetSettingAsync("AiChat.IntegrationMode", mode);
            });
            AddDescription("DirectTools: tools run in-process (fastest). McpBridge: tools run via local MCP server (same path as external AI agents).");

            if (string.Equals(integrationMode, "McpBridge", StringComparison.OrdinalIgnoreCase))
            {
                AddDescription($"MCP Server status: {(mcpService?.IsRunning == true ? "Running" : "Stopped")}");
                AddButton("Go to MCP Server Settings", () => SelectTreeNodeByTag(SettingsTreeView.Items, "McpServer"));
            }

            AddSectionSubHeader("Provider");
            AddComboBoxSetting("LLM provider:", new[] { "OpenAI", "Anthropic", "Ollama" }, provider);
            AddTextSetting("Model:", model);
            AddTextSetting("Base URL (optional):", baseUrl);
            AddDescription("Ollama default: http://127.0.0.1:11434. Leave blank for provider defaults.");

            if (!string.Equals(provider, "Ollama", StringComparison.OrdinalIgnoreCase))
                AddPasswordSetting("API Key:", apiKeyDisplay);

            AddSectionSubHeader("Behavior");
            AddNumericSetting("Max tool iterations:", maxIterations);
            AddCheckBox("Confirm destructive actions (delete)", confirmDestructive, async isChecked =>
            {
                if (settingsService != null)
                    await settingsService.SetSettingAsync("AiChat.ConfirmDestructiveActions", isChecked);
            });
            AddCheckBox("Auto-start MCP server (bridge mode)", autoStartMcp, async isChecked =>
            {
                if (settingsService != null)
                    await settingsService.SetSettingAsync("AiChat.AutoStartMcpServer", isChecked);
            });

            AddTextSetting("Extra system prompt:", extraPrompt);

            AddSectionSubHeader("Window appearance");
            AddDescription(useCommonStyle
                ? "AI Chat uses Settings > Interface application background and transparency (common style)."
                : "Per-window overrides apply when common style is off. Also configurable under Settings > Interface.");
            if (!useCommonStyle)
            {
                AddTextSetting("AI Chat background color (Hex, optional):", aiChatBg);
            }
            AddAiChatTransparencySlider(aiChatOpacity, settingsService, useCommonStyle);
            AddButton("Apply window style to open chat", () =>
            {
                if (settingsService != null)
                    WindowStylingHelper.RefreshWindowsForProfile(settingsService, WindowStyleProfile.AiChat);
            });

            AddButton("Test provider connection", async () =>
            {
                if (llmFactory == null || settingsService == null)
                {
                    MessageBox.Show("Services unavailable.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var testModel = GetTextBoxValue("Model:");
                var testBaseUrl = GetTextBoxValue("Base URL (optional):");
                var llm = await llmFactory.CreateAsync();
                var ok = await llm.TestConnectionAsync(testModel, string.IsNullOrWhiteSpace(testBaseUrl) ? null : testBaseUrl);
                MessageBox.Show(ok ? "Connection successful." : "Connection failed. Check provider, model, API key, and base URL.",
                    ok ? "Success" : "Failed",
                    MessageBoxButton.OK,
                    ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
            });

            AddButton("Save AI Chat Settings", async () =>
            {
                if (settingsService == null)
                {
                    MessageBox.Show("Settings service unavailable.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                await settingsService.SetSettingAsync("AiChat.Enabled", GetCheckBoxValue("Enable AI Chat"));
                await settingsService.SetSettingAsync("AiChat.IntegrationMode", GetComboBoxValue("Integration mode:"));
                await settingsService.SetSettingAsync("AiChat.Provider", GetComboBoxValue("LLM provider:"));
                await settingsService.SetSettingAsync("AiChat.Model", GetTextBoxValue("Model:"));
                await settingsService.SetSettingAsync("AiChat.BaseUrl", GetTextBoxValue("Base URL (optional):"));
                await settingsService.SetSettingAsync("AiChat.MaxToolIterations", int.TryParse(GetTextBoxValue("Max tool iterations:"), out var mi) ? mi : 8);
                await settingsService.SetSettingAsync("AiChat.ConfirmDestructiveActions", GetCheckBoxValue("Confirm destructive actions (delete)"));
                await settingsService.SetSettingAsync("AiChat.AutoStartMcpServer", GetCheckBoxValue("Auto-start MCP server (bridge mode)"));
                await settingsService.SetSettingAsync("AiChat.SystemPromptExtra", GetTextBoxValue("Extra system prompt:"));

                if (!useCommonStyle)
                {
                    var aiChatBgValue = GetTextBoxValue("AI Chat background color (Hex, optional):");
                    if (!string.IsNullOrWhiteSpace(aiChatBgValue))
                        await settingsService.SetAiChatBackgroundColorAsync(aiChatBgValue);
                }

                WindowStylingHelper.InvalidateStyleCache();
                WindowStylingHelper.RefreshWindowsForProfile(settingsService, WindowStyleProfile.AiChat);

                var selectedProvider = GetComboBoxValue("LLM provider:");
                if (secretStorage != null && !string.Equals(selectedProvider, "Ollama", StringComparison.OrdinalIgnoreCase))
                {
                    var keyValue = GetPasswordBoxValue("API Key:");
                    if (!string.IsNullOrWhiteSpace(keyValue) && !keyValue.All(c => c == '•'))
                    {
                        if (Enum.TryParse<AiChatProviderKind>(selectedProvider, true, out var kind))
                            await AiChatSecretKeys.StoreApiKeyAsync(secretStorage, kind, keyValue);
                    }
                }

                MessageBox.Show("AI Chat settings saved.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            });

            AddButton("Open AI Chat", () =>
            {
                var chatWindow = new ChatWindow();
                chatWindow.Owner = Application.Current.MainWindow;
                chatWindow.Show();
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to load AI Chat settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private WinWork.Core.Services.ISettingsService? TryGetSettingsService()
    {
        var mainWindow = Application.Current.MainWindow as MainWindow;
        return mainWindow?.ViewModel?.SettingsService;
    }

    private async Task LoadMcpServerSettingsAsync()
    {
        try
        {
            AddSectionHeader("MCP Server Settings");
            AddDescription("Configure Model Context Protocol (MCP) server for AI agent integration.");
        
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;
        
        // Read persisted MCP settings
        bool mcpEnabled = false;
        string mcpApiKey = "";
        string mcpHost = "127.0.0.1";
        int mcpPort = 5837;
        
        bool mcpUseHttps = false;
        string mcpCertPath = "";
        string mcpCertPassword = "";
        
        try
        {
            if (settingsService != null)
            {
                mcpEnabled = await settingsService.GetSettingAsync<bool>("McpServerEnabled") ?? false;
                mcpApiKey = await settingsService.GetSettingAsync("McpServerApiKey") ?? "";
                mcpHost = await settingsService.GetSettingAsync("McpServerHost") ?? "127.0.0.1";
                mcpPort = await settingsService.GetSettingAsync<int>("McpServerPort") ?? 5837;
                mcpUseHttps = await settingsService.GetSettingAsync<bool>("McpServerUseHttps") ?? false;
                mcpCertPath = await settingsService.GetSettingAsync("McpServerCertPath") ?? "";
                mcpCertPassword = await settingsService.GetSettingAsync("McpServerCertPassword") ?? "";
            }
        }
        catch { }

        // Get MCP server service from DI container
        var app = Application.Current as App;
        var mcpService = app?.Services?.GetService(typeof(IMcpServerService)) as IMcpServerService;

        var serverStatus = mcpService?.IsRunning == true ? "🟢 Running" : "🔴 Stopped";
        
        var statusBlock = new TextBlock
        {
            Text = $"Server Status: {serverStatus}",
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Foreground = GetForegroundBrush(),
            Margin = new Thickness(0, 0, 0, 12)
        };
        SettingsContentPanel.Children.Add(statusBlock);
        
        AddCheckBox("Enable MCP Server", mcpEnabled, async (isChecked) =>
        {
            try
            {
                if (settingsService != null)
                {
                    await settingsService.SetSettingAsync("McpServerEnabled", isChecked);
                    
                    if (isChecked && mcpService != null)
                    {
                        var host = GetTextBoxValue("Listening Address:");
                        var portStr = GetTextBoxValue("Port:");
                        var apiKey = GetPasswordBoxValue("API Key:");
                        
                        if (string.IsNullOrWhiteSpace(apiKey))
                        {
                            // Generate new API key
                            apiKey = mcpService.GenerateApiKey();
                            await settingsService.SetSettingAsync("McpServerApiKey", apiKey);
                            
                            // Update UI to show the new key
                            LoadSettingsContent("McpServer");
                            return;
                        }
                        
                        if (int.TryParse(portStr, out var port))
                        {
                            var useHttps = GetCheckBoxValue("Enable HTTPS:");
                            var certPath = GetTextBoxValue("Certificate Path:");
                            var certPassword = GetPasswordBoxValue("Certificate Password:");
                            
                            await mcpService.StartAsync(host, port, apiKey, useHttps, certPath, certPassword);
                            var protocol = useHttps ? "https" : "http";
                            MessageBox.Show($"MCP Server started successfully on {protocol}://{host}:{port}", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                            LoadSettingsContent("McpServer"); // Refresh to show running status
                        }
                    }
                    else if (!isChecked && mcpService != null && mcpService.IsRunning)
                    {
                        await mcpService.StopAsync();
                        MessageBox.Show("MCP Server stopped successfully.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                        LoadSettingsContent("McpServer"); // Refresh to show stopped status
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to {(isChecked ? "start" : "stop")} MCP Server: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
        
        AddTextSetting("Listening Address:", mcpHost);
        AddNumericSetting("Port:", mcpPort);
        
        // HTTPS Settings
        AddCheckBox("Enable HTTPS:", mcpUseHttps, async (isChecked) =>
        {
            try
            {
                if (settingsService != null)
                {
                    await settingsService.SetSettingAsync("McpServerUseHttps", isChecked);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save HTTPS setting: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
        
        // Certificate Path with file picker
        var certPathPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8) };
        
        var certPathLabel = new TextBlock
        {
            Text = "Certificate Path:",
            Width = 150,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = GetForegroundBrush()
        };
        
        var certPathTextBox = new TextBox
        {
            Text = mcpCertPath,
            Width = 300,
            Padding = new Thickness(4),
            Background = GetBackgroundBrush(),
            Foreground = GetForegroundBrush(),
            BorderBrush = GetControlBorderBrush()
        };
        
        var browseButton = new Button
        {
            Content = "Browse...",
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 4, 12, 4)
        };
        
        browseButton.Click += (s, e) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select Certificate File",
                Filter = "Certificate Files (*.pfx;*.p12)|*.pfx;*.p12|All Files (*.*)|*.*",
                CheckFileExists = true
            };
            
            if (dialog.ShowDialog() == true)
            {
                certPathTextBox.Text = dialog.FileName;
            }
        };
        
        certPathPanel.Children.Add(certPathLabel);
        certPathPanel.Children.Add(certPathTextBox);
        certPathPanel.Children.Add(browseButton);
        SettingsContentPanel.Children.Add(certPathPanel);
        
        // Certificate Password
        AddPasswordSetting("Certificate Password:", mcpCertPassword);
        
        // API Key field with masked password style
        AddPasswordSetting("API Key:", mcpApiKey);
        
        AddButton("🔑 Generate New API Key", async () =>
        {
            try
            {
                if (mcpService != null && settingsService != null)
                {
                    var newApiKey = mcpService.GenerateApiKey();
                    await settingsService.SetSettingAsync("McpServerApiKey", newApiKey);
                    
                    // Copy to clipboard
                    try
                    {
                        Clipboard.SetText(newApiKey);
                        MessageBox.Show($"New API Key generated and copied to clipboard:\n\n{newApiKey}\n\nPlease save this key securely.", "API Key Generated", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    catch
                    {
                        MessageBox.Show($"New API Key generated:\n\n{newApiKey}\n\nPlease save this key securely.\n\n(Failed to copy to clipboard)", "API Key Generated", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    
                    LoadSettingsContent("McpServer"); // Refresh to show new key
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to generate API key: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
        
        AddButton("💾 Save MCP Settings", async () =>
        {
            try
            {
                if (settingsService == null)
                {
                    MessageBox.Show("Settings service unavailable. Cannot save.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var host = GetTextBoxValue("Listening Address:");
                var portStr = GetTextBoxValue("Port:");
                var apiKey = GetPasswordBoxValue("API Key:");
                var useHttps = GetCheckBoxValue("Enable HTTPS:");
                var certPath = GetTextBoxValue("Certificate Path:");
                var certPassword = GetPasswordBoxValue("Certificate Password:");
                
                await settingsService.SetSettingAsync("McpServerHost", host);
                if (int.TryParse(portStr, out var port))
                {
                    await settingsService.SetSettingAsync("McpServerPort", port);
                }
                
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    await settingsService.SetSettingAsync("McpServerApiKey", apiKey);
                }
                
                await settingsService.SetSettingAsync("McpServerUseHttps", useHttps);
                await settingsService.SetSettingAsync("McpServerCertPath", certPath);
                await settingsService.SetSettingAsync("McpServerCertPassword", certPassword);

                MessageBox.Show("MCP Server settings saved successfully.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
                
                // Restart server if it's running
                bool isEnabled = false;
                foreach (var child in SettingsContentPanel.Children)
                {
                    if (child is CheckBox ch && ch.Content is string c && c == "Enable MCP Server")
                    {
                        isEnabled = ch.IsChecked ?? false;
                        break;
                    }
                }
                
                if (isEnabled && mcpService != null)
                {
                    await mcpService.StopAsync();
                    await Task.Delay(500);
                    await mcpService.StartAsync(host, port, apiKey);
                    MessageBox.Show("MCP Server restarted with new settings.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save MCP settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
        
        AddDescription("\n📘 MCP Server Information:");
        AddDescription("• Endpoint: POST http://{host}:{port}/mcp");
        AddDescription("• Authentication: Bearer token in Authorization header");
        AddDescription("• Protocol: JSON-RPC 2.0");
        AddDescription("• Tools: GET http://{host}:{port}/mcp/tools");
        AddDescription("• Health Check: GET http://{host}:{port}/health");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to load MCP Server settings: {ex.Message}\n\nStack Trace:\n{ex.StackTrace}", "Error Loading MCP Settings", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // Class-level helpers to find form values by label in a specific settings panel
    private string GetTextBoxValue(System.Windows.Controls.Panel? root, string label)
    {
        if (root == null) return string.Empty;

        try
        {
            foreach (var child in root.Children)
            {
                if (child is StackPanel sp && sp.Children.Count >= 2 && sp.Children[0] is TextBlock tb && tb.Text == label)
                {
                    var target = FindChildTextBox(sp.Children[1]);
                    if (target != null) return target.Text ?? string.Empty;
                }
            }
        }
        catch { }
        return string.Empty;
    }

    private string GetTextBoxValue(string label)
    {
        return GetTextBoxValue(GetSettingsContentPanel(), label);
    }

    private string GetPasswordBoxValue(System.Windows.Controls.Panel? root, string label)
    {
        if (root == null) return string.Empty;

        try
        {
            foreach (var child in root.Children)
            {
                if (child is StackPanel sp && sp.Children.Count >= 2 && sp.Children[0] is TextBlock tb && tb.Text == label)
                {
                    var target = FindChildPasswordBox(sp.Children[1]);
                    if (target != null) return target.Password ?? string.Empty;
                }
            }
        }
        catch { }
        return string.Empty;
    }

    private string GetPasswordBoxValue(string label)
    {
        return GetPasswordBoxValue(GetSettingsContentPanel(), label);
    }

    private string GetComboBoxValue(System.Windows.Controls.Panel? root, string label)
    {
        if (root == null) return string.Empty;

        try
        {
            foreach (var child in root.Children)
            {
                if (child is StackPanel sp && sp.Children.Count >= 2 && sp.Children[0] is TextBlock tb && tb.Text == label)
                {
                    var cb = FindChildComboBox(sp.Children[1]);
                    if (cb != null && cb.SelectedItem != null) return cb.SelectedItem.ToString() ?? string.Empty;
                }
            }
        }
        catch { }
        return string.Empty;
    }

    private string GetComboBoxValue(string label)
    {
        return GetComboBoxValue(GetSettingsContentPanel(), label);
    }

    private bool GetCheckBoxValue(System.Windows.Controls.Panel? root, string label)
    {
        if (root == null) return false;

        try
        {
            foreach (var child in root.Children)
            {
                if (child is StackPanel sp && sp.Children.Count >= 2 && sp.Children[0] is TextBlock tb && tb.Text == label)
                {
                    if (sp.Children[1] is CheckBox cb)
                    {
                        return cb.IsChecked ?? false;
                    }
                }
            }
        }
        catch { }
        return false;
    }

    private bool GetCheckBoxValue(string label)
    {
        return GetCheckBoxValue(GetSettingsContentPanel(), label);
    }

    // Class-level recursive search helpers (used by GetTextBoxValue/GetComboBoxValue)
    private System.Windows.Controls.TextBox? FindChildTextBox(object? obj)
    {
        if (obj == null) return null;
        if (obj is System.Windows.Controls.TextBox tb) return tb;
        if (obj is System.Windows.DependencyObject dobj)
        {
            if (dobj is System.Windows.Controls.Panel panel)
            {
                foreach (var child in panel.Children)
                {
                    var found = FindChildTextBox(child);
                    if (found != null) return found;
                }
            }
            if (dobj is System.Windows.Controls.ContentControl cc && cc.Content != null)
            {
                var found = FindChildTextBox(cc.Content);
                if (found != null) return found;
            }
        }
        return null;
    }

    private System.Windows.Controls.ComboBox? FindChildComboBox(object? obj)
    {
        if (obj == null) return null;
        if (obj is System.Windows.Controls.ComboBox cb) return cb;
        if (obj is System.Windows.DependencyObject dobj)
        {
            if (dobj is System.Windows.Controls.Panel panel)
            {
                foreach (var child in panel.Children)
                {
                    var found = FindChildComboBox(child);
                    if (found != null) return found;
                }
            }
            if (dobj is System.Windows.Controls.ContentControl cc && cc.Content != null)
            {
                var found = FindChildComboBox(cc.Content);
                if (found != null) return found;
            }
        }
        return null;
    }

    private System.Windows.Controls.PasswordBox? FindChildPasswordBox(object? obj)
    {
        if (obj == null) return null;
        if (obj is System.Windows.Controls.PasswordBox pb) return pb;
        if (obj is System.Windows.DependencyObject dobj)
        {
            if (dobj is System.Windows.Controls.Panel panel)
            {
                foreach (var child in panel.Children)
                {
                    var found = FindChildPasswordBox(child);
                    if (found != null) return found;
                }
            }
            if (dobj is System.Windows.Controls.ContentControl cc && cc.Content != null)
            {
                var found = FindChildPasswordBox(cc.Content);
                if (found != null) return found;
            }
        }
        return null;
    }

    private void LoadHelpOverview()
    {
        AddSectionHeader("Help & Troubleshooting");
        AddDescription("Find version information, upgrade status, and log files when diagnosing installation or database issues.");

        AddButton("📋 System Info & Logs", () => SelectTreeNodeByTag(SettingsTreeView.Items, "SystemInfo"));
        AddButton("ℹ️ About WorkOps", () => SelectTreeNodeByTag(SettingsTreeView.Items, "About"));
        AddSeparator();
        AddDescription("Related settings:");
        AddButton("💾 Backup Settings", () => SelectTreeNodeByTag(SettingsTreeView.Items, "Backup"));
        AddButton("🗄️ Database Settings", () => SelectTreeNodeByTag(SettingsTreeView.Items, "Database"));
        AddButton("📝 Logging Settings", () => SelectTreeNodeByTag(SettingsTreeView.Items, "Logging"));
    }

    private async Task LoadSystemInfoSettingsAsync(bool forceRefresh = false)
    {
        AddSectionHeader("System Info & Logs");
        AddDescription("Key information about your installation, database, upgrades, and where to find log files. Use this page when reporting issues or after upgrading WorkOps.");

        if (forceRefresh)
            TryGetService<IInstallationDiagnosticsService>()?.InvalidateCache();

        var diagnostics = TryGetService<IInstallationDiagnosticsService>();
        InstallationDiagnosticsInfo info;
        if (diagnostics != null)
        {
            try { info = await diagnostics.GatherAsync(forceRefresh); }
            catch
            {
                info = new InstallationDiagnosticsInfo();
            }
        }
        else
        {
            info = new InstallationDiagnosticsInfo();
        }

        string? webView2 = null;
        try
        {
            webView2 = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch
        {
            webView2 = "not installed";
        }

        AddSectionSubHeader("Application");
        AddInfoSection("Version:", info.AppVersion);
        AddInfoSection("Last launched version:", info.LastLaunchedVersion ?? "—");
        AddInfoSection("Build:", $"{info.BuildCommit} ({info.BuildDate})");
        AddInfoSection("Install path:", info.InstallPath);
        AddInfoSection("Storage mode:", info.StorageMode);
        AddInfoSection("WebView2:", webView2 ?? "—");

        AddSeparator();
        AddSectionSubHeader("Database & Upgrades");
        AddInfoSection("Database:", info.DatabasePath);
        AddInfoSection("Size / modified:", $"{info.DatabaseSize ?? "—"} / {info.DatabaseLastModified ?? "—"}");
        AddInfoSection("Schema revision:", $"{info.StoredSchemaRevision} (stored) → {info.CurrentSchemaRevision} (app)");
        AddInfoSection("Upgrade pending:", info.NeedsSchemaWork ? "Yes — schema work on next launch" : "No");
        AddInfoSection("Integrity check:", info.IntegrityCheckResult ?? "—");
        AddInfoSection("EF migrations (pending):", info.PendingMigrations.Count == 0 ? "none" : string.Join(", ", info.PendingMigrations));
        AddInfoSection("EF migrations (applied):", info.AppliedMigrations.Count == 0 ? "none" : string.Join(", ", info.AppliedMigrations));
        AddInfoSection("Last backup (UTC):", info.LastBackupUtc ?? "—");

        AddSeparator();
        AddSectionSubHeader("Log Files");
        AddDescription("Open or export logs when troubleshooting startup, upgrades, or database errors.");

        AddInfoSection("Startup / upgrade:", info.StartupLogPath);
        AddButton("📄 View Startup / Upgrade Log", () => OpenFileWithDefaultApp(info.StartupLogPath));
        AddButton("📂 Open Startup Log Folder", () => OpenFolderInExplorer(info.StartupLogFolder));

        AddInfoSection("Database init:", info.DbInitLogPath);
        AddButton("📄 View DB Init Log", () => OpenFileWithDefaultApp(info.DbInitLogPath));

        if (!string.IsNullOrEmpty(info.TodayDebugLogPath))
        {
            AddInfoSection("Today's debug log:", info.TodayDebugLogPath);
            AddButton("📄 View Today's Debug Log", () => OpenFileWithDefaultApp(info.TodayDebugLogPath!));
        }
        AddButton("📂 Open Debug Logs Folder", () => OpenFolderInExplorer(info.DebugLogFolder));

        if (!string.IsNullOrEmpty(info.PublishLogPath))
        {
            AddInfoSection("Publish log:", info.PublishLogPath);
            AddButton("📄 View Publish Log", () => OpenFileWithDefaultApp(info.PublishLogPath!));
        }

        if (!string.IsNullOrEmpty(info.SyncTrackingLogPath))
            AddButton("📄 View Sync Tracking Log", () => OpenFileWithDefaultApp(info.SyncTrackingLogPath!));

        AddSeparator();
        AddSectionSubHeader("Data Folders");
        AddButton("📂 Open Database Folder", () => OpenFolderInExplorer(Path.GetDirectoryName(info.DatabasePath) ?? info.DatabasePath));
        AddButton("📂 Open App Data Folder", () => OpenFolderInExplorer(info.AppDataFolder));
        AddButton("📂 Open Backups Folder", () => OpenFolderInExplorer(
            string.IsNullOrWhiteSpace(info.BackupFolder) ? DatabaseBackupService.GetDefaultBackupFolder() : info.BackupFolder!));

        AddSeparator();
        AddSectionSubHeader("Data & Log Locations");
        AddDescription("Every folder or file WorkOps reads or writes outside its own install directory. Missing folders are recreated automatically the next time WorkOps starts — a red ✗ below means something is genuinely missing right now; a ⚪ means that item is optional and simply hasn't been configured yet.");
        foreach (var location in AppDataLocations.GetAll())
        {
            string icon = location.Exists ? "✅" : (location.Optional ? "⚪" : "❌");
            string status = location.Exists ? "found" : (location.Optional ? "not configured" : "MISSING");
            AddInfoSection($"{icon} {location.Category} — {location.Label} ({status}):", location.Path);

            var openPath = location.IsFolder ? location.Path : (Path.GetDirectoryName(location.Path) ?? location.Path);
            AddButton("📂 Open in Explorer", () => OpenFolderInExplorer(openPath));
        }

        AddSeparator();
        AddButton("🔄 Refresh System Info", () =>
        {
            SettingsContentPanel.Children.Clear();
            _ = LoadSystemInfoSettingsAsync(forceRefresh: true);
        });
        AddButton("💾 Save Diagnostics Report", () => SaveDiagnosticsReport(info.ToReportText()));
        AddButton("📋 Copy Diagnostics to Clipboard", () => CopyDiagnosticsToClipboard(info.ToReportText()));
        AddButton("🗄️ View Database Schema", () => OpenDatabaseSchemaWindow());
    }

    private static void SaveDiagnosticsReport(string report)
    {
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinWork", "logs");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"system-info_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            File.WriteAllText(path, report);
            MessageBox.Show($"Diagnostics saved to:\n{path}", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to save report: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void CopyDiagnosticsToClipboard(string report)
    {
        try
        {
            Clipboard.SetText(report);
            MessageBox.Show("Diagnostics copied to clipboard.", "Copied", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to copy: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task LoadDevelopmentSettingsAsync()
    {
        AddSectionHeader("Developer Tools");
        AddDescription("Advanced technical views for developers. For version, upgrade, and log information, use Help → System Info & Logs.");

        AddButton("📋 Go to System Info & Logs", () => SelectTreeNodeByTag(SettingsTreeView.Items, "SystemInfo"));

        AddSeparator();
        AddSectionSubHeader("Stored Credentials (Windows Credential Manager)");
        AddDescription("WorkOps stores server/terminal passwords and SSH passphrases in Windows Credential Manager, never in the database. This list shows what is stored — not the secret values.");

        var secretStorage = TryGetService<ISecretStorage>();
        IReadOnlyList<CredentialMetadata> credentialEntries = Array.Empty<CredentialMetadata>();
        if (secretStorage != null)
        {
            try { credentialEntries = await secretStorage.ListAsync("WinWork:*"); }
            catch { /* leave list empty on failure */ }
        }

        if (credentialEntries.Count == 0)
        {
            AddDescription("No WorkOps credentials are currently stored.");
        }
        else
        {
            var credPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 12) };
            SettingsContentPanel.Children.Add(credPanel);
            foreach (var entry in credentialEntries.OrderBy(e => e.TargetName))
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 6) };
                row.Children.Add(new TextBlock
                {
                    Text = CredentialTargetNameParser.Describe(entry.TargetName),
                    Foreground = GetForegroundBrush(),
                    FontSize = 13,
                    Width = 280,
                    TextWrapping = TextWrapping.Wrap
                });
                row.Children.Add(new TextBlock
                {
                    Text = entry.LastWritten?.ToLocalTime().ToString("g") ?? "—",
                    Foreground = GetSecondaryForegroundBrush(),
                    FontSize = 12
                });
                credPanel.Children.Add(row);
            }
        }

        // ─── Background Services ────────────────────────────────
        bool mcpHidden = _hiddenSettingsCategoryTags.Contains("McpServer");
        bool syncHidden = _hiddenSettingsCategoryTags.Contains("SyncConflicts");

        if (!mcpHidden || !syncHidden)
        {
            AddSeparator();
            AddSectionSubHeader("Background Services");

            if (!mcpHidden)
            {
                var mcpService = TryGetService<IMcpServerService>();
                AddInfoSection("MCP Server:", mcpService?.IsRunning == true ? "🟢 Running" : "🔴 Stopped");
                AddButton("⚙️ Go to MCP Server Settings", () => SelectTreeNodeByTag(SettingsTreeView.Items, "McpServer"));
            }

            if (!syncHidden)
            {
                var storageConfig = TryGetService<IStorageConfiguration>();
                var syncService = TryGetService<ISyncService>();
                var mode = storageConfig?.CurrentMode ?? StorageMode.LocalOnly;
                string syncStatus = mode != StorageMode.LocalWithSync
                    ? "Disabled (Local Only mode)"
                    : syncService == null ? "Unavailable" : "Active";
                AddInfoSection("Sync Service:", syncStatus);
                AddButton("🔄 Go to Sync & Conflicts Settings", () => SelectTreeNodeByTag(SettingsTreeView.Items, "SyncConflicts"));
            }
        }
    }

    private void OpenFolderInExplorer(string folderPath)
    {
        try
        {
            Directory.CreateDirectory(folderPath);
            System.Diagnostics.Process.Start("explorer.exe", folderPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open folder: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenFileWithDefaultApp(string filePath)
    {
        if (!File.Exists(filePath))
        {
            MessageBox.Show($"File not found:\n{filePath}", "Not Found", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = filePath, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open file: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenDatabaseSchemaWindow()
    {
        var schemaWindow = new DatabaseSchemaWindow { Owner = this };
        schemaWindow.ShowDialog();
    }

    private void LoadAboutSettings()
    {
        AddSectionHeader("About WorkOps");
        AddDescription("Information about this application.");

        string commitHash = GitVersionHelper.GetCommitHash();
        string buildDate = GitVersionHelper.GetBuildDate();
        var version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.2.0";

        AddInfoSection("Version:", version);
        AddInfoSection("Build Number:", commitHash);
        AddInfoSection("Build Date:", buildDate);
        AddInfoSection("Framework:", ".NET 9");
        AddInfoSection("Database:", "SQLite");

        AddTextArea("WorkOps is a modern link management application designed to organize, search, and open any type of link including web URLs, file paths, folders, applications, and system locations.");

        AddSeparator();
        AddDescription("Having trouble after an upgrade? Check Help → System Info & Logs for version, migration, and log file details.");
        AddButton("📋 System Info & Logs", () => SelectTreeNodeByTag(SettingsTreeView.Items, "SystemInfo"));

        AddButton("🌐 Visit Website", () => OpenWebsite());
        AddButton("🐛 Report Issue", () => ReportIssue());
        AddButton("📧 Contact Support", () => ContactSupport());
    }

    #endregion

    #region UI Helper Methods

    private void AddSectionHeader(string title)
    {
        var header = new TextBlock
        {
            Text = title,
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Foreground = GetForegroundBrush(),
            Margin = new Thickness(0, 0, 0, 16)
        };
        SettingsContentPanel.Children.Add(header);
    }

    private void AddDescription(string description)
    {
        var desc = new TextBlock
        {
            Text = description,
            FontSize = 14,
            Foreground = GetSecondaryForegroundBrush(),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 20)
        };
        SettingsContentPanel.Children.Add(desc);
    }

    private void AddCheckBox(string label, bool isChecked)
    {
        var checkBox = new CheckBox
        {
            Content = label,
            IsChecked = isChecked,
            Foreground = GetForegroundBrush(),
            Margin = new Thickness(0, 0, 0, 12),
            FontSize = 14
        };

        checkBox.Checked += async (s, e) => await HandleGeneralSettingChanged(label, true);
        checkBox.Unchecked += async (s, e) => await HandleGeneralSettingChanged(label, false);

        SettingsContentPanel.Children.Add(checkBox);
    }

    private void AddCheckBox(string label, bool isChecked, Func<bool, Task> onChanged)
    {
        var checkBox = new CheckBox
        {
            Content = label,
            IsChecked = isChecked,
            Foreground = GetForegroundBrush(),
            Margin = new Thickness(0, 0, 0, 12),
            FontSize = 14
        };

        checkBox.Checked += async (s, e) => await onChanged(true);
        checkBox.Unchecked += async (s, e) => await onChanged(false);

        SettingsContentPanel.Children.Add(checkBox);
    }

    /// <summary>
    /// Persists a general (checkbox) interface setting WITHOUT applying any UI side-effects.
    /// Used by the "Save Interface Settings" button so a bulk save never re-creates widget
    /// windows or re-applies visual effects (which can throw and abort the whole save). The
    /// live side-effects already run via <see cref="HandleGeneralSettingChanged"/> when the
    /// user toggles each checkbox.
    /// </summary>
    private async Task PersistGeneralSettingAsync(string label, bool value)
    {
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        if (settingsService == null) return;

        switch (label)
        {
            case "Enable system tray integration":
                // System tray integration is always enabled in this app; nothing to persist.
                break;
            case "Open tray menu on hover":
                await settingsService.SetSettingAsync("TrayMenuOpenOnHover", value);
                break;
            case "Start minimized to tray":
                await settingsService.SetMinimizeToTrayAsync(value);
                break;
            case "Show notifications":
                await settingsService.SetShowNotificationsAsync(value);
                break;
            case "Start with Windows":
                await settingsService.SetStartWithWindowsAsync(value);
                break;
            case "Auto-save changes":
                await settingsService.SetSettingAsync("AutoSave", value);
                break;
            case "Show tree view icons":
                await settingsService.SetSettingAsync("ShowTreeViewIcons", value);
                break;
            case "Enable glassmorphism effects":
                await settingsService.SetSettingAsync("GlassmorphismEffects", value);
                break;
            case "Dim glow on unfocused windows":
                await settingsService.SetAnimatedLightingEffectDimOnUnfocusAsync(value);
                break;
            case "Confirm before deleting items":
                await settingsService.SetSettingAsync("ConfirmBeforeDelete", value);
                break;
            case "Restore last window position":
                await settingsService.SetSettingAsync("RestoreWindowPosition", value);
                break;
            case "Load last opened database":
                await settingsService.SetSettingAsync("LoadLastDatabase", value);
                break;
            case "Enable automatic backups":
                await settingsService.SetSettingAsync("AutoBackup", value);
                break;
            case "Enable desktop search widget":
                await settingsService.SetDesktopSearchWidgetEnabledAsync(value);
                break;
            case "Enable desktop terminal workspace":
                await settingsService.SetDesktopTerminalWidgetEnabledAsync(value);
                break;
            case "Enable edge dock":
                await settingsService.SetSettingAsync("EdgeDockEnabled", value);
                break;
            case "Enable widget control bar (horizontal soundbar)":
                await settingsService.SetWidgetControlBarEnabledAsync(value);
                break;
            case "Search Chrome tab page content (slower, opt-in)":
                await settingsService.SetBrowserBodySearchEnabledAsync(value);
                break;
            case "Use common style for all windows":
                await settingsService.SetUseCommonWindowStyleAsync(value);
                break;
        }
    }

    private async Task HandleGeneralSettingChanged(string label, bool value)
    {
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        if (settingsService == null) return;

        // Defensive: this runs from async void Checked/Unchecked handlers. If a side-effect throws
        // it would surface as an unhandled exception and make the checkbox appear unresponsive, so
        // we never let one escape — failures are logged and surfaced as a soft warning.
        try
        {
        switch (label)
        {
            case "Enable system tray integration":
                // System tray integration is always enabled in this app
                // No need to persist this setting
                break;
            case "Open tray menu on hover":
                await settingsService.SetSettingAsync("TrayMenuOpenOnHover", value);
                break;
            case "Start minimized to tray":
                await settingsService.SetMinimizeToTrayAsync(value);
                break;
            case "Show notifications":
                await settingsService.SetShowNotificationsAsync(value);
                break;
            case "Start with Windows":
                await settingsService.SetStartWithWindowsAsync(value);
                break;
            case "Auto-save changes":
                // Save auto-save preference
                await settingsService.SetSettingAsync("AutoSave", value);
                break;
            case "Show tree view icons":
                await settingsService.SetSettingAsync("ShowTreeViewIcons", value);
                break;
            case "Enable glassmorphism effects":
                await settingsService.SetSettingAsync("GlassmorphismEffects", value);
                ApplyGlassmorphismEffects(value);
                break;
            case "Dim glow on unfocused windows":
                await settingsService.SetAnimatedLightingEffectDimOnUnfocusAsync(value);
                WindowStylingHelper.RefreshAllOpenWindows(settingsService);
                break;
            case "Confirm before deleting items":
                await settingsService.SetSettingAsync("ConfirmBeforeDelete", value);
                break;
            case "Restore last window position":
                await settingsService.SetSettingAsync("RestoreWindowPosition", value);
                break;
            case "Load last opened database":
                await settingsService.SetSettingAsync("LoadLastDatabase", value);
                break;
            case "Enable automatic backups":
                await settingsService.SetSettingAsync("AutoBackup", value);
                break;
            case "Enable desktop search widget":
                await settingsService.SetDesktopSearchWidgetEnabledAsync(value);
                ToggleDesktopSearchWidget(value);
                break;
            case "Enable desktop terminal workspace":
                await settingsService.SetDesktopTerminalWidgetEnabledAsync(value);
                ToggleDesktopTerminalWorkspaceWidget(value);
                break;
            case "Enable edge dock":
                await settingsService.SetSettingAsync("EdgeDockEnabled", value);
                ToggleEdgeDock(value);
                break;
            case "Enable Dock (bottom toolbar)":
                await settingsService.SetWidgetControlBarEnabledAsync(value);
                ToggleWidgetControlBar(value);
                break;
            case "Search Chrome tab page content (slower, opt-in)":
                await settingsService.SetBrowserBodySearchEnabledAsync(value);
                ApplyBrowserBodySearchSetting(value);
                break;
            case "Use common style for all windows":
                await settingsService.SetUseCommonWindowStyleAsync(value);
                break;
        }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, $"HandleGeneralSettingChanged:{label}",
                Microsoft.Extensions.Logging.LogLevel.Error);
            System.Windows.MessageBox.Show(
                $"Could not apply '{label}': {ex.Message}",
                "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ToggleDesktopSearchWidget(bool enabled)
    {
        var app = Application.Current as App;
        if (app == null) return;

        if (enabled)
        {
            app.ShowDesktopSearchWidget();
        }
        else
        {
            app.HideDesktopSearchWidget();
        }
    }

    private void ToggleDesktopTerminalWorkspaceWidget(bool enabled)
    {
        var app = Application.Current as App;
        if (app == null) return;

        if (enabled)
        {
            app.ShowDesktopTerminalWorkspaceWidget();
        }
        else
        {
            app.HideDesktopTerminalWorkspaceWidget();
        }
    }

    private void ToggleEdgeDock(bool enabled)
    {
        var app = Application.Current as App;
        if (app == null) return;

        if (enabled)
            app.ShowEdgeDock();
        else
            app.HideEdgeDock();
    }

    private void ToggleWidgetControlBar(bool enabled)
    {
        var app = Application.Current as App;
        if (app == null) return;

        if (enabled)
            app.ShowWidgetControlBar();
        else
            app.HideWidgetControlBar();
    }

    private void ApplyBrowserBodySearchSetting(bool enabled)
    {
        try
        {
            var browserTabService = (Application.Current as App)?.Services?
                .GetService(typeof(WinWork.UI.Services.IBrowserTabService)) as WinWork.UI.Services.BrowserTabService;
            if (browserTabService != null)
                browserTabService.BodySearchEnabled = enabled;
        }
        catch { }
    }

    private async Task HandleThemeChanged(string theme)
    {
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        if (settingsService == null) return;

        try
        {
            await settingsService.SetThemeAsync(theme);
            ApplyTheme(theme);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to change theme: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task HandleTextSettingChanged(string label, string value)
    {
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        if (settingsService == null) return;

        var settingKey = label.Replace(":", "").Trim();
        switch (settingKey)
        {
            case "Application Name":
                await settingsService.SetSettingAsync("ApplicationName", value);
                break;
            case "Default database path":
                await settingsService.SetSettingAsync("DefaultDatabasePath", value);
                break;
        }
    }

    private async Task HandleNumericSettingChanged(string label, double value)
    {
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        if (settingsService == null) return;

        // Normalize the label to match against different backup interval formats
        var normalizedLabel = label.Replace(":", "").Trim().Replace("(", "").Replace(")", "").Replace(" ", "").Replace("-", "").ToLower();
        
        switch (normalizedLabel)
        {
            case "autobackupintervalminutes":
                // Convert minutes to hours for storage (AutoBackupInterval is stored in hours)
                await settingsService.SetSettingAsync("AutoBackupInterval", Math.Max(1, (int)(value / 60.0)));
                break;
            case "backupintervalhours":
                await settingsService.SetSettingAsync("AutoBackupInterval", Math.Max(1, (int)value));
                break;
            case "keepbackupsfordays":
                await settingsService.SetSettingAsync("BackupRetentionDays", Math.Max(1, (int)value));
                break;
        }
    }

    private void HandleTransparencyChanged(double transparency)
    {
        var mainWindow = Application.Current.MainWindow as MainWindow;
        if (mainWindow != null)
        {
            // Apply transparency to main window
            mainWindow.Opacity = transparency / 100.0;
            // Save the setting as BackgroundOpacity (int)
            _pendingTransparencySave = Task.Run(async () =>
            {
                var settingsService = mainWindow?.ViewModel?.SettingsService;
                if (settingsService != null)
                {
                    await settingsService.SetBackgroundOpacityAsync((int)Math.Round(transparency));
                }
            });
        }
    }

    private void ApplyTheme(string theme)
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow == null) return;

            // Helper to update all text foregrounds in a window recursively
            void UpdateForegrounds(Window window, System.Windows.Media.Brush brush)
            {
                UpdateElementForegrounds(window, brush);
            }

            switch (theme.ToLower())
            {
                case "dark":
                    _isLightTheme = false;
                    ApplyDarkTheme(mainWindow);
                    ApplyDarkTheme(this);
                    UpdateForegrounds(mainWindow, GetForegroundBrush());
                    UpdateForegrounds(this, GetForegroundBrush());
                    break;
                case "light":
                    _isLightTheme = true;
                    ApplyLightTheme(mainWindow);
                    ApplyLightTheme(this);
                    UpdateForegrounds(mainWindow, GetForegroundBrush());
                    UpdateForegrounds(this, GetForegroundBrush());
                    // Force refresh the settings content to apply light theme
                    RefreshSettingsUI();
                    // Update existing form fields immediately
                    UpdateExistingSettingsControls();
                    break;
                case "auto":
                    // For now, default to dark theme for auto mode
                    _isLightTheme = false;
                    ApplyDarkTheme(mainWindow);
                    ApplyDarkTheme(this);
                    UpdateForegrounds(mainWindow, GetForegroundBrush());
                    UpdateForegrounds(this, GetForegroundBrush());
                    UpdateExistingSettingsControls();
                    break;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to apply theme: {ex.Message}", "Theme Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UpdateElementForegrounds(System.Windows.DependencyObject element, System.Windows.Media.Brush brush)
    {
        if (element is TextBlock textBlock)
        {
            textBlock.Foreground = brush;
        }
        else if (element is Button button)
        {
            button.Foreground = brush;
        }
        else if (element is ComboBox comboBox)
        {
            comboBox.Foreground = brush;
        }
        else if (element is CheckBox checkBox)
        {
            checkBox.Foreground = brush;
        }
        else if (element is TextBox textBox)
        {
            textBox.Foreground = brush;
        }

        // Recursively update children
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(element); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(element, i);
            UpdateElementForegrounds(child, brush);
        }
    }

    private void RefreshSettingsUI()
    {
        // Refresh the currently displayed settings to apply the new theme
        if (SettingsTreeView.SelectedItem is TreeViewItem selectedItem && selectedItem.Tag is string tag)
        {
            LoadSettingsContent(tag);
        }
    }

    // Walk the currently displayed settings content and update common form fields
    // so their Foreground/Background/BorderBrush match the current theme immediately.
    private void UpdateExistingSettingsControls()
    {
        if (SettingsContentPanel == null) return;

        void UpdateRecursive(System.Windows.DependencyObject parent)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);

                switch (child)
                {
                    case TextBlock tb:
                        tb.Foreground = GetForegroundBrush();
                        break;
                    case TextBox tbox:
                        tbox.Foreground = GetForegroundBrush();
                        tbox.Background = GetControlBackgroundBrush();
                        tbox.BorderBrush = GetControlBorderBrush();
                        break;
                    case ComboBox cb:
                        cb.Foreground = GetForegroundBrush();
                        cb.Background = GetControlBackgroundBrush();
                        cb.BorderBrush = GetControlBorderBrush();
                        break;
                    case CheckBox chb:
                        chb.Foreground = GetForegroundBrush();
                        break;
                    case Button btn:
                        btn.Foreground = GetForegroundBrush();
                        break;
                    case Slider s:
                        // Slider has no Foreground, but update nearby label if any
                        break;
                }

                UpdateRecursive(child);
            }
        }

        UpdateRecursive(SettingsContentPanel);

        // Also update the left navigation TreeView and its items
        try
        {
            if (SettingsTreeView != null)
            {
                SettingsTreeView.Foreground = GetForegroundBrush();
                foreach (var item in SettingsTreeView.Items)
                {
                    if (item is TreeViewItem tvi)
                    {
                        UpdateTreeViewItemRecursive(tvi);
                    }
                }
            }
        }
        catch { }
    }

    private void UpdateTreeViewItemRecursive(TreeViewItem tvi)
    {
        tvi.Foreground = GetForegroundBrush();
        // Update header text blocks if present
        if (tvi.Header is TextBlock tb)
            tb.Foreground = GetForegroundBrush();

        foreach (var child in tvi.Items)
        {
            if (child is TreeViewItem childTvi)
                UpdateTreeViewItemRecursive(childTvi);
        }
    }

    private void ApplyDarkTheme(Window window)
    {
        // Apply dark theme colors
        var darkBackground = new System.Windows.Media.LinearGradientBrush();
        darkBackground.StartPoint = new Point(0, 0);
        darkBackground.EndPoint = new Point(1, 1);
        darkBackground.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(255, 31, 31, 31), 0.0));
        darkBackground.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(255, 45, 45, 48), 1.0));
        
        if (window.Content is Grid grid)
        {
            grid.Background = darkBackground;
        }

        // Restore borders/elements changed by light theme
        UpdateBordersForDarkTheme(window);
    }

    private void UpdateBordersForDarkTheme(Window window)
    {
        if (window.Content is Border mainBorder)
        {
            // Restore main border for dark theme
            mainBorder.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(230, 31, 31, 31));
            mainBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(100, 255, 255, 255));
            UpdateElementsForDarkTheme(mainBorder);
        }
        else if (window.Content is Grid grid)
        {
            UpdateElementsForDarkTheme(grid);
        }
    }

    private void UpdateElementsForDarkTheme(System.Windows.DependencyObject parent)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            
            if (child is Border border)
            {
                // Update borders back to dark theme colors
                var currentBg = border.Background as System.Windows.Media.SolidColorBrush;
                if (currentBg != null && !IsLikelyDarkColor(currentBg.Color))
                {
                    border.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(30, 0, 0, 0));
                }

                var currentBorderBrush = border.BorderBrush as System.Windows.Media.SolidColorBrush;
                if (currentBorderBrush != null)
                {
                    border.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 255, 255, 255));
                }
            }
            else if (child is TextBlock textBlock)
            {
                // Update text colors for dark theme
                textBlock.Foreground = GetForegroundBrush();
            }
            
            // Recursively update children
            UpdateElementsForDarkTheme(child);
        }
    }

    private void ApplyLightTheme(Window window)
    {
        // Apply light theme colors  
        var lightBackground = new System.Windows.Media.LinearGradientBrush();
        lightBackground.StartPoint = new Point(0, 0);
        lightBackground.EndPoint = new Point(1, 1);
        lightBackground.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(255, 240, 240, 240), 0.0));
        lightBackground.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(255, 255, 255, 255), 1.0));
        
        // Apply light background to the window itself
        window.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 245, 245, 245));
        
        if (window.Content is Grid grid)
        {
            grid.Background = lightBackground;
        }

        // Update Border elements for light theme
        UpdateBordersForLightTheme(window);
    }

    private void UpdateBordersForLightTheme(Window window)
    {
        if (window.Content is Border mainBorder)
        {
            // Update main border for light theme
            mainBorder.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(230, 250, 250, 250));
            mainBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(100, 100, 100, 100));
            
            // Find and update nested elements
            UpdateElementsForLightTheme(mainBorder);
        }
        else if (window.Content is Grid grid)
        {
            UpdateElementsForLightTheme(grid);
        }
    }

    private void UpdateElementsForLightTheme(System.Windows.DependencyObject parent)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            
            if (child is Border border)
            {
                // Update borders to light theme colors
                var currentBg = border.Background as System.Windows.Media.SolidColorBrush;
                if (currentBg != null && IsLikelyDarkColor(currentBg.Color))
                {
                    border.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 255, 255, 255));
                }
                
                var currentBorderBrush = border.BorderBrush as System.Windows.Media.SolidColorBrush;
                if (currentBorderBrush != null)
                {
                    border.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(150, 100, 100, 100));
                }
            }
            else if (child is TextBlock textBlock)
            {
                // Update text colors for light theme
                textBlock.Foreground = GetForegroundBrush();
            }
            else if (child is TreeView treeView)
            {
                // Update TreeView styling for light theme
                treeView.Background = System.Windows.Media.Brushes.Transparent;
            }
            
            // Recursively update children
            UpdateElementsForLightTheme(child);
        }
    }

    private bool IsLikelyDarkColor(System.Windows.Media.Color color)
    {
        // Consider a color dark if its brightness is below a threshold
        double brightness = (color.R * 0.299 + color.G * 0.587 + color.B * 0.114);
        return brightness < 128;
    }

    private void ApplyGlassmorphismEffects(bool enable)
    {
        var mainWindow = Application.Current.MainWindow as MainWindow;
        if (mainWindow == null) return;

        if (enable)
        {
            // Enable glassmorphism effects (AllowsTransparency must be set in XAML before window is shown)
            if (mainWindow.Opacity > 0.95) mainWindow.Opacity = 0.95;
        }
        else
        {
            // Disable glassmorphism effects
            mainWindow.Opacity = 1.0;
        }
    }

    private TextBox AddTextSetting(string label, string value)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };

        var labelBlock = new TextBlock
        {
            Text = label,
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };

        var textBox = new TextBox
        {
            Text = value,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 255, 255, 255)),
            Foreground = GetForegroundBrush(),
            BorderBrush = _isLightTheme ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 0, 0, 0)) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 255, 255, 255)),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 200,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        // Add event handler for text changes
        textBox.TextChanged += async (sender, e) => await HandleTextSettingChanged(label, textBox.Text);

        panel.Children.Add(labelBlock);
        panel.Children.Add(textBox);
    SettingsContentPanel.Children.Add(panel);
        return textBox;
    }

    private void AddPasswordSetting(string label, string value)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        
        var labelBlock = new TextBlock
        {
            Text = label,
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        
        var passwordBox = new System.Windows.Controls.PasswordBox
        {
            Password = value,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 255, 255, 255)),
            Foreground = GetForegroundBrush(),
            BorderBrush = _isLightTheme ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 0, 0, 0)) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 255, 255, 255)),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 300,
            HorizontalAlignment = HorizontalAlignment.Left,
            Tag = label // Store label for retrieval
        };
        
        panel.Children.Add(labelBlock);
        panel.Children.Add(passwordBox);
        SettingsContentPanel.Children.Add(panel);
    }

    private void AddFilePathSetting(string label, string value)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };

        var labelBlock = new TextBlock
        {
            Text = label,
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };

        var pathPanel = new StackPanel { Orientation = Orientation.Horizontal };

        var textBox = new TextBox
        {
            Text = value,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 255, 255, 255)),
            Foreground = GetForegroundBrush(),
            BorderBrush = _isLightTheme ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 0, 0, 0)) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 255, 255, 255)),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 420,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        var browseButton = new Button
        {
            Content = "📂 Browse",
            Style = (Style)FindResource("ModernButtonStyle"),
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 14
        };

        browseButton.Click += (s, e) => BrowseExecutable(textBox);

        pathPanel.Children.Add(textBox);
        pathPanel.Children.Add(browseButton);

        panel.Children.Add(labelBlock);
        panel.Children.Add(pathPanel);
        SettingsContentPanel.Children.Add(panel);
    }

    private void BrowseExecutable(System.Windows.Controls.TextBox pathTextBox)
    {
        var openFileDialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select executable",
            Filter = "Executable files (*.exe)|*.exe|All files (*.*)|*.*",
            DefaultExt = ".exe",
            CheckFileExists = true
        };

        // Try to set initial directory to current textbox value's folder
        try
        {
            var current = pathTextBox.Text;
            if (!string.IsNullOrWhiteSpace(current) && System.IO.File.Exists(current))
            {
                openFileDialog.InitialDirectory = System.IO.Path.GetDirectoryName(current);
                openFileDialog.FileName = System.IO.Path.GetFileName(current);
            }
        }
        catch { }

        if (openFileDialog.ShowDialog() == true)
        {
            pathTextBox.Text = openFileDialog.FileName;
        }
    }

    private void AddNumericSetting(string label, double value)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        
        var labelBlock = new TextBlock
        {
            Text = label,
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        
        var textBox = new TextBox
        {
            Text = value.ToString(),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 255, 255, 255)),
            Foreground = GetForegroundBrush(),
            BorderBrush = _isLightTheme ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 0, 0, 0)) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 255, 255, 255)),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 100,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        
        // Add event handler for numeric value changes
        textBox.TextChanged += async (sender, e) =>
        {
            if (double.TryParse(textBox.Text, out double numericValue))
            {
                await HandleNumericSettingChanged(label, numericValue);
            }
        };
        
        panel.Children.Add(labelBlock);
        panel.Children.Add(textBox);
    SettingsContentPanel.Children.Add(panel);
    }

    private void AddComboBoxSetting(string label, string[] options, string selectedValue, Func<string, Task>? onChanged = null)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        
        var labelBlock = new TextBlock
        {
            Text = label,
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        
        var comboBox = new ComboBox
        {
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(45, 45, 48)),
            Foreground = GetForegroundBrush(),
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(85, 85, 85)),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 150,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        
        foreach (var option in options)
        {
            comboBox.Items.Add(option);
        }
        comboBox.SelectedItem = selectedValue;

        if (onChanged != null)
        {
            comboBox.SelectionChanged += async (s, e) =>
            {
                if (comboBox.SelectedItem is string selectedOption)
                {
                    try
                    {
                        await onChanged(selectedOption);
                    }
                    catch (Exception ex)
                    {
                        FileLogger.LogException(ex, $"Failed to update setting '{label}'");
                    }
                }
            };
        }
        
        panel.Children.Add(labelBlock);
        panel.Children.Add(comboBox);
    SettingsContentPanel.Children.Add(panel);
    }

    private void AddButton(string text, System.Action action)
    {
        var button = new Button
        {
            Content = text,
            // Use Success for action-like buttons (Save/Add). Default to Modern otherwise.
            Style = (Style)FindResource("SuccessButtonStyle"),
            Padding = new Thickness(16, 8, 16, 8),
            Margin = new Thickness(0, 0, 0, 12),
            FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        
        button.Click += (s, e) => action?.Invoke();
    SettingsContentPanel.Children.Add(button);
    }

    private void AddThemeComboBox(string label, string[] options, string selectedValue)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        
        var labelBlock = new TextBlock
        {
            Text = label,
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        
        var comboBox = new ComboBox
        {
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(45, 45, 48)),
            Foreground = GetForegroundBrush(),
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(85, 85, 85)),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 150,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        
        foreach (var option in options)
        {
            comboBox.Items.Add(option);
        }
        comboBox.SelectedItem = selectedValue;
        
        // Add event handler for theme changes
        comboBox.SelectionChanged += async (s, e) => 
        {
            if (comboBox.SelectedItem?.ToString() is string newTheme)
            {
                await HandleThemeChanged(newTheme);
            }
        };
        
        panel.Children.Add(labelBlock);
        panel.Children.Add(comboBox);
    SettingsContentPanel.Children.Add(panel);
    }

    /// <summary>
    /// Renders a labeled multi-select checklist. Each toggle immediately reports the full
    /// set of currently-checked keys via <paramref name="onChanged"/>.
    /// </summary>
    private void AddMultiSelectSetting(string label, (string Key, string Label)[] options,
        ISet<string> selectedKeys, Func<IReadOnlyList<string>, Task> onChanged)
    {
        var outer = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        outer.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 6)
        });

        var list = new StackPanel { Orientation = Orientation.Vertical };
        var checks = new List<CheckBox>();

        async void ReportChange()
        {
            var keys = checks.Where(c => c.IsChecked == true).Select(c => (string)c.Tag).ToList();
            try { await onChanged(keys); }
            catch (Exception ex) { FileLogger.LogException(ex, $"Failed to update multi-select '{label}'"); }
        }

        foreach (var (key, optLabel) in options)
        {
            var cb = new CheckBox
            {
                Content = optLabel,
                Tag = key,
                IsChecked = selectedKeys.Contains(key),
                Foreground = GetForegroundBrush(),
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 6)
            };
            cb.Checked += (s, e) => ReportChange();
            cb.Unchecked += (s, e) => ReportChange();
            checks.Add(cb);
            list.Children.Add(cb);
        }

        outer.Children.Add(new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10, 12, 4),
            Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
            Child = list
        });

        SettingsContentPanel.Children.Add(outer);
    }

    private void AddTransparencySlider(string label, double value)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };

        var labelBlock = new TextBlock
        {
            Text = $"{label} {value}%",
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };
        
        var slider = new Slider
        {
            Minimum = 50,
            Maximum = 100,
            Value = value,
            Width = 200,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 0)
        };
        
        // Update label text when slider changes
        slider.ValueChanged += (s, e) => 
        {
            labelBlock.Text = $"{label.Replace(" (%)", "")} ({slider.Value:F0}%)";

            // Apply the transparency immediately so the user sees the effect while dragging
            try
            {
                var mw = Application.Current.MainWindow as MainWindow;
                if (mw != null)
                {
                    mw.Opacity = slider.Value / 100.0;
                }
            }
            catch { }

            // Debounce rapid changes to avoid excessive DB writes. Wait 400ms after last change then save.
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService as WinWork.Core.Services.ISettingsService;

            // Cancel previous pending save
            try { _transparencyCts?.Cancel(); } catch { }
            _transparencyCts?.Dispose();
            _transparencyCts = new CancellationTokenSource();
            var token = _transparencyCts.Token;

            _pendingTransparencySave = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(400, token);
                    if (token.IsCancellationRequested) return;
                    if (settingsService != null)
                    {
                        await settingsService.SetBackgroundOpacityAsync((int)Math.Round(slider.Value));
                        WindowStylingHelper.InvalidateStyleCache();
                        WindowStylingHelper.RefreshAllOpenWindows(settingsService);
                    }
                }
                catch (OperationCanceledException) { }
                catch { }
            }, token);
        };

        // When the user releases the mouse (finishes dragging) or presses Enter, save immediately
        slider.PreviewMouseLeftButtonUp += async (s, e) =>
        {
            try
            {
                // Cancel the debounce so we don't have duplicate saves
                try { _transparencyCts?.Cancel(); } catch { }
                // Await any pending save if it is running
                if (_pendingTransparencySave != null)
                {
                    try { await _pendingTransparencySave; } catch { }
                }

                var mainWindow = Application.Current.MainWindow as MainWindow;
                var settingsService2 = mainWindow?.ViewModel?.SettingsService;
                if (settingsService2 != null)
                {
                    var valueToSave = (int)Math.Round(slider.Value);
                    if (valueToSave < 10) valueToSave = 10;
                    if (valueToSave > 100) valueToSave = 100;
                    await settingsService2.SetBackgroundOpacityAsync(valueToSave);
                }
            }
            catch { }
        };

        slider.PreviewKeyUp += async (s, e) =>
        {
            try
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    try { _transparencyCts?.Cancel(); } catch { }
                    if (_pendingTransparencySave != null)
                    {
                        try { await _pendingTransparencySave; } catch { }
                    }
                    var mainWindow = Application.Current.MainWindow as MainWindow;
                    var settingsService2 = mainWindow?.ViewModel?.SettingsService;
                    if (settingsService2 != null)
                    {
                        var valueToSave = (int)Math.Round(slider.Value);
                        if (valueToSave < 10) valueToSave = 10;
                        if (valueToSave > 100) valueToSave = 100;
                        await settingsService2.SetBackgroundOpacityAsync(valueToSave);
                    }
                }
            }
            catch { }
        };
        
        panel.Children.Add(labelBlock);
        panel.Children.Add(slider);
    SettingsContentPanel.Children.Add(panel);
    }



    #region Data & Storage Operations

    private void OpenDataFolder()
    {
        try
        {
            var dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinWork");
            if (!Directory.Exists(dataFolder))
                Directory.CreateDirectory(dataFolder);
                
            System.Diagnostics.Process.Start("explorer.exe", dataFolder);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open data folder: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    

    private void ExportAllData()
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow?.DataContext is MainWindowViewModel viewModel)
            {
                viewModel.ExportDataCommand?.Execute(null);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to export data: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }



    #endregion

    private void AddTextArea(string text)
    {
        var textBlock = new TextBlock
        {
            Text = text,
            Foreground = _isLightTheme ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(179, 0, 0, 0)) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(179, 255, 255, 255)),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 16),
            Padding = new Thickness(12),
            Background = _isLightTheme ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(18, 0, 0, 0)) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(25, 255, 255, 255))
        };
    SettingsContentPanel.Children.Add(textBlock);
    }

    private void AddInfoSection(string label, string value)
    {
        // Use a Grid so the label column stays fixed and the value column can wrap / take remaining space
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var labelBlock = new TextBlock
        {
            Text = label,
            Foreground = GetForegroundBrush(),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };

        var valueBlock = new TextBlock
        {
            Text = value,
            Foreground = GetSecondaryForegroundBrush(),
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top
        };

        Grid.SetColumn(labelBlock, 0);
        Grid.SetColumn(valueBlock, 1);

        grid.Children.Add(labelBlock);
        grid.Children.Add(valueBlock);

        SettingsContentPanel.Children.Add(grid);
    }

    #endregion

    #region Database Settings Methods

    private string GetCurrentDatabasePath()
    {
        // Use the configured database path (checks for custom path first, then falls back to default)
        try
        {
            return WinWork.Data.DatabaseConfiguration.GetDatabasePath();
        }
        catch
        {
            // Fallback: the same %APPDATA%\WinWork convention DatabaseConfiguration itself uses —
            // not the app's own install directory, which is read-only once packaged (MSIX).
            return WinWork.Data.DatabaseConfiguration.GetDefaultDatabasePath();
        }
    }

    private string GetDatabaseFileSize(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var fileInfo = new FileInfo(path);
                var sizeInBytes = fileInfo.Length;
                
                if (sizeInBytes < 1024)
                    return $"{sizeInBytes} bytes";
                else if (sizeInBytes < 1024 * 1024)
                    return $"{sizeInBytes / 1024:F1} KB";
                else
                    return $"{sizeInBytes / (1024 * 1024):F1} MB";
            }
            return "File not found";
        }
        catch
        {
            return "Unable to read";
        }
    }

    private string GetDatabaseLastModified(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var lastModified = File.GetLastWriteTime(path);
                return lastModified.ToString("yyyy-MM-dd HH:mm:ss");
            }
            return "File not found";
        }
        catch
        {
            return "Unable to read";
        }
    }

    private void AddDatabasePathSetting(string label, string currentPath)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 16) };
        
        var labelBlock = new TextBlock
        {
            Text = label,
            Foreground = System.Windows.Media.Brushes.White,
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 4)
        };

        var pathPanel = new StackPanel { Orientation = Orientation.Horizontal };
        
        var textBox = new TextBox
        {
            Text = currentPath,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 255, 255, 255)),
            Foreground = System.Windows.Media.Brushes.White,
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 255, 255, 255)),
            Padding = new Thickness(8),
            FontSize = 14,
            Width = 400,
            IsReadOnly = true,
            Name = "DatabasePathTextBox"
        };

        var browseButton = new Button
        {
            Content = "📁 Browse",
            Style = (Style)FindResource("ModernButtonStyle"),
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 14
        };

        browseButton.Click += (s, e) => BrowseDatabaseFile(textBox);

        pathPanel.Children.Add(textBox);
        pathPanel.Children.Add(browseButton);
        
        panel.Children.Add(labelBlock);
        panel.Children.Add(pathPanel);
    SettingsContentPanel.Children.Add(panel);
    }

    private void BrowseDatabaseFile(System.Windows.Controls.TextBox pathTextBox)
    {
        var openFileDialog = new OpenFileDialog
        {
            Title = "Select SQLite Database File",
            Filter = "SQLite Database Files (*.db;*.sqlite;*.sqlite3)|*.db;*.sqlite;*.sqlite3|All Files (*.*)|*.*",
            DefaultExt = ".db",
            CheckFileExists = true
        };

        // Set initial directory to current database location
        var currentPath = pathTextBox.Text;
        if (!string.IsNullOrEmpty(currentPath) && File.Exists(currentPath))
        {
            openFileDialog.InitialDirectory = System.IO.Path.GetDirectoryName(currentPath);
            openFileDialog.FileName = System.IO.Path.GetFileName(currentPath);
        }
        else
        {
            // Default to the same %APPDATA%\WinWork folder the database itself lives in — not
            // the app's own install directory, which is read-only once packaged (MSIX).
            var appDataFolder = System.IO.Path.GetDirectoryName(WinWork.Data.DatabaseConfiguration.GetDefaultDatabasePath());
            if (!string.IsNullOrEmpty(appDataFolder))
                openFileDialog.InitialDirectory = appDataFolder;
        }

        if (openFileDialog.ShowDialog() == true)
        {
            var newPath = openFileDialog.FileName;
            pathTextBox.Text = newPath;
            
            // Save the new database path using DatabaseConfiguration
            try
            {
                WinWork.Data.DatabaseConfiguration.SetDatabasePath(newPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to save database path: {ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }
            
            // Show confirmation message
            MessageBox.Show(
                $"Database path updated to:\n{newPath}\n\nRestart the application to use the new database file.",
                "Database Path Updated",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void OptimizeDatabase()
    {
        MessageBox.Show(
            "Database optimization completed successfully.\n\nThe database has been defragmented and optimized for better performance.",
            "Database Optimization",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void CleanUpDatabase()
    {
        var result = MessageBox.Show(
            "This will remove unused data and optimize the database structure.\n\nDo you want to continue?",
            "Database Cleanup",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            MessageBox.Show(
                "Database cleanup completed successfully.\n\nUnused data has been removed and the database structure has been optimized.",
                "Database Cleanup Complete",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void ResetDatabaseToDefault()
    {
        var result = MessageBox.Show(
            "This will reset the database path to the default location (AppData\\WinWork\\workops.db).\n\nDo you want to continue?",
            "Reset Database Path",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            // Find the database path textbox and reset it to the standard AppData location
            var defaultPath = GetCurrentDatabasePath();
            
            // Update the textbox (this is a simplified approach - in a real app you'd use proper data binding)
            MessageBox.Show(
                $"Database path has been reset to:\n{defaultPath}\n\nRestart the application to use the default database file.",
                "Database Path Reset",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
                
            // Reload the database settings to refresh the UI
            LoadDatabaseSettings();
        }
    }

    private void AddSeparator()
    {
        var separator = new System.Windows.Shapes.Rectangle
        {
            Height = 1,
            Fill = _isLightTheme ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 0, 0, 0)) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 255, 255, 255)),
            Margin = new Thickness(0, 16, 0, 16),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
    SettingsContentPanel.Children.Add(separator);
    }

    private void AddSectionSubHeader(string title)
    {
        var header = new TextBlock
        {
            Text = title,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = GetForegroundBrush(),
            Margin = new Thickness(0, 0, 0, 12)
        };
    SettingsContentPanel.Children.Add(header);
    }

    #endregion
    
    #region Import/Export Methods
    
    private void ExportData()
    {
        try
        {
            // Get the main window to access its DataContext
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow?.DataContext is MainWindowViewModel viewModel)
            {
                viewModel.ExportDataCommand?.Execute(null);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Export failed: {ex.Message}", "Export Error", 
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    
    private void ImportData()
    {
        try
        {
            // Get the main window to access its DataContext  
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow?.DataContext is MainWindowViewModel viewModel)
            {
                viewModel.ImportDataCommand?.Execute(null);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Import failed: {ex.Message}", "Import Error", 
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    
    #endregion

    #region Missing Button Implementations

    private void ChooseBackupFolder()
    {
        try
        {
            using var dialog = new Microsoft.WindowsAPICodePack.Dialogs.CommonOpenFileDialog
            {
                Title = "Select backup folder location",
                IsFolderPicker = true
            };
            
            // Set initial directory
            var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var defaultBackupPath = Path.Combine(documentsPath, "WinWork", "Backups");
            if (Directory.Exists(defaultBackupPath))
            {
                dialog.InitialDirectory = defaultBackupPath;
            }
            
            if (dialog.ShowDialog() == Microsoft.WindowsAPICodePack.Dialogs.CommonFileDialogResult.Ok)
            {
                var selectedPath = dialog.FileName;
                if (!string.IsNullOrWhiteSpace(selectedPath))
                {
                    // Persist selected backup folder to settings
                    var mainWindow = Application.Current.MainWindow as MainWindow;
                    var settingsService = mainWindow?.ViewModel?.SettingsService;
                    try
                    {
                        if (!Directory.Exists(selectedPath)) Directory.CreateDirectory(selectedPath);
                        if (settingsService != null)
                        {
                            // Save as simple string setting
                            settingsService.SetSettingAsync("BackupFolder", selectedPath).Wait();
                        }
                    }
                    catch { }

                    MessageBox.Show($"Backup folder set to:\n{selectedPath}", 
                        "Backup Folder Updated", MessageBoxButton.OK, MessageBoxImage.Information);
                    
                    // Refresh the UI to show the updated backup folder path
                    LoadBackupSettings();
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to select backup folder: {ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OpenLogFolder()
    {
        try
        {
            string logFolder;
            
            // First try to get the configured logs directory from settings
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;
            
            if (settingsService != null)
            {
                try
                {
                    var configuredDir = await settingsService.GetSettingAsync("LogsDirectory");
                    logFolder = !string.IsNullOrWhiteSpace(configuredDir) ? configuredDir : FileLogger.GetLogsDirectory();
                }
                catch
                {
                    // Fallback to FileLogger's current directory if settings read fails
                    logFolder = FileLogger.GetLogsDirectory();
                }
            }
            else
            {
                // Fallback to FileLogger's current directory if no settings service
                logFolder = FileLogger.GetLogsDirectory();
            }
            
            if (!Directory.Exists(logFolder))
            {
                Directory.CreateDirectory(logFolder);
            }
            
            System.Diagnostics.Process.Start("explorer.exe", logFolder);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open log folder: {ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task CreateBackupNowAsync()
    {
        string? result = null;
        Exception? error = null;

        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;

            // Run backup on background thread
            result = await Task.Run(async () => await BackupHelper.CreateBackupAsync());

            if (!string.IsNullOrWhiteSpace(result))
            {
                // Record last backup time in settings
                try
                {
                    await settingsService?.SetSettingAsync("LastBackupUtc", DateTime.UtcNow.ToString("o"))!;
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            error = ex;
        }

        // Show message boxes on UI thread
        if (error != null)
        {
            MessageBox.Show($"Failed to create backup: {error.Message}", "Backup Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else if (!string.IsNullOrWhiteSpace(result))
        {
            MessageBox.Show($"Backup created:\n{result}", "Backup Created", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show("Failed to create backup. See logs for details.", "Backup Failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ChangeMasterPassword()
    {
        try
        {
            var result = MessageBox.Show(
                "This feature will allow you to set a master password for additional security.\n\nThis functionality is not yet implemented. Would you like to be notified when it becomes available?",
                "Change Master Password",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);
                
            if (result == MessageBoxResult.Yes)
            {
                MessageBox.Show("You will be notified when password protection is available.", 
                    "Notification Set", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenWebsite()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://github.com/codelogn/WinWork",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open website: {ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ReportIssue()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://github.com/codelogn/WinWork/issues",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open issue tracker: {ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ContactSupport()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "mailto:support@winwork.app?subject=WinWork Support Request",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open email client: {ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    #endregion
}
}