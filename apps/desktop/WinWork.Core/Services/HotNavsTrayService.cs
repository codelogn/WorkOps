using System.Drawing;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Core.Utils;
using WinWork.Models;

namespace WinWork.Core.Services;

public class HotNavsTrayService : IDisposable
{
    private readonly IServiceProvider _serviceProvider;
    private NotifyIcon? _notifyIcon;
    private TrayChatSignal? _chatSignal;
    private int _chatWaiting;
    private Action? _openManager;
    private Action? _openHotclicksManager;
    private Action? _openMainWindow;
    private Action? _openQuickNotes;
    private Action? _openShareFiles;
    private Action? _openComputerChat;
    private Action? _openGlobalSearch;
    private Action? _openTools;
    private Action? _openSettings;
    private Action? _openTodaysLog;
    private Action? _openLogsDirectory;
    private ContextMenuStrip? _currentMenu;
    private DateTime _menuClosedTime = DateTime.MinValue;

    private System.Windows.Forms.Timer? _hoverTimer;
    private DateTime? _hoverStartedAt;
    private DateTime _lastTrayMouseMove = DateTime.MinValue;
    private DateTime? _outsideMenuSince;
    private bool _showMenuInProgress;
    private bool _clickRequestedWhileOpening;
    private bool _disposed;
    public static readonly TimeSpan HoverDwell = TimeSpan.FromMilliseconds(350);
    public static readonly TimeSpan HoverLeave = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan MenuLeaveDelay = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan MenuReopenDelay = TimeSpan.FromMilliseconds(300);

    // Cached menu: static structure is expensive to rebuild (link/hotnav queries),
    // so reuse it across opens until data changes, settings change, or the TTL expires.
    private ContextMenuStrip? _cachedMenu;
    private DateTime _menuCacheBuiltAt = DateTime.MinValue;
    private string _menuCacheColorHex = string.Empty;
    private int _menuCacheOpacity = -1;
    private volatile bool _menuCacheInvalidated;
    private ToolStripMenuItem? _controlBarToggleItem;
    public static readonly TimeSpan MenuCacheTtl = TimeSpan.FromSeconds(60);

    public HotNavsTrayService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Initialize the tray icon. Provide optional actions to open manager windows.
    /// </summary>
    public async Task InitializeAsync(Icon icon, Action? openManager = null, Action? openHotclicksManager = null, Action? openMainWindow = null, Action? openGlobalSearch = null, Action? openTools = null, Action? openSettings = null, Action? openTodaysLog = null, Action? openLogsDirectory = null, Action? openQuickNotes = null, Action? openShareFiles = null, Action? openComputerChat = null)
    {
        if (_notifyIcon != null)
            return;

        _openManager = openManager;
        _openHotclicksManager = openHotclicksManager;
        _openMainWindow = openMainWindow;
        _openQuickNotes = openQuickNotes;
        _openShareFiles = openShareFiles;
        _openComputerChat = openComputerChat;
        _openGlobalSearch = openGlobalSearch;
        _openTools = openTools;
        _openSettings = openSettings;
        _openTodaysLog = openTodaysLog;
        _openLogsDirectory = openLogsDirectory;

        // Invalidate the cached menu whenever links or apps change so the
        // WinWork / Hotclicks / Quick Launch sections stay fresh.
        var changeNotifier = _serviceProvider.GetService<IDataChangeNotifier>();
        if (changeNotifier != null)
        {
            changeNotifier.LinkChanged += (_, _) => _menuCacheInvalidated = true;
            changeNotifier.AppChanged += (_, _) => _menuCacheInvalidated = true;
        }

        _notifyIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "WorkOps - Hotnavs & Hotclicks",
            Visible = true
        };

        ShowChatWaiting(_chatWaiting); // Messages may have come before the icon was there.

        _hoverTimer = new System.Windows.Forms.Timer { Interval = 50 };
        _hoverTimer.Tick += async (_, _) => await OnHoverTimerTickAsync();
        _notifyIcon.MouseMove += (_, _) =>
        {
            if (_disposed || _currentMenu != null)
                return;

            var now = DateTime.Now;
            // Debounce movement within a single visit, not the dwell timer itself.
            if (!IsTrayHoverRecent(_hoverStartedAt, _lastTrayMouseMove, now))
                _hoverStartedAt = now;
            _lastTrayMouseMove = now;
            _hoverTimer.Start();
        };

        _notifyIcon.MouseClick += async (s, e) =>
        {
            ResetHover();
            if (e.Button == MouseButtons.Left)
            {
                // If menu just closed (within 300ms), ignore this click to prevent flicker
                if (DateTime.Now - _menuClosedTime < MenuReopenDelay)
                {
                    return;
                }
                
                // Close any existing menu first (don't dispose — the menu is cached for reuse)
                if (_currentMenu != null)
                {
                    _currentMenu.Close();
                    _currentMenu = null;
                    return; // Just close, don't reopen
                }
                
                await ShowMenuAsync();
            }
            else if (e.Button == MouseButtons.Right)
            {
                ShowContextMenu();
            }
        };
    }

    /// <summary>Moves the icon while so many chat messages wait to be opened; 0 puts it back. UI thread only.</summary>
    public void ShowChatWaiting(int count)
    {
        _chatWaiting = count;
        if (_disposed || _notifyIcon == null || count == 0 && _chatSignal == null) return;
        (_chatSignal ??= new(_notifyIcon)).Show(count);
    }

    /// <summary>
    /// Recursively styles a ToolStripMenuItem and all its children so every nested dropdown uses the dark theme.
    /// </summary>
    private static void StyleDropdownRecursive(ToolStripMenuItem item, Color menuColor, double opacity)
    {
        item.DropDownOpening += (s, e) =>
        {
            if (s is ToolStripMenuItem mi && mi.DropDown is ToolStripDropDownMenu dropdown)
            {
                dropdown.RenderMode = ToolStripRenderMode.Professional;
                dropdown.Renderer = new DarkToolStripRenderer(menuColor);
                dropdown.BackColor = menuColor;
                dropdown.ForeColor = Color.White;
                dropdown.ShowImageMargin = false;
                dropdown.Opacity = opacity;

                // Style any newly-added children that haven't been styled yet
                foreach (var child in dropdown.Items.OfType<ToolStripMenuItem>())
                {
                    StyleDropdownRecursive(child, menuColor, opacity);
                }
            }
        };
    }

    private async Task ShowMenuAsync(bool fromHover = false)
    {
        if (_disposed || _notifyIcon == null || _currentMenu != null ||
            DateTime.Now - _menuClosedTime < MenuReopenDelay)
            return;

        if (_showMenuInProgress)
        {
            // A click during a slow hover build takes ownership of that pending open.
            if (!fromHover)
                _clickRequestedWhileOpening = true;
            return;
        }

        _showMenuInProgress = true;
        _clickRequestedWhileOpening = false;
        try
        {
            // Load main app background color/opacity settings (same as all windows)
            var settingsService = _serviceProvider.GetService<ISettingsService>();
            string trayMenuColorHex = "#2B2D30"; // Default matches app windows
            int trayMenuOpacity = 95; // Default matches app windows
        
            bool openOnHover = settingsService == null ||
                (await settingsService.GetSettingAsync<bool>("TrayMenuOpenOnHover") ?? true);
            if (fromHover && !_clickRequestedWhileOpening && !openOnHover)
            {
                ResetHover();
                return;
            }

            if (settingsService != null)
            {
                trayMenuColorHex = await settingsService.GetBackgroundColorAsync();
                trayMenuOpacity = await settingsService.GetBackgroundOpacityAsync();
            }

            if (!IsMenuCacheValid(
                    _cachedMenu != null && !_cachedMenu.IsDisposed, _menuCacheInvalidated,
                    _menuCacheBuiltAt, DateTime.Now, MenuCacheTtl,
                    _menuCacheColorHex, trayMenuColorHex, _menuCacheOpacity, trayMenuOpacity))
            {
                _cachedMenu?.Dispose();
                _cachedMenu = await BuildMenuAsync(trayMenuColorHex, trayMenuOpacity);
                _menuCacheBuiltAt = DateTime.Now;
                _menuCacheColorHex = trayMenuColorHex;
                _menuCacheOpacity = trayMenuOpacity;
                _menuCacheInvalidated = false;
            }

            // Bar visibility can change between opens without invalidating the cache,
            // so always refresh the Show/Hide labels just before displaying.
            RefreshBarToggleLabels();

            // Menu construction can await I/O. Do not open after the pointer has left,
            // a click cancelled the hover, or the service was disposed in the meantime.
            if (_disposed || (fromHover && !_clickRequestedWhileOpening && !ShouldOpenOnHover(
                    openOnHover, false, _hoverStartedAt, _lastTrayMouseMove,
                    _menuClosedTime, DateTime.Now)))
                return;

            _outsideMenuSince = null;
            ResetHover();
            _currentMenu = _cachedMenu;
            _cachedMenu!.Show(Cursor.Position);
            if (openOnHover)
                _hoverTimer?.Start();
        }
        catch (Exception ex)
        {
            // NotifyIcon and timer callbacks must not crash the desktop dispatcher.
            System.Diagnostics.Debug.WriteLine($"Unable to open tray menu: {ex}");
            _currentMenu = null;
            ResetHover();
        }
        finally
        {
            _showMenuInProgress = false;
            _clickRequestedWhileOpening = false;
            if (_disposed)
            {
                _cachedMenu?.Dispose();
                _cachedMenu = null;
            }
        }
    }

    private void ResetHover()
    {
        _hoverStartedAt = null;
        if (_currentMenu == null)
            _hoverTimer?.Stop();
    }

    private async Task OnHoverTimerTickAsync()
    {
        if (_disposed || _showMenuInProgress)
            return;

        var now = DateTime.Now;
        if (_currentMenu is { Visible: true } menu)
        {
            bool inside = IsPointerInsideMenus(Cursor.Position, GetVisibleMenuBounds(menu));
            _outsideMenuSince = inside ? null : _outsideMenuSince ?? now;
            if (ShouldCloseOnLeave(inside, _outsideMenuSince, now))
                menu.Close();
            return;
        }

        if (!IsTrayHoverRecent(_hoverStartedAt, _lastTrayMouseMove, now))
        {
            ResetHover();
            return;
        }

        if (ShouldOpenOnHover(true, false, _hoverStartedAt, _lastTrayMouseMove, _menuClosedTime, now))
            await ShowMenuAsync(fromHover: true);
    }

    // NotifyIcon has no MouseLeave. A gap in MouseMove events ends the visit.
    public static bool IsTrayHoverRecent(DateTime? startedAt, DateTime lastMove, DateTime now) =>
        startedAt.HasValue && now - lastMove < HoverLeave;

    public static bool ShouldOpenOnHover(
        bool enabled, bool menuOpenOrOpening, DateTime? startedAt,
        DateTime lastMove, DateTime closedAt, DateTime now) =>
        enabled && !menuOpenOrOpening &&
        IsTrayHoverRecent(startedAt, lastMove, now) &&
        now - startedAt!.Value >= HoverDwell &&
        now - closedAt >= MenuReopenDelay;

    public static bool ShouldCloseOnLeave(bool pointerInside, DateTime? outsideSince, DateTime now) =>
        !pointerInside && outsideSince.HasValue && now - outsideSince.Value >= MenuLeaveDelay;

    public static bool IsPointerInsideMenus(Point pointer, IEnumerable<Rectangle> visibleMenuBounds) =>
        visibleMenuBounds.Any(bounds => bounds.Contains(pointer));

    private static IEnumerable<Rectangle> GetVisibleMenuBounds(ToolStripDropDown menu)
    {
        if (!menu.Visible)
            yield break;

        yield return menu.Bounds;
        foreach (ToolStripMenuItem item in menu.Items.OfType<ToolStripMenuItem>())
        {
            // Do not instantiate unopened lazy dropdowns just to check their bounds.
            if (!item.HasDropDownItems || !item.DropDown.Visible)
                continue;
            foreach (var bounds in GetVisibleMenuBounds(item.DropDown))
                yield return bounds;
        }
    }

    /// <summary>
    /// Pure cache-validity check for the tray menu: valid only when a menu exists,
    /// no data change occurred, the TTL hasn't elapsed, and theme settings are unchanged.
    /// </summary>
    public static bool IsMenuCacheValid(
        bool hasCachedMenu, bool invalidated,
        DateTime builtAt, DateTime now, TimeSpan ttl,
        string cachedColorHex, string currentColorHex,
        int cachedOpacity, int currentOpacity)
    {
        if (!hasCachedMenu || invalidated)
            return false;
        if (now - builtAt >= ttl)
            return false;
        return cachedColorHex == currentColorHex && cachedOpacity == currentOpacity;
    }

    private void RefreshBarToggleLabels()
    {
        var barToggles = _serviceProvider.GetService<ITrayBarToggleService>();
        if (barToggles == null)
            return;

        try
        {
            if (_controlBarToggleItem != null)
                _controlBarToggleItem.Text = barToggles.IsControlBarVisible ? "🟰 Hide Dock" : "🟰 Show Dock";
        }
        catch { /* Toggle labels are cosmetic; never block the menu */ }
    }

    private async Task<ContextMenuStrip> BuildMenuAsync(string trayMenuColorHex, int trayMenuOpacity)
    {
        var menu = new ContextMenuStrip();

        // Parse hex color and apply opacity
        Color baseColor = ColorTranslator.FromHtml(trayMenuColorHex);
        int alpha = (int)(trayMenuOpacity / 100.0 * 255);
        Color menuColor = Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B);
        
        // Apply modern dark theme styling with custom colors
        menu.RenderMode = ToolStripRenderMode.Professional;
        menu.Renderer = new DarkToolStripRenderer(menuColor);
        menu.BackColor = menuColor;
        menu.ForeColor = Color.FromArgb(240, 240, 240);
        menu.ShowImageMargin = false;
        menu.AutoSize = true;
        menu.Padding = new Padding(4);
        menu.DropShadowEnabled = true;
        menu.Opacity = trayMenuOpacity / 100.0;

        // Add Hotnavs section
        var hotNavsHeader = new ToolStripMenuItem("📁 Hotnavs") 
        { 
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            ForeColor = Color.FromArgb(96, 165, 250),
            Padding = new Padding(8, 6, 8, 6)
        };
        
        // Style dropdown recursively (covers all nested children)
        StyleDropdownRecursive(hotNavsHeader, menuColor, trayMenuOpacity / 100.0);
        
        // Track close time (the open-menu reference is assigned by ShowMenuAsync)
        menu.Closed += (s, e) => 
        { 
            _currentMenu = null; 
            _menuClosedTime = DateTime.Now;
            _outsideMenuSince = null;
            ResetHover();
        };
        
        using (var scope = _serviceProvider.CreateScope())
        {
            var hotNavService = scope.ServiceProvider.GetRequiredService<IHotNavService>();
            var hotnavs = await hotNavService.GetAllAsync();
            foreach (var hv in hotnavs)
            {
                var hvItem = new ToolStripMenuItem(hv.Name);
                hvItem.Tag = hv;

                // When clicked, build a submenu of roots and lazy-expand into directory tree
                hvItem.DropDownOpening += async (s, e) =>
                {
                    if (hvItem.DropDownItems.Count == 0)
                    {
                        // Populate roots
                        foreach (var root in hv.Roots.OrderBy(r => r.SortOrder))
                        {
                            var rootItem = await CreatePathMenuItemAsync(root.Path, hv.IncludeFiles, hv.MaxDepth ?? 16);
                            hvItem.DropDownItems.Add(rootItem);
                        }
                    }
                };

                // Provide a placeholder click to open first root if any
                hvItem.Click += (s, e) =>
                {
                    var first = hv.Roots.OrderBy(r => r.SortOrder).FirstOrDefault();
                    if (first != null)
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(first.Path) { UseShellExecute = true }); } catch { }
                    }
                };

                hotNavsHeader.DropDownItems.Add(hvItem);
            }
        }
        menu.Items.Add(hotNavsHeader);

        // Add separator
        menu.Items.Add(new ToolStripSeparator());

        // Load all links once for WinWork tree, Quick Launch, and Main Menu sections.
        IReadOnlyList<Link>? flatLinks = null;
        ILookup<int?, Link>? childrenByParent = null;
        ILinkOpenerService? sharedLinkOpener = null;

        using (var scope = _serviceProvider.CreateScope())
        {
            var linkService = scope.ServiceProvider.GetService<WinWork.Core.Interfaces.ILinkService>();
            sharedLinkOpener = scope.ServiceProvider.GetService<ILinkOpenerService>();
            
            if (linkService != null && sharedLinkOpener != null)
            {
                try
                {
                    flatLinks = await linkService.GetAllLinksFlatAsync();
                    childrenByParent = LinkTreeBuilder.GroupByParentId(flatLinks);
                }
                catch
                {
                    flatLinks = null;
                    childrenByParent = null;
                }

                var winWorkHeader = new ToolStripMenuItem("🔗 WorkOps") 
                { 
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                    ForeColor = Color.FromArgb(96, 165, 250),
                    Padding = new Padding(8, 6, 8, 6)
                };
                
                StyleDropdownRecursive(winWorkHeader, menuColor, trayMenuOpacity / 100.0);
                
                try
                {
                    if (childrenByParent != null && sharedLinkOpener != null)
                    {
                        foreach (var link in childrenByParent[null].OrderBy(l => l.SortOrder))
                        {
                            winWorkHeader.DropDownItems.Add(
                                CreateLinkMenuItemFromLookup(link, childrenByParent, sharedLinkOpener));
                        }
                    }
                }
                catch { 
                    winWorkHeader.DropDownItems.Add(new ToolStripMenuItem("Error loading links") { Enabled = false });
                }
                menu.Items.Add(winWorkHeader);
                menu.Items.Add(new ToolStripSeparator());

                var hotclicksHeader = new ToolStripMenuItem("🔥 Hotclicks") 
                { 
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                    ForeColor = Color.FromArgb(96, 165, 250),
                    Padding = new Padding(8, 6, 8, 6)
                };
                
                StyleDropdownRecursive(hotclicksHeader, menuColor, trayMenuOpacity / 100.0);
                
                try
                {
                    var tagService = scope.ServiceProvider.GetService<ITagService>();
                    if (tagService != null)
                    {
                        await CreateHotclicksTagMenuAsync(hotclicksHeader, tagService, sharedLinkOpener);
                    }
                    else
                    {
                        hotclicksHeader.DropDownItems.Add(new ToolStripMenuItem("Tag service not available") { Enabled = false });
                    }
                }
                catch { 
                    hotclicksHeader.DropDownItems.Add(new ToolStripMenuItem("Error loading hotclicks") { Enabled = false });
                }
                menu.Items.Add(hotclicksHeader);
                menu.Items.Add(new ToolStripSeparator());
            }
        }

        // Add Global Search option if available
        if (_openGlobalSearch != null)
        {
            var globalSearchItem = new ToolStripMenuItem("🔍 Search WorkOps") 
            { 
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                ForeColor = Color.FromArgb(96, 165, 250),
                Padding = new Padding(8, 6, 8, 6)
            };
            globalSearchItem.Click += (s, e) => { _openGlobalSearch?.Invoke(); };
            menu.Items.Add(globalSearchItem);
            menu.Items.Add(new ToolStripSeparator());
        }

        if (_openTools != null)
        {
            var toolsItem = new ToolStripMenuItem("🛠️ Tools")
            {
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                ForeColor = Color.FromArgb(96, 165, 250),
                Padding = new Padding(8, 6, 8, 6)
            };
            toolsItem.Click += (s, e) => { _openTools?.Invoke(); };
            menu.Items.Add(toolsItem);
            menu.Items.Add(new ToolStripSeparator());
        }

        var hotNavsMgrItem = new ToolStripMenuItem("📁 Hotnavs Manager") { Padding = new Padding(8, 6, 8, 6) };
        hotNavsMgrItem.Click += (s, e) => { _openManager?.Invoke(); };
        menu.Items.Add(hotNavsMgrItem);

        if (_openHotclicksManager != null)
        {
            var hotclicksManagerItem = new ToolStripMenuItem("🔥 Hotclicks Manager") { Padding = new Padding(8, 6, 8, 6) };
            hotclicksManagerItem.Click += (s, e) => { _openHotclicksManager?.Invoke(); };
            menu.Items.Add(hotclicksManagerItem);
        }

        if (_openQuickNotes != null)
        {
            var quickNotesItem = new ToolStripMenuItem("Quick Notes") { Padding = new Padding(8, 6, 8, 6) };
            quickNotesItem.Click += (s, e) => _openQuickNotes?.Invoke();
            menu.Items.Add(quickNotesItem);
        }

        if (_openShareFiles != null)
        {
            var shareFilesItem = new ToolStripMenuItem("📡 Share files") { Padding = new Padding(8, 6, 8, 6) };
            shareFilesItem.Click += (s, e) => _openShareFiles?.Invoke();
            menu.Items.Add(shareFilesItem);
        }

        if (_openComputerChat != null)
        {
            var chatItem = new ToolStripMenuItem("💬 Computer chat") { Padding = new Padding(8, 6, 8, 6) };
            chatItem.Click += (s, e) => _openComputerChat?.Invoke();
            menu.Items.Add(chatItem);
        }

        if (_openMainWindow != null)
        {
            var mainWindowItem = new ToolStripMenuItem("🪟 Open Main Window") { Padding = new Padding(8, 6, 8, 6) };
            mainWindowItem.Click += (s, e) => { _openMainWindow?.Invoke(); };
            menu.Items.Add(mainWindowItem);
        }

        // Show/Hide toggles for the floating bars; labels are refreshed on every
        // menu open (see RefreshBarToggleLabels) since the menu itself is cached.
        var barToggles = _serviceProvider.GetService<ITrayBarToggleService>();
        if (barToggles != null)
        {
            _controlBarToggleItem = new ToolStripMenuItem("🟰 Show Dock") { Padding = new Padding(8, 6, 8, 6) };
            _controlBarToggleItem.Click += (s, e) => { try { barToggles.ToggleControlBar(); } catch { } };
            menu.Items.Add(_controlBarToggleItem);
        }

        // Quick Launch and Main Menu items (reuse the single flat link load above)
        if (flatLinks != null && sharedLinkOpener != null && childrenByParent != null)
        {
            try
            {
                var quickLaunchLinks = flatLinks
                    .Where(l => !string.IsNullOrWhiteSpace(l.TrayMenuPlacement)
                        && l.TrayMenuPlacement.Trim().Equals("QuickLaunch", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(l => l.SortOrder)
                    .ToList();

                if (quickLaunchLinks.Count > 0)
                {
                    var quickLaunchHeader = new ToolStripMenuItem("⚡ Quick Launch")
                    {
                        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                        ForeColor = Color.FromArgb(96, 165, 250),
                        Padding = new Padding(8, 6, 8, 6)
                    };
                    StyleDropdownRecursive(quickLaunchHeader, menuColor, trayMenuOpacity / 100.0);

                    foreach (var link in quickLaunchLinks)
                    {
                        quickLaunchHeader.DropDownItems.Add(
                            CreateLinkMenuItemFromLookup(link, childrenByParent, sharedLinkOpener));
                    }

                    menu.Items.Add(quickLaunchHeader);
                }

                var mainMenuLinks = flatLinks
                    .Where(l => !string.IsNullOrWhiteSpace(l.TrayMenuPlacement)
                        && l.TrayMenuPlacement.Trim().Equals("MainMenu", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(l => l.SortOrder)
                    .ToList();

                if (mainMenuLinks.Count > 0)
                {
                    menu.Items.Add(new ToolStripSeparator());
                    foreach (var link in mainMenuLinks)
                    {
                        menu.Items.Add(CreateLinkMenuItemFromLookup(link, childrenByParent, sharedLinkOpener));
                    }
                }
            }
            catch { /* Ignore errors loading tray placement items */ }
        }

        if (_openSettings != null)
        {
            var settingsMenuItem = new ToolStripMenuItem("⚙️ Settings") { Padding = new Padding(8, 6, 8, 6) };
            settingsMenuItem.Click += (s, e) => { _openSettings?.Invoke(); };
            menu.Items.Add(settingsMenuItem);
        }

        // Add Debug menu with "Open Today's Log" submenu
        var debugMenu = new ToolStripMenuItem("🐛 Debug");
        StyleDropdownRecursive(debugMenu, menuColor, trayMenuOpacity / 100.0);
        
        if (_openTodaysLog != null)
        {
            var openTodaysLogItem = new ToolStripMenuItem("Open Today's Log");
            openTodaysLogItem.Click += (s, e) => { _openTodaysLog?.Invoke(); };
            debugMenu.DropDownItems.Add(openTodaysLogItem);
        }
        
        if (_openLogsDirectory != null)
        {
            var openLogsDirItem = new ToolStripMenuItem("Open Logs Directory");
            openLogsDirItem.Click += (s, e) => { _openLogsDirectory?.Invoke(); };
            debugMenu.DropDownItems.Add(openLogsDirItem);
        }
        
        menu.Items.Add(debugMenu);

        var exitItem = new ToolStripMenuItem("✖️ Exit WorkOps") 
        { 
            ForeColor = Color.FromArgb(239, 68, 68),
            Padding = new Padding(8, 6, 8, 6)
        };
        exitItem.Click += (s, e) => { 
            _notifyIcon?.Dispose(); 
            // Exit the entire application process
            Environment.Exit(0);
        };
        menu.Items.Add(exitItem);

        return menu;
    }

    private void ShowContextMenu()
    {
        _ = ShowMenuAsync();
    }

    private async Task<ToolStripMenuItem> CreatePathMenuItemAsync(string path, bool includeFiles, int maxDepth)
    {
        var item = new ToolStripMenuItem(Path.GetFileName(path) != string.Empty ? Path.GetFileName(path) : path);
        try
        {
            if (!Directory.Exists(path))
            {
                item.Enabled = false;
                item.ToolTipText = "Path not found or inaccessible";
                return item;
            }

            // Add 'Open in Explorer' at top
            var openItem = new ToolStripMenuItem("Open in Explorer");
            openItem.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { } };
            item.DropDownItems.Add(openItem);
            item.DropDownItems.Add(new ToolStripSeparator());

            // Enumerate children lazily: add placeholder items that populate on DropDownOpening
            var dirs = Directory.EnumerateDirectories(path).OrderBy(d => d).ToList();
            var files = includeFiles ? Directory.EnumerateFiles(path).OrderBy(f => f).ToList() : new List<string>();

            foreach (var d in dirs)
            {
                var sub = new ToolStripMenuItem(Path.GetFileName(d)) { Tag = new { Path = d, Depth = 1 } };
                sub.DropDownOpening += async (s, e) => await PopulateSubMenuAsync(sub, d, includeFiles, 1, maxDepth);
                // Add left-click handler to open folder directly
                sub.Click += (s, e) => { 
                    try { 
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(d) { UseShellExecute = true }); 
                    } catch { } 
                };
                item.DropDownItems.Add(sub);
            }

            if (includeFiles)
            {
                foreach (var f in files)
                {
                    var fileItem = new ToolStripMenuItem(Path.GetFileName(f));
                    fileItem.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = true }); } catch { } };
                    item.DropDownItems.Add(fileItem);
                }
            }
        }
        catch (UnauthorizedAccessException)
        {
            item.Enabled = false;
            item.ToolTipText = "Access denied";
        }
        catch
        {
            item.Enabled = false;
        }

        return item;
    }

    private async Task PopulateSubMenuAsync(ToolStripMenuItem menuItem, string path, bool includeFiles, int currentDepth, int maxDepth)
    {
        try
        {
            if (!Directory.Exists(path))
                return;

            // If already populated, skip
            if (menuItem.DropDownItems.Count > 0)
                return;

            if (currentDepth >= maxDepth)
            {
                var open = new ToolStripMenuItem("Open in Explorer");
                open.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { } };
                menuItem.DropDownItems.Add(open);
                return;
            }

            var dirs = Directory.EnumerateDirectories(path).OrderBy(d => d).ToList();
            var files = includeFiles ? Directory.EnumerateFiles(path).OrderBy(f => f).ToList() : new List<string>();

            foreach (var d in dirs)
            {
                var child = new ToolStripMenuItem(Path.GetFileName(d));
                child.DropDownOpening += async (s, e) => await PopulateSubMenuAsync(child, d, includeFiles, currentDepth + 1, maxDepth);
                // Add left-click handler to open folder directly
                child.Click += (s, e) => { 
                    try { 
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(d) { UseShellExecute = true }); 
                    } catch { } 
                };
                menuItem.DropDownItems.Add(child);
            }

            if (includeFiles)
            {
                foreach (var f in files)
                {
                    var fi = new ToolStripMenuItem(Path.GetFileName(f));
                    fi.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = true }); } catch { } };
                    menuItem.DropDownItems.Add(fi);
                }
            }
        }
        catch (UnauthorizedAccessException)
        {
            menuItem.Enabled = false;
            menuItem.ToolTipText = "Access denied";
        }
        catch { menuItem.Enabled = false; }
    }

    private ToolStripMenuItem CreateLinkMenuItemFromLookup(
        Link link,
        ILookup<int?, Link> childrenByParent,
        ILinkOpenerService linkOpenerService)
    {
        var item = new ToolStripMenuItem(GetIconForLinkType(link.Type) + " " + link.Name);
        item.Tag = link;

        var children = childrenByParent[link.Id].OrderBy(l => l.SortOrder).ToList();
        var hasChildren = children.Count > 0;

        if (hasChildren)
        {
            item.DropDownOpening += (s, e) =>
            {
                if (item.DropDownItems.Count == 0)
                {
                    foreach (var child in children)
                    {
                        item.DropDownItems.Add(
                            CreateLinkMenuItemFromLookup(child, childrenByParent, linkOpenerService));
                    }

                    if (!string.IsNullOrWhiteSpace(link.Url))
                    {
                        var openParentItem = new ToolStripMenuItem("📂 Open This Folder");
                        openParentItem.Click += async (s2, e2) =>
                        {
                            try { await linkOpenerService.OpenAsync(link); } catch { }
                        };
                        item.DropDownItems.Insert(0, openParentItem);
                        item.DropDownItems.Insert(1, new ToolStripSeparator());
                    }
                }
            };
        }
        else
        {
            item.Click += async (s, e) =>
            {
                try { await linkOpenerService.OpenAsync(link); } catch { }
            };
        }

        return item;
    }

    private async Task<ToolStripMenuItem> CreateLinkMenuItemAsync(Link link, WinWork.Core.Interfaces.ILinkService linkService, ILinkOpenerService linkOpenerService)
    {
        var item = new ToolStripMenuItem(GetIconForLinkType(link.Type) + " " + link.Name);
        item.Tag = link;

        var children = await linkService.GetChildLinksAsync(link.Id);
        
        if (children.Any())
        {
            // This is a folder/container - create submenu with lazy loading
            item.DropDownOpening += async (s, e) =>
            {
                if (item.DropDownItems.Count == 0)
                {
                    foreach (var child in children.OrderBy(l => l.SortOrder))
                    {
                        var childItem = await CreateLinkMenuItemAsync(child, linkService, linkOpenerService);
                        item.DropDownItems.Add(childItem);
                    }

                    // If this folder link itself can be opened (has a URL/path), add an "Open" option at the top
                    if (!string.IsNullOrWhiteSpace(link.Url))
                    {
                        var openParentItem = new ToolStripMenuItem("📂 Open This Folder");
                        openParentItem.Click += async (s2, e2) =>
                        {
                            try
                            {
                                await linkOpenerService.OpenAsync(link);
                            }
                            catch { }
                        };
                        
                        // Insert at the top
                        item.DropDownItems.Insert(0, openParentItem);
                        item.DropDownItems.Insert(1, new ToolStripSeparator());
                    }
                }
            };
        }
        else
        {
            // This is a leaf link - set click handler to open it
            item.Click += async (s, e) =>
            {
                try
                {
                    await linkOpenerService.OpenAsync(link);
                }
                catch { }
            };
        }

        return item;
    }

    private async Task<ToolStripMenuItem> CreateHotclickLinkMenuItemAsync(Link link, ILinkOpenerService linkOpenerService)
    {
        var item = new ToolStripMenuItem(GetIconForLinkType(link.Type) + " " + link.Name);
        item.Tag = link;

        // Hotclick items are typically direct links (no children hierarchy needed for hotclicks)
        item.Click += async (s, e) =>
        {
            try
            {
                await linkOpenerService.OpenAsync(link);
            }
            catch { }
        };

        return item;
    }

    private async Task CreateHotclicksTagMenuAsync(ToolStripMenuItem hotclicksHeader, ITagService tagService, ILinkOpenerService linkOpenerService)
    {
        // Get all hotclick links
        using (var scope = _serviceProvider.CreateScope())
        {
            var linkService = scope.ServiceProvider.GetRequiredService<WinWork.Core.Interfaces.ILinkService>();
            var allLinks = await linkService.GetAllLinksAsync();
            var hotclickLinks = allLinks.Where(l => l.IsHotclick).ToList();

            if (!hotclickLinks.Any())
            {
                hotclicksHeader.DropDownItems.Add(new ToolStripMenuItem("No hotclick items") { Enabled = false });
                return;
            }

            // Group hotclick links by tags (similar to HotclicksViewModel logic)
            var tagGroups = new Dictionary<string, List<Link>>();

            foreach (var link in hotclickLinks)
            {
                var linkTags = GetTagsFromLink(link);

                if (linkTags.Any())
                {
                    foreach (var tag in linkTags)
                    {
                        if (!tagGroups.ContainsKey(tag))
                            tagGroups[tag] = new List<Link>();

                        tagGroups[tag].Add(link);
                    }
                }
                else
                {
                    // Add to "Untagged" category if no tags
                    const string untaggedKey = "Untagged";
                    if (!tagGroups.ContainsKey(untaggedKey))
                        tagGroups[untaggedKey] = new List<Link>();

                    tagGroups[untaggedKey].Add(link);
                }
            }

            // Create menu items for each tag
            foreach (var tagGroup in tagGroups.OrderBy(kvp => kvp.Key))
            {
                var tagName = tagGroup.Key;
                var linksInTag = tagGroup.Value;

                var tagMenuItem = new ToolStripMenuItem($"🏷️ {tagName}");
                
                // Add left-click behavior: open all links in this tag (like main window hotclicks)
                tagMenuItem.Click += async (s, e) =>
                {
                    foreach (var link in linksInTag)
                    {
                        try
                        {
                            await linkOpenerService.OpenAsync(link);
                        }
                        catch { }
                    }
                };
                
                // Add links under this tag as subitems for dropdown navigation
                foreach (var link in linksInTag.OrderBy(l => l.SortOrder))
                {
                    var linkItem = await CreateHotclickLinkMenuItemAsync(link, linkOpenerService);
                    tagMenuItem.DropDownItems.Add(linkItem);
                }

                // Add "Open All" option if there are multiple links (redundant but provides explicit option)
                if (linksInTag.Count > 1)
                {
                    tagMenuItem.DropDownItems.Add(new ToolStripSeparator());
                    var openAllItem = new ToolStripMenuItem("🚀 Open All");
                    openAllItem.Click += async (s, e) =>
                    {
                        foreach (var link in linksInTag)
                        {
                            try
                            {
                                await linkOpenerService.OpenAsync(link);
                            }
                            catch { }
                        }
                    };
                    tagMenuItem.DropDownItems.Add(openAllItem);
                }

                hotclicksHeader.DropDownItems.Add(tagMenuItem);
            }
        }
    }

    private List<string> GetTagsFromLink(Link link)
    {
        // Get tags from the LinkTags navigation property (similar to HotclicksViewModel)
        if (link.LinkTags == null || !link.LinkTags.Any())
            return new List<string>();

        return link.LinkTags
            .Where(lt => lt.Tag != null)
            .Select(lt => lt.Tag.Name)
            .Where(tagName => !string.IsNullOrWhiteSpace(tagName))
            .ToList();
    }

    private static string GetIconForLinkType(LinkType type) => type switch
    {
        LinkType.WebUrl => "🌐",
        LinkType.FilePath => "📄",
        LinkType.Folder => "📁",
        LinkType.FolderPath => "📂",
        LinkType.Application => "⚙️",
        LinkType.WindowsStoreApp => "📱",
        LinkType.SystemLocation => "🖥️",
        LinkType.Notes => "📝",
        LinkType.Terminal => "🖥️",
        _ => "🔗"
    };

    public void Dispose()
    {
        _disposed = true;
        _hoverTimer?.Stop();
        _hoverTimer?.Dispose();
        _hoverTimer = null;
        _currentMenu = null;
        _cachedMenu?.Dispose();
        _cachedMenu = null;
        _chatSignal?.Dispose();
        _chatSignal = null;
        _notifyIcon?.Dispose();
        _notifyIcon = null;
    }
}
