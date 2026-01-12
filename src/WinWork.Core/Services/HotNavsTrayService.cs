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
    private Action? _openManager;
    private Action? _openHotclicksManager;
    private Action? _openMainWindow;
    private Action? _openGlobalSearch;
    private Action? _openSettings;
    private Action? _openTodaysLog;
    private Action? _openLogsDirectory;
    private ContextMenuStrip? _currentMenu;
    private DateTime _menuClosedTime = DateTime.MinValue;

    public HotNavsTrayService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Initialize the tray icon. Provide optional actions to open manager windows.
    /// </summary>
    public async Task InitializeAsync(Icon icon, Action? openManager = null, Action? openHotclicksManager = null, Action? openMainWindow = null, Action? openGlobalSearch = null, Action? openSettings = null, Action? openTodaysLog = null, Action? openLogsDirectory = null)
    {
        if (_notifyIcon != null)
            return;

        _openManager = openManager;
        _openHotclicksManager = openHotclicksManager;
        _openMainWindow = openMainWindow;
        _openGlobalSearch = openGlobalSearch;
        _openSettings = openSettings;
        _openTodaysLog = openTodaysLog;
        _openLogsDirectory = openLogsDirectory;

        _notifyIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "WinWork - Hotnavs & Hotclicks",
            Visible = true
        };

        _notifyIcon.MouseClick += async (s, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                // If menu just closed (within 300ms), ignore this click to prevent flicker
                if ((DateTime.Now - _menuClosedTime).TotalMilliseconds < 300)
                {
                    return;
                }
                
                // Close any existing menu first
                if (_currentMenu != null)
                {
                    _currentMenu.Close();
                    _currentMenu.Dispose();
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

    private async Task ShowMenuAsync()
    {
        if (_notifyIcon == null)
            return;

        var menu = new ContextMenuStrip();
        
        // Load tray menu customization settings
        var settingsService = _serviceProvider.GetService<ISettingsService>();
        string trayMenuColorHex = "#1E1E1E"; // Default dark gray
        int trayMenuOpacity = 100; // Default fully opaque
        
        if (settingsService != null)
        {
            trayMenuColorHex = await settingsService.GetTrayMenuBackgroundColorAsync();
            trayMenuOpacity = await settingsService.GetTrayMenuOpacityAsync();
        }
        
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
        
        // Style dropdown when it opens
        hotNavsHeader.DropDownOpening += (s, e) =>
        {
            if (s is ToolStripMenuItem item && item.DropDown is ToolStripDropDownMenu dropdown)
            {
                dropdown.RenderMode = ToolStripRenderMode.Professional;
                dropdown.Renderer = new DarkToolStripRenderer(menuColor);
                dropdown.BackColor = menuColor;
                dropdown.ForeColor = Color.White;
                dropdown.ShowImageMargin = false;
                dropdown.Opacity = trayMenuOpacity / 100.0;
            }
        };
        
        // Store reference and track close time
        _currentMenu = menu;
        menu.Closed += (s, e) => 
        { 
            _currentMenu = null; 
            _menuClosedTime = DateTime.Now;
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

        // Add WinWork section (all links) if service is available
        using (var scope = _serviceProvider.CreateScope())
        {
            var linkService = scope.ServiceProvider.GetService<WinWork.Core.Interfaces.ILinkService>();
            var linkOpenerService = scope.ServiceProvider.GetService<ILinkOpenerService>();
            
            if (linkService != null && linkOpenerService != null)
            {
                var winWorkHeader = new ToolStripMenuItem("🔗 WinWork") 
                { 
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                    ForeColor = Color.FromArgb(96, 165, 250),
                    Padding = new Padding(8, 6, 8, 6)
                };
                
                // Style dropdown when it opens
                winWorkHeader.DropDownOpening += (s, e) =>
                {
                    if (s is ToolStripMenuItem item && item.DropDown is ToolStripDropDownMenu dropdown)
                    {
                        dropdown.RenderMode = ToolStripRenderMode.Professional;
                        dropdown.Renderer = new DarkToolStripRenderer(menuColor);
                        dropdown.BackColor = menuColor;
                        dropdown.ForeColor = Color.White;
                        dropdown.ShowImageMargin = false;
                        dropdown.Opacity = trayMenuOpacity / 100.0;
                    }
                };
                
                try
                {
                    var rootLinks = await linkService.GetRootLinksAsync();
                    foreach (var link in rootLinks.OrderBy(l => l.SortOrder))
                    {
                        var linkItem = await CreateLinkMenuItemAsync(link, linkService, linkOpenerService);
                        winWorkHeader.DropDownItems.Add(linkItem);
                    }
                }
                catch { 
                    // If there's an error, add an error item
                    winWorkHeader.DropDownItems.Add(new ToolStripMenuItem("Error loading links") { Enabled = false });
                }
                menu.Items.Add(winWorkHeader);
                menu.Items.Add(new ToolStripSeparator());

                // Add Hotclicks section (tags with hotclick links)
                var hotclicksHeader = new ToolStripMenuItem("🔥 Hotclicks") 
                { 
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                    ForeColor = Color.FromArgb(96, 165, 250),
                    Padding = new Padding(8, 6, 8, 6)
                };
                
                // Style dropdown when it opens
                hotclicksHeader.DropDownOpening += (s, e) =>
                {
                    if (s is ToolStripMenuItem item && item.DropDown is ToolStripDropDownMenu dropdown)
                    {
                        dropdown.RenderMode = ToolStripRenderMode.Professional;
                        dropdown.Renderer = new DarkToolStripRenderer(menuColor);
                        dropdown.BackColor = menuColor;
                        dropdown.ForeColor = Color.White;
                        dropdown.ShowImageMargin = false;
                        dropdown.Opacity = trayMenuOpacity / 100.0;
                    }
                };
                
                try
                {
                    var tagService = scope.ServiceProvider.GetService<ITagService>();
                    if (tagService != null)
                    {
                        await CreateHotclicksTagMenuAsync(hotclicksHeader, tagService, linkOpenerService);
                    }
                    else
                    {
                        hotclicksHeader.DropDownItems.Add(new ToolStripMenuItem("Tag service not available") { Enabled = false });
                    }
                }
                catch { 
                    // If there's an error, add an error item
                    hotclicksHeader.DropDownItems.Add(new ToolStripMenuItem("Error loading hotclicks") { Enabled = false });
                }
                menu.Items.Add(hotclicksHeader);
                menu.Items.Add(new ToolStripSeparator());
            }
        }

        // Add Global Search option if available
        if (_openGlobalSearch != null)
        {
            var globalSearchItem = new ToolStripMenuItem("🔍 Search WinWork") 
            { 
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                ForeColor = Color.FromArgb(96, 165, 250),
                Padding = new Padding(8, 6, 8, 6)
            };
            globalSearchItem.Click += (s, e) => { _openGlobalSearch?.Invoke(); };
            menu.Items.Add(globalSearchItem);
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

        if (_openMainWindow != null)
        {
            var mainWindowItem = new ToolStripMenuItem("🪟 Open Main Window") { Padding = new Padding(8, 6, 8, 6) };
            mainWindowItem.Click += (s, e) => { _openMainWindow?.Invoke(); };
            menu.Items.Add(mainWindowItem);
        }

        // Add Quick Launch submenu (items with TrayMenuPlacement = "QuickLaunch")
        using (var qlScope = _serviceProvider.CreateScope())
        {
            var qlLinkService = qlScope.ServiceProvider.GetService<WinWork.Core.Interfaces.ILinkService>();
            var qlLinkOpenerService = qlScope.ServiceProvider.GetService<ILinkOpenerService>();
            
            if (qlLinkService != null)
            {
                try
                {
                    var allLinks = await qlLinkService.GetAllLinksAsync();
                    var quickLaunchLinks = allLinks
                        .Where(l => !string.IsNullOrWhiteSpace(l.TrayMenuPlacement) && 
                                    l.TrayMenuPlacement.Trim().Equals("QuickLaunch", StringComparison.OrdinalIgnoreCase))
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
                        
                        // Style dropdown when it opens
                        quickLaunchHeader.DropDownOpening += (s, e) =>
                        {
                            if (s is ToolStripMenuItem item && item.DropDown is ToolStripDropDownMenu dropdown)
                            {
                                dropdown.RenderMode = ToolStripRenderMode.Professional;
                                dropdown.Renderer = new DarkToolStripRenderer(menuColor);
                                dropdown.BackColor = menuColor;
                                dropdown.ForeColor = Color.White;
                                dropdown.ShowImageMargin = false;
                                dropdown.Opacity = trayMenuOpacity / 100.0;
                            }
                        };
                        
                        foreach (var link in quickLaunchLinks)
                        {
                            var linkItem = await CreateLinkMenuItemAsync(link, qlLinkService, qlLinkOpenerService);
                            quickLaunchHeader.DropDownItems.Add(linkItem);
                        }
                        
                        menu.Items.Add(quickLaunchHeader);
                    }
                }
                catch { /* Ignore errors loading Quick Launch */ }
            }
        }
        
        // Add Main Menu items directly (items with TrayMenuPlacement = "MainMenu")
        using (var mmScope = _serviceProvider.CreateScope())
        {
            var mmLinkService = mmScope.ServiceProvider.GetService<WinWork.Core.Interfaces.ILinkService>();
            var mmLinkOpenerService = mmScope.ServiceProvider.GetService<ILinkOpenerService>();
            
            if (mmLinkService != null)
            {
                try
                {
                    var allLinks = await mmLinkService.GetAllLinksAsync();
                    var mainMenuLinks = allLinks
                        .Where(l => !string.IsNullOrWhiteSpace(l.TrayMenuPlacement) && 
                                    l.TrayMenuPlacement.Trim().Equals("MainMenu", StringComparison.OrdinalIgnoreCase))
                        .OrderBy(l => l.SortOrder)
                        .ToList();
                    
                    if (mainMenuLinks.Count > 0)
                    {
                        menu.Items.Add(new ToolStripSeparator());
                        
                        foreach (var link in mainMenuLinks)
                        {
                            var linkItem = await CreateLinkMenuItemAsync(link, mmLinkService, mmLinkOpenerService);
                            menu.Items.Add(linkItem);
                        }
                    }
                }
                catch { /* Ignore errors loading Main Menu items */ }
            }
        }

        if (_openSettings != null)
        {
            var settingsMenuItem = new ToolStripMenuItem("⚙️ Settings") { Padding = new Padding(8, 6, 8, 6) };
            settingsMenuItem.Click += (s, e) => { _openSettings?.Invoke(); };
            menu.Items.Add(settingsMenuItem);
        }

        // Add Debug menu with "Open Today's Log" submenu
        var debugMenu = new ToolStripMenuItem("🐛 Debug");
        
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

        var exitItem = new ToolStripMenuItem("✖️ Exit WinWork") 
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

        // Show menu next to tray icon
        var pos = Cursor.Position;
        menu.Show(pos);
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
        _notifyIcon?.Dispose();
        _notifyIcon = null;
    }
}
