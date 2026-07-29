using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Core.Utils;
using WinWork.Data.Repositories;
using WinWork.Models;
using WinWork.UI.Controls;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views;

/// <summary>The three states a tab's status dot can show.</summary>
internal enum TerminalDotState { Idle, Starting, Connected }

/// <summary>
/// Everything one pane within a tab owns: its profile, live session, and chrome (error text,
/// reconnect button, loading overlay). A tab has one pane until split (Ctrl+Shift+D/E).
/// </summary>
internal sealed class TerminalPaneContext
{
    public required string PaneId { get; init; }
    public required TerminalTabContext Tab { get; init; }
    public required TerminalProfile Profile { get; init; }
    public required TerminalPane Pane { get; init; }
    public required Border Root { get; init; }
    public required TextBlock ErrorText { get; init; }
    public required Button ReconnectButton { get; init; }
    public required Border LoadingOverlay { get; init; }

    public ConPtySessionService? Session { get; set; }
    public TerminalDotState DotState { get; set; } = TerminalDotState.Idle;

    public TerminalControl Terminal => Pane.Terminal;
}

/// <summary>
/// Everything one terminal tab owns: one or more panes arranged by <see cref="PaneRoot"/> and
/// hosted in <see cref="PaneHost"/>.
///
/// State used to be recovered by walking the visual tree, which made anything beyond "show the
/// tabs we opened at startup" impractical. Holding it here is what lets tabs be closed, renamed,
/// reordered, split, and searched across.
/// </summary>
internal sealed class TerminalTabContext
{
    public required TabItem Tab { get; init; }
    public required TerminalPaneHost PaneHost { get; init; }
    public required TextBlock StatusDot { get; init; }
    public required TextBlock TitleLabel { get; init; }

    /// <summary>Set immediately after construction, once the first pane exists.</summary>
    public PaneNode PaneRoot { get; set; } = null!;
    public string ActivePaneId { get; set; } = string.Empty;
    public Dictionary<string, TerminalPaneContext> Panes { get; } = new();

    public TerminalPaneContext ActivePane => Panes[ActivePaneId];
}

public partial class TerminalWorkspaceWindow : Window
{
    private readonly TerminalsConfig _config;
    private readonly string _workspaceName;
    private readonly string? _startupDirectoryOverride;
    private readonly ISecretStorage? _secrets;
    private readonly ITerminalDependencyService? _deps;

    private readonly List<TerminalTabContext> _tabs = new();
    private readonly TerminalFindViewModel _find;
    private readonly Action<TerminalsConfig>? _persistProfiles;

    private Point _dragStart;
    private TabItem? _dragCandidate;

    public TerminalsConfig Config => _config;

    /// <param name="persistProfiles">
    /// Invoked after a tab is renamed or reordered, for callers that own the backing Link and
    /// can save the change. Callers that build a throwaway config can leave it null.
    /// </param>
    public TerminalWorkspaceWindow(
        TerminalsConfig config,
        string workspaceName,
        string? startupDirectoryOverride = null,
        Action<TerminalsConfig>? persistProfiles = null)
    {
        _config = config;
        _workspaceName = workspaceName;
        _startupDirectoryOverride = startupDirectoryOverride;
        _persistProfiles = persistProfiles;
        _secrets = TryGetService<ISecretStorage>();
        _deps = TryGetService<ITerminalDependencyService>();

        InitializeComponent();
        Title = $"WinWork Terminal: {workspaceName}";

        _find = new TerminalFindViewModel(GetSearchTargets);
        _find.FocusRequested += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
        {
            FindTextBox.Focus();
            FindTextBox.SelectAll();
        }));
        FindBar.DataContext = _find;

        PreviewKeyDown += OnWindowPreviewKeyDown;
        SourceInitialized += (_, _) => DwmBackdrop.TryEnableMica(this);
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private static T? TryGetService<T>() where T : class
    {
        try
        {
            if (Application.Current is App app)
                return app.Services?.GetService(typeof(T)) as T;
        }
        catch { }
        return null;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var profiles = _config.Profiles.OrderBy(p => p.Order).ToList();
        var pending = new List<TerminalTabContext>();
        foreach (var profile in profiles.Take(_config.MaxAutoOpenTabs))
            pending.Add(AddTab(profile, startSession: false));

        AddNewTabButton();

        // Select the first real tab rather than leaving selection on whatever was added last.
        if (pending.Count > 0)
            TabStrip.SelectedItem = pending[0].Tab;

        foreach (var context in pending)
            await StartSessionAsync(context.ActivePane);
    }

    // Note: this window deliberately keeps its own dark chrome rather than calling
    // WindowStylingHelper.ApplyConsistentStyling — that helper lightens the title bar and tab
    // strip, which makes the selected tab's white label unreadable.

    // ── Tab construction ───────────────────────────────────────────────────

    private TerminalTabContext AddTab(TerminalProfile profile, bool startSession = true)
    {
        var dot = new TextBlock
        {
            Text = "○",
            Foreground = Brushes.Gray,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var label = new TextBlock
        {
            Text = profile.Name,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var closeButton = new Button
        {
            Content = "✕",
            FontSize = 10,
            Width = 16,
            Height = 16,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            ToolTip = "Close terminal (Ctrl+Shift+W)",
        };

        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(dot);
        header.Children.Add(label);
        header.Children.Add(closeButton);

        var paneHost = new TerminalPaneHost();
        var tab = new TabItem { Header = header, Content = paneHost };

        var context = new TerminalTabContext
        {
            Tab = tab,
            PaneHost = paneHost,
            StatusDot = dot,
            TitleLabel = label,
        };

        var paneId = Guid.NewGuid().ToString();
        var paneContext = CreatePaneContext(context, paneId, profile);
        context.PaneRoot = TerminalPaneTree.CreateSingle(paneId);
        context.Panes[paneId] = paneContext;
        context.ActivePaneId = paneId;
        RebuildPaneHost(context);

        closeButton.Click += (_, _) => CloseTab(context);
        header.MouseLeftButtonDown += (s, e) => OnTabHeaderMouseDown(context, e);
        header.MouseMove += (s, e) => OnTabHeaderMouseMove(context, e);
        tab.Drop += (s, e) => OnTabDrop(context, e);
        tab.DragOver += (s, e) => e.Effects = DragDropEffects.Move;

        paneHost.SplitRatioChanged += (split, ratio) =>
            context.PaneRoot = TerminalPaneTree.SetRatio(context.PaneRoot, split, ratio);

        _tabs.Add(context);
        InsertTabBeforeAddButton(tab);
        TabStrip.SelectedItem = tab;

        if (startSession)
            _ = StartSessionAsync(paneContext);

        return context;
    }

    /// <summary>Builds one pane's chrome (terminal, error text, reconnect button, loading overlay).</summary>
    private TerminalPaneContext CreatePaneContext(TerminalTabContext tab, string paneId, TerminalProfile profile)
    {
        var pane = new TerminalPane();
        pane.Terminal.Appearance = TerminalAppearanceResolver.Resolve(profile.Appearance, _config.DefaultAppearance);

        var errorText = new TextBlock
        {
            Foreground = Brushes.IndianRed,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(16),
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed,
        };
        var reconnectButton = new Button
        {
            Content = "↻ Reconnect",
            Visibility = Visibility.Collapsed,
            Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x7D, 0xD2)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
        };
        var loadingOverlay = BuildLoadingOverlay();

        // Transparent, not the workspace's usual dark solid: a profile with Opacity < 1 needs the
        // Mica backdrop (enabled on the window itself) to actually show through here.
        var innerGrid = new Grid { Background = Brushes.Transparent };
        innerGrid.Children.Add(pane);
        innerGrid.Children.Add(errorText);
        innerGrid.Children.Add(reconnectButton);
        innerGrid.Children.Add(loadingOverlay);

        // A Border, not a bare Grid: BorderBrush/Thickness is how the active pane gets a focus
        // highlight once a tab has more than one (see UpdatePaneFocusBorders).
        var root = new Border { BorderThickness = new Thickness(0), BorderBrush = Brushes.Transparent, Child = innerGrid };

        var context = new TerminalPaneContext
        {
            PaneId = paneId,
            Tab = tab,
            Profile = profile,
            Pane = pane,
            Root = root,
            ErrorText = errorText,
            ReconnectButton = reconnectButton,
            LoadingOverlay = loadingOverlay,
        };

        reconnectButton.Click += (_, _) => _ = ReconnectAsync(context);
        pane.Terminal.ContextMenu = BuildTerminalContextMenu(context);
        pane.Terminal.ViewChanged += (_, _) => _find.Invalidate();
        pane.Terminal.GotFocus += (_, _) => OnPaneGotFocus(context);
        pane.Terminal.Disconnected += (_, args) => OnTerminalDisconnected(context, args);

        return context;
    }

    private static void RebuildPaneHost(TerminalTabContext tab) =>
        tab.PaneHost.Render(tab.PaneRoot, paneId => tab.Panes[paneId].Root);

    /// <summary>
    /// The house loading spinner (matches DockSearchResultsWindow/TaskbarSearchBar): a static ring
    /// plus a dashed ring spun by a looping RotateTransform, over a translucent scrim so the pane
    /// underneath doesn't show as a blank black rectangle while the shell process starts.
    /// </summary>
    private static Border BuildLoadingOverlay()
    {
        var rotation = new RotateTransform();

        var track = new Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)), StrokeThickness = 2 };
        var spinner = new Ellipse
        {
            Stroke = Brushes.White,
            StrokeThickness = 2,
            StrokeDashArray = new DoubleCollection { 3, 9 },
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = rotation,
        };
        spinner.Loaded += (_, _) => rotation.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.8)) { RepeatBehavior = RepeatBehavior.Forever });

        var ring = new Grid { Width = 22, Height = 22, HorizontalAlignment = HorizontalAlignment.Center };
        ring.Children.Add(track);
        ring.Children.Add(spinner);

        var label = new TextBlock
        {
            Text = "Starting shell…",
            Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
        };

        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(ring);
        stack.Children.Add(label);

        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)),
            Visibility = Visibility.Collapsed,
            Child = stack,
        };
    }

    private ContextMenu BuildTerminalContextMenu(TerminalPaneContext context)
    {
        var menu = new ContextMenu();
        if (TryFindResource("DarkContextMenuStyle") is Style darkStyle)
            menu.Style = darkStyle;

        var copy = new MenuItem { Header = "Copy\tCtrl+Shift+C" };
        copy.Click += (_, _) => context.Terminal.CopySelection();

        var paste = new MenuItem { Header = "Paste\tCtrl+Shift+V" };
        paste.Click += (_, _) => context.Terminal.PasteFromClipboard();

        var selectAll = new MenuItem { Header = "Select All\tCtrl+Shift+A" };
        selectAll.Click += (_, _) => context.Terminal.SelectAll();

        var find = new MenuItem { Header = "Find…\tCtrl+Shift+F" };
        find.Click += (_, _) => OpenFind();

        var splitRight = new MenuItem { Header = "Split Right\tCtrl+Shift+D" };
        splitRight.Click += (_, _) => { context.Tab.ActivePaneId = context.PaneId; SplitActivePane(SplitOrientation.Vertical); };

        var splitDown = new MenuItem { Header = "Split Down\tCtrl+Shift+E" };
        splitDown.Click += (_, _) => { context.Tab.ActivePaneId = context.PaneId; SplitActivePane(SplitOrientation.Horizontal); };

        var closePane = new MenuItem { Header = "Close Pane\tCtrl+Shift+W" };
        closePane.Click += (_, _) => ClosePane(context.Tab, context.PaneId);

        menu.Items.Add(copy);
        menu.Items.Add(paste);
        menu.Items.Add(selectAll);
        menu.Items.Add(new Separator());
        menu.Items.Add(splitRight);
        menu.Items.Add(splitDown);
        menu.Items.Add(closePane);
        menu.Items.Add(new Separator());

        // Meaningful only for a local shell: the PEB read that backs this only ever sees the
        // local ssh.exe process's own directory for an SSH tab, never the remote one.
        if (context.Profile.Mode == TerminalProfileMode.Local)
        {
            var newTabSameDir = new MenuItem { Header = "New Tab, Same Directory" };
            newTabSameDir.Click += (_, _) => OpenTabInSameDirectory(context);
            menu.Items.Add(newTabSameDir);
        }

        menu.Items.Add(find);
        return menu;
    }

    /// <summary>
    /// Mac Cmd+T-style "new tab here": opens a fresh tab for the same profile, starting in
    /// whatever directory the source pane's shell is currently in. Best-effort — a shell that
    /// doesn't track its own Win32 current directory (PowerShell/pwsh, notably) falls back to the
    /// profile's configured startup directory instead of guessing wrong.
    /// </summary>
    private void OpenTabInSameDirectory(TerminalPaneContext sourcePane)
    {
        string? processCwd = null;
        try { processCwd = sourcePane.Session?.TryGetWorkingDirectory(); } catch { }

        var resolvedDir = TerminalCwdResolver.Resolve(processCwd, oscReportedCwd: null, sourcePane.Profile.Local?.StartupDirectory);
        AddTab(CloneProfileWithStartupDirectory(sourcePane.Profile, resolvedDir));
    }

    /// <summary>A throwaway copy for "new tab here" — never touches the saved profile or _config.Profiles.</summary>
    private static TerminalProfile CloneProfileWithStartupDirectory(TerminalProfile source, string? startupDirectory) => new()
    {
        Id = Guid.NewGuid().ToString(),
        Name = source.Name,
        Mode = source.Mode,
        Order = source.Order,
        Ssh = source.Ssh,
        Local = new LocalProfileConfig
        {
            Shell = source.Local?.Shell ?? LocalShell.PowerShell,
            StartupDirectory = startupDirectory ?? source.Local?.StartupDirectory,
            StartupCommand = source.Local?.StartupCommand,
        },
        ServerLinkId = source.ServerLinkId,
        StartupCommand = source.StartupCommand,
        CredentialKey = source.CredentialKey,
        Appearance = source.Appearance,
    };

    // ── The trailing "+" tab ───────────────────────────────────────────────

    private TabItem? _addTabButton;

    private void AddNewTabButton()
    {
        _addTabButton = new TabItem
        {
            Header = new TextBlock { Text = "＋", Foreground = Brushes.White, FontSize = 13 },
            IsEnabled = true,
            ToolTip = "Open another terminal",
        };
        TabStrip.Items.Add(_addTabButton);
        TabStrip.SelectionChanged += OnTabSelectionChanged;
    }

    private void InsertTabBeforeAddButton(TabItem tab)
    {
        int index = _addTabButton != null ? TabStrip.Items.IndexOf(_addTabButton) : -1;
        if (index >= 0)
            TabStrip.Items.Insert(index, tab);
        else
            TabStrip.Items.Add(tab);
    }

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(TabStrip.SelectedItem, _addTabButton)) return;

        // The "+" tab is a button, not a page: bounce selection back and open a picker.
        var previous = e.RemovedItems.Count > 0 ? e.RemovedItems[0] as TabItem : null;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            TabStrip.SelectedItem = previous ?? _tabs.FirstOrDefault()?.Tab;
            PromptForNewTab();
        }));
    }

    private void PromptForNewTab()
    {
        var profiles = _config.Profiles.OrderBy(p => p.Order).ToList();
        if (profiles.Count == 0)
        {
            MessageBox.Show(this, "This workspace has no terminal profiles configured.",
                "New Terminal", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // A single profile needs no prompt — just open another instance of it.
        if (profiles.Count == 1)
        {
            AddTab(profiles[0]);
            return;
        }

        // Otherwise offer the profiles as a menu hanging off the "+" tab.
        var menu = new ContextMenu { PlacementTarget = _addTabButton, IsOpen = false };
        if (TryFindResource("DarkContextMenuStyle") is Style darkStyle)
            menu.Style = darkStyle;

        foreach (var profile in profiles)
        {
            var item = new MenuItem { Header = profile.Name };
            var captured = profile;
            item.Click += (_, _) => AddTab(captured);
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    // ── Close / rename / reorder ───────────────────────────────────────────

    private void CloseTab(TerminalTabContext context)
    {
        foreach (var pane in context.Panes.Values)
        {
            pane.Terminal.Detach();
            try { pane.Session?.Dispose(); } catch { }
        }
        context.Panes.Clear();

        _tabs.Remove(context);
        TabStrip.Items.Remove(context.Tab);

        // Never leave the "+" tab selected — it is a button, not a page.
        if (ReferenceEquals(TabStrip.SelectedItem, _addTabButton) || TabStrip.SelectedItem == null)
            TabStrip.SelectedItem = _tabs.LastOrDefault()?.Tab;

        _find.Invalidate();
    }

    /// <summary>Ctrl+Shift+W: closes just the active pane when its tab has more than one, else the tab.</summary>
    private void CloseActiveTab()
    {
        var active = ActiveTab();
        if (active == null) return;

        if (active.Panes.Count > 1)
            ClosePane(active, active.ActivePaneId);
        else
            CloseTab(active);
    }

    // ── Split panes ──────────────────────────────────────────────────────────

    private void SplitActivePane(SplitOrientation orientation)
    {
        var tab = ActiveTab();
        if (tab == null) return;

        var sourcePane = tab.ActivePane;
        var newPaneId = Guid.NewGuid().ToString();
        var newPaneContext = CreatePaneContext(tab, newPaneId, sourcePane.Profile);

        tab.PaneRoot = TerminalPaneTree.Split(tab.PaneRoot, tab.ActivePaneId, newPaneId, orientation);
        tab.Panes[newPaneId] = newPaneContext;
        RebuildPaneHost(tab);

        tab.ActivePaneId = newPaneId;
        tab.TitleLabel.Text = newPaneContext.Profile.Name;
        UpdatePaneFocusBorders(tab);
        _find.Invalidate();

        _ = StartSessionAsync(newPaneContext);
        newPaneContext.Terminal.Focus();
    }

    private void ClosePane(TerminalTabContext tab, string paneId)
    {
        if (!tab.Panes.TryGetValue(paneId, out var pane)) return;

        pane.Terminal.Detach();
        try { pane.Session?.Dispose(); } catch { }

        var newRoot = TerminalPaneTree.Close(tab.PaneRoot, paneId);
        tab.Panes.Remove(paneId);

        if (newRoot == null)
        {
            // That was the tab's last pane — Panes is already empty, so CloseTab's own
            // disposal loop below has nothing left to dispose a second time.
            CloseTab(tab);
            return;
        }

        tab.PaneRoot = newRoot;
        RebuildPaneHost(tab);

        if (tab.ActivePaneId == paneId)
        {
            var nextId = TerminalPaneTree.Leaves(tab.PaneRoot)[0];
            tab.ActivePaneId = nextId;
            tab.TitleLabel.Text = tab.Panes[nextId].Profile.Name;
        }

        RefreshTabDot(tab);
        UpdatePaneFocusBorders(tab);
        _find.Invalidate();
        tab.ActivePane.Terminal.Focus();
    }

    private void MoveFocusToAdjacentPane(bool forward)
    {
        var tab = ActiveTab();
        if (tab == null || tab.Panes.Count <= 1) return;

        var targetId = forward
            ? TerminalPaneTree.NextLeaf(tab.PaneRoot, tab.ActivePaneId)
            : TerminalPaneTree.PreviousLeaf(tab.PaneRoot, tab.ActivePaneId);
        if (targetId == null) return;

        // The GotFocus handler (OnPaneGotFocus) takes care of ActivePaneId, the dot, the title,
        // and the focus border once the control actually receives focus.
        tab.Panes[targetId].Terminal.Focus();
    }

    private void OnPaneGotFocus(TerminalPaneContext pane)
    {
        if (pane.Tab.ActivePaneId == pane.PaneId) return;

        pane.Tab.ActivePaneId = pane.PaneId;
        pane.Tab.TitleLabel.Text = pane.Profile.Name;
        RefreshTabDot(pane.Tab);
        UpdatePaneFocusBorders(pane.Tab);
    }

    private static void UpdatePaneFocusBorders(TerminalTabContext tab)
    {
        bool multiPane = tab.Panes.Count > 1;
        foreach (var pane in tab.Panes.Values)
        {
            bool active = multiPane && pane.PaneId == tab.ActivePaneId;
            pane.Root.BorderThickness = new Thickness(active ? 2 : 0);
            pane.Root.BorderBrush = active ? new SolidColorBrush(Color.FromRgb(0x5B, 0x9B, 0xD5)) : Brushes.Transparent;
        }
    }

    private void OnTabHeaderMouseDown(TerminalTabContext context, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            RenameTab(context);
            e.Handled = true;
            return;
        }

        _dragStart = e.GetPosition(this);
        _dragCandidate = context.Tab;
    }

    private void OnTabHeaderMouseMove(TerminalTabContext context, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate != context.Tab) return;

        var current = e.GetPosition(this);
        if (Math.Abs(current.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        DragDrop.DoDragDrop(context.Tab, context.Tab, DragDropEffects.Move);
        _dragCandidate = null;
    }

    private void OnTabDrop(TerminalTabContext target, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(TabItem)) is not TabItem dragged || ReferenceEquals(dragged, target.Tab))
            return;

        int targetIndex = TabStrip.Items.IndexOf(target.Tab);
        if (targetIndex < 0) return;

        TabStrip.Items.Remove(dragged);
        TabStrip.Items.Insert(targetIndex, dragged);
        TabStrip.SelectedItem = dragged;

        ReorderContextsToMatchTabs();
        PersistProfileOrder();
        e.Handled = true;
    }

    private void ReorderContextsToMatchTabs()
    {
        var ordered = new List<TerminalTabContext>();
        foreach (var item in TabStrip.Items)
        {
            var match = _tabs.FirstOrDefault(t => ReferenceEquals(t.Tab, item));
            if (match != null) ordered.Add(match);
        }

        if (ordered.Count != _tabs.Count) return;
        _tabs.Clear();
        _tabs.AddRange(ordered);
    }

    private void RenameTab(TerminalTabContext context)
    {
        var activePane = context.ActivePane;
        var name = ThemedInputDialog.Prompt(this, "Rename Terminal", "Tab name:", activePane.Profile.Name);
        if (string.IsNullOrWhiteSpace(name)) return;

        activePane.Profile.Name = name.Trim();
        context.TitleLabel.Text = activePane.Profile.Name;
        PersistProfiles();
    }

    private void PersistProfileOrder()
    {
        for (int i = 0; i < _tabs.Count; i++)
            PrimaryPane(_tabs[i]).Profile.Order = i;

        PersistProfiles();
    }

    /// <summary>
    /// The pane whose profile determines this tab's auto-open order — the first one created
    /// (visual order), not necessarily the currently focused one. Split-created panes are
    /// runtime-only and never auto-opened, so only this one's Order is meaningful.
    /// </summary>
    private static TerminalPaneContext PrimaryPane(TerminalTabContext tab) =>
        tab.Panes[TerminalPaneTree.Leaves(tab.PaneRoot)[0]];

    private void PersistProfiles()
    {
        try { _persistProfiles?.Invoke(_config); }
        catch (Exception ex) { FileLogger.Log($"Failed to persist terminal profiles: {ex.Message}"); }
    }

    // ── Find ───────────────────────────────────────────────────────────────

    private IReadOnlyList<TerminalSearchTarget> GetSearchTargets()
    {
        // The active tab comes first: a single-tab search always means "this terminal".
        var active = ActiveTab();
        var ordered = new List<TerminalTabContext>();
        if (active != null) ordered.Add(active);
        ordered.AddRange(_tabs.Where(t => !ReferenceEquals(t, active)));

        var targets = new List<TerminalSearchTarget>();
        foreach (var tab in ordered)
        {
            // One target per pane, titled "Profile" or "Profile (2)" for a second pane sharing
            // the same profile — the common case after a Ctrl+Shift+D/E split.
            var nameCounts = new Dictionary<string, int>();
            foreach (var paneId in TerminalPaneTree.Leaves(tab.PaneRoot))
            {
                var pane = tab.Panes[paneId];
                var count = nameCounts.TryGetValue(pane.Profile.Name, out var n) ? n + 1 : 1;
                nameCounts[pane.Profile.Name] = count;
                var title = count == 1 ? pane.Profile.Name : $"{pane.Profile.Name} ({count})";

                var capturedTab = tab;
                var capturedPaneId = paneId;
                targets.Add(new TerminalSearchTarget(title, pane.Terminal, () => ActivatePane(capturedTab, capturedPaneId)));
            }
        }
        return targets;
    }

    private void ActivatePane(TerminalTabContext tab, string paneId)
    {
        TabStrip.SelectedItem = tab.Tab;
        tab.Panes[paneId].Terminal.Focus();
    }

    private TerminalTabContext? ActiveTab() =>
        _tabs.FirstOrDefault(t => ReferenceEquals(t.Tab, TabStrip.SelectedItem)) ?? _tabs.FirstOrDefault();

    private void OpenFind()
    {
        _find.Invalidate();
        _find.Open();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift);

        // PreviewKeyDown tunnels from the window down, so these are claimed before the terminal
        // control can swallow them as control characters.
        if (ctrl && shift && e.Key == Key.F)
        {
            OpenFind();
            e.Handled = true;
            return;
        }

        if (ctrl && shift && e.Key == Key.W)
        {
            CloseActiveTab();
            e.Handled = true;
            return;
        }

        if (ctrl && shift && e.Key == Key.D)
        {
            SplitActivePane(SplitOrientation.Vertical);
            e.Handled = true;
            return;
        }

        if (ctrl && shift && e.Key == Key.E)
        {
            SplitActivePane(SplitOrientation.Horizontal);
            e.Handled = true;
            return;
        }

        // Alt+Arrow moves focus between panes. WPF routes a key pressed while Alt is held as a
        // "system key" — the real key lands in e.SystemKey, not e.Key — so both are checked.
        var altOnly = Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Alt;
        if (altOnly && (e.Key == Key.Right || e.SystemKey == Key.Right))
        {
            MoveFocusToAdjacentPane(forward: true);
            e.Handled = true;
            return;
        }
        if (altOnly && (e.Key == Key.Left || e.SystemKey == Key.Left))
        {
            MoveFocusToAdjacentPane(forward: false);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && _find.IsOpen && FindTextBox.IsKeyboardFocusWithin)
        {
            _find.Close();
            ActiveTab()?.ActivePane.Terminal.Focus();
            e.Handled = true;
        }
    }

    private void FindTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                if (Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift))
                    _find.FindPreviousCommand.Execute(null);
                else
                    _find.FindNextCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Escape:
                _find.Close();
                ActiveTab()?.ActivePane.Terminal.Focus();
                e.Handled = true;
                break;
        }
    }

    // ── Session lifecycle ──────────────────────────────────────────────────

    private async Task StartSessionAsync(TerminalPaneContext context)
    {
        SetPaneDot(context, TerminalDotState.Starting);
        ShowLoading(context, visible: true);

        try
        {
            var (session, credentialSecret) = await CreateSessionAsync(context.Profile);
            context.Session = session;

            ShowError(context, null);
            ShowReconnect(context, visible: false);
            SetPaneDot(context, TerminalDotState.Connected);
            ShowLoading(context, visible: false);

            session.Exited += (_, args) => Dispatcher.BeginInvoke(new Action(() => OnSessionExited(context, args)));

            context.Terminal.AttachSession(session, credentialSecret);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, $"Terminal workspace start failed for profile '{context.Profile.Name}' in workspace '{_workspaceName}'");
            ShowError(context, $"Error starting session: {ex.Message}");
            SetPaneDot(context, TerminalDotState.Idle);
            ShowLoading(context, visible: false);
            ShowReconnect(context, visible: true);
        }
    }

    /// <summary>
    /// Surfaces a shell that died on its own. A startup failure such as 0xC0000142 keeps the
    /// process alive behind Windows' own error dialog, so this can arrive well after the pane
    /// was marked connected — without it the pane just sits there black.
    /// </summary>
    private void OnSessionExited(TerminalPaneContext context, TerminalExitedEventArgs args)
    {
        SetPaneDot(context, TerminalDotState.Idle);
        ShowLoading(context, visible: false);
        if (args.IsAbnormal)
        {
            FileLogger.Log($"Terminal profile '{context.Profile.Name}' exited: 0x{args.ExitCode:X8}");
            ShowError(context, args.Description);
        }
        ShowReconnect(context, visible: true);
    }

    /// <summary>
    /// Subscribed once per pane (in CreatePaneContext), not per session start — TerminalControl
    /// itself is reused across reconnects, so re-subscribing here on every StartSessionAsync call
    /// would pile up one more handler per reconnect.
    /// </summary>
    private void OnTerminalDisconnected(TerminalPaneContext context, TerminalDisconnectedEventArgs args)
    {
        FileLogger.Log($"Terminal profile '{context.Profile.Name}' disconnected from workspace '{_workspaceName}'.");
        SetPaneDot(context, TerminalDotState.Idle);
        ShowLoading(context, visible: false);
        if (!string.IsNullOrEmpty(args.Reason))
            ShowError(context, args.Reason);
        ShowReconnect(context, visible: true);
    }

    private async Task ReconnectAsync(TerminalPaneContext context)
    {
        ShowReconnect(context, visible: false);
        ShowError(context, null);

        context.Terminal.Detach();
        try { context.Session?.Dispose(); } catch { }
        context.Session = null;

        await StartSessionAsync(context);
    }

    private async Task<(ConPtySessionService Session, string? CredentialSecret)> CreateSessionAsync(TerminalProfile profile)
    {
        if (profile.Mode == TerminalProfileMode.ServerRef)
            profile = await ResolveServerRefAsync(profile);

        if (profile.Mode == TerminalProfileMode.SSH)
        {
            if (_deps == null)
                throw new InvalidOperationException("Terminal dependency service not available.");

            var launcher = new SshSessionLauncher(_deps);
            var session = await launcher.LaunchAsync(profile.Ssh!);

            string? secret = null;
            var credKey = profile.Ssh?.CredentialKey;
            if (credKey != null && _secrets != null)
                secret = await _secrets.RetrieveAsync(credKey);

            return (session, secret);
        }
        else
        {
            var local = profile.Local ?? new LocalProfileConfig();
            var effectiveLocal = new LocalProfileConfig
            {
                Shell = local.Shell,
                StartupDirectory = local.StartupDirectory,
                StartupCommand = local.StartupCommand ?? profile.StartupCommand
            };
            // Resolve to a concrete executable path, skipping the Microsoft Store
            // "App Execution Alias" stubs (…\WindowsApps\pwsh.exe) that fail with
            // 0xC0000142 when launched with a custom environment block. Falls back to
            // Windows PowerShell when PowerShell 7 isn't installed.
            var exe = ShellPathResolver.Resolve(
                effectiveLocal.Shell,
                Environment.GetEnvironmentVariable,
                System.IO.File.Exists);
            var workDir = _startupDirectoryOverride ?? effectiveLocal.StartupDirectory;
            var cmdLine = BuildLocalCommandLine(exe, effectiveLocal);
            var sanitizeDotnetEnvironment = ShouldSanitizeDotnetEnvironment(effectiveLocal.Shell);

            FileLogger.Log(
                $"Terminal workspace launching local profile '{profile.Name}' in workspace '{_workspaceName}'. Shell={effectiveLocal.Shell}, Exe={exe}, WorkingDirectory={workDir ?? "(null)"}, SanitizeDotnetEnvironment={sanitizeDotnetEnvironment}, CommandLine={cmdLine}");

            var session = new ConPtySessionService();
            session.Start(
                cmdLine,
                workDir,
                sanitizeDotnetEnvironment: sanitizeDotnetEnvironment,
                diagnosticLog: message => FileLogger.Log($"Terminal diagnostics: {message}"));
            FileLogger.Log($"Terminal workspace started local profile '{profile.Name}' with pid={session.ProcessId}.");
            return (session, null);
        }
    }

    private static string BuildLocalCommandLine(string exe, LocalProfileConfig local)
    {
        if (string.IsNullOrWhiteSpace(local.StartupCommand))
            return $"\"{exe}\"";

        return local.Shell switch
        {
            // cmd takes everything after /K as the command verbatim, and does not understand
            // backslash-escaped quotes — wrapping or escaping here would be echoed literally.
            LocalShell.Cmd => $"\"{exe}\" /K {local.StartupCommand}",
            LocalShell.Wsl => $"\"{exe}\" -e bash -lic \"{local.StartupCommand.Replace("\"", "\\\"")}\"",
            _ => $"\"{exe}\" -NoExit -Command \"{local.StartupCommand.Replace("\"", "\\\"")}\""
        };
    }

    private static bool ShouldSanitizeDotnetEnvironment(LocalShell shell) =>
        shell == LocalShell.PowerShell || shell == LocalShell.Pwsh;

    private static async Task<TerminalProfile> ResolveServerRefAsync(TerminalProfile profile)
    {
        if (Application.Current is not App app || app.Services == null)
            throw new InvalidOperationException("Service provider not available.");

        using var scope = app.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ILinkRepository>();
        return await ServerProfileResolver.ResolveAsync(profile, repo);
    }

    // ── Tab chrome helpers ─────────────────────────────────────────────────

    private static void ShowError(TerminalPaneContext context, string? message)
    {
        context.ErrorText.Text = message ?? string.Empty;
        context.ErrorText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Records a pane's connection state and, if it's the active pane, repaints the tab dot.</summary>
    private static void SetPaneDot(TerminalPaneContext pane, TerminalDotState state)
    {
        pane.DotState = state;
        if (pane.Tab.ActivePaneId == pane.PaneId)
            ApplyDotVisual(pane.Tab.StatusDot, state);
    }

    /// <summary>Repaints the tab dot from whichever pane is currently active — e.g. after a focus change.</summary>
    private static void RefreshTabDot(TerminalTabContext tab) => ApplyDotVisual(tab.StatusDot, tab.ActivePane.DotState);

    private static void ApplyDotVisual(TextBlock dot, TerminalDotState state)
    {
        dot.Text = state == TerminalDotState.Idle ? "○" : "●";
        dot.Foreground = state switch
        {
            TerminalDotState.Connected => Brushes.LimeGreen,
            TerminalDotState.Starting => new SolidColorBrush(Color.FromRgb(0xFF, 0xAA, 0x44)),
            _ => Brushes.Gray,
        };
    }

    private static void ShowReconnect(TerminalPaneContext context, bool visible) =>
        context.ReconnectButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    private static void ShowLoading(TerminalPaneContext context, bool visible) =>
        context.LoadingOverlay.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    private void OnClosed(object? sender, EventArgs e)
    {
        foreach (var context in _tabs)
        {
            foreach (var pane in context.Panes.Values)
            {
                pane.Terminal.Detach();
                try { pane.Session?.Dispose(); } catch { }
            }
        }
        _tabs.Clear();
    }
}
