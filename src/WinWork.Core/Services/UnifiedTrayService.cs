using System.Drawing;
using System.Windows.Forms;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services;

public class UnifiedTrayService : IDisposable
{
    private readonly HotNavsTrayService _hotNavsTray;
    private readonly HotclicksTrayService _hotclicksTray;
    private NotifyIcon? _notifyIcon;
    private Action? _openHotNavsManager;
    private Action? _openMainWindow;
    private Action? _openHotclicksManager;
    private Action? _openGlobalSearch;
    private Action? _openSettings;

    public UnifiedTrayService(HotNavsTrayService hotNavsTray, HotclicksTrayService hotclicksTray)
    {
        _hotNavsTray = hotNavsTray;
        _hotclicksTray = hotclicksTray;
    }

    /// <summary>
    /// Initialize the unified tray icon with combined Hotnavs, WinWork, and Hotclicks menu.
    /// </summary>
    public async Task InitializeAsync(Icon icon, Action? openHotNavsManager = null, Action? openMainWindow = null, Action? openHotclicksManager = null, Action? openGlobalSearch = null, Action? openSettings = null)
    {
        if (_notifyIcon != null)
            return;

        _openHotNavsManager = openHotNavsManager;
        _openMainWindow = openMainWindow;
        _openHotclicksManager = openHotclicksManager;
        _openGlobalSearch = openGlobalSearch;
        _openSettings = openSettings;

        _notifyIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "WinWork - Hotnavs & Hotclicks",
            Visible = true
        };

        _notifyIcon.MouseClick += async (s, e) =>
        {
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right)
            {
                await ShowUnifiedMenuAsync();
            }
        };
    }

    private async Task ShowUnifiedMenuAsync()
    {
        if (_notifyIcon == null)
            return;

        var menu = new ContextMenuStrip();

        try
        {
            // Add Hotnavs section
            var hotNavsHeader = new ToolStripMenuItem("📁 Hotnavs") { Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            menu.Items.Add(hotNavsHeader);
            
            // Get Hotnavs items
            var hotNavsMenu = await CreateHotNavsMenuAsync();
            foreach (ToolStripItem item in hotNavsMenu.Items)
            {
                // Clone the item to avoid issues with parent assignment
                var clonedItem = CloneMenuItem(item as ToolStripMenuItem);
                if (clonedItem != null)
                    hotNavsHeader.DropDownItems.Add(clonedItem);
            }

            // Add separator
            menu.Items.Add(new ToolStripSeparator());

            // Add WinWork section (renamed from old Hotclicks - shows all links)  
            var winWorkHeader = new ToolStripMenuItem("🔗 WinWork") { Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            menu.Items.Add(winWorkHeader);
            
            // Get WinWork items (all links like the old Hotclicks menu)
            var winWorkMenu = await CreateWinWorkMenuAsync();
            foreach (ToolStripItem item in winWorkMenu.Items)
            {
                // Skip separators and management items from the individual menus
                if (item is ToolStripSeparator || 
                    item.Text.Contains("Manager") || 
                    item.Text.Contains("Exit"))
                    continue;
                    
                var clonedItem = CloneMenuItem(item as ToolStripMenuItem);
                if (clonedItem != null)
                    winWorkHeader.DropDownItems.Add(clonedItem);
            }

            // Add separator
            menu.Items.Add(new ToolStripSeparator());

            // Add new Hotclicks section (only links with IsHotclick = true)
            var hotclicksHeader = new ToolStripMenuItem("� Hotclicks") { Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            menu.Items.Add(hotclicksHeader);
            
            // Get Hotclicks items (only IsHotclick = true)
            var hotclicksMenu = await CreateHotclicksMenuAsync();
            foreach (ToolStripItem item in hotclicksMenu.Items)
            {
                // Skip separators and management items from the individual menus
                if (item is ToolStripSeparator || 
                    item.Text.Contains("Manager") || 
                    item.Text.Contains("Exit"))
                    continue;
                    
                var clonedItem = CloneMenuItem(item as ToolStripMenuItem);
                if (clonedItem != null)
                    hotclicksHeader.DropDownItems.Add(clonedItem);
            }

            // Add separator and search option
            menu.Items.Add(new ToolStripSeparator());
            
            var searchItem = new ToolStripMenuItem("🔍 Search WinWork") { Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            searchItem.Click += (s, e) => { _openGlobalSearch?.Invoke(); };
            menu.Items.Add(searchItem);
            
            // Add separator and management options
            menu.Items.Add(new ToolStripSeparator());
            
            var hotNavsMgrItem = new ToolStripMenuItem("Hotnavs Manager");
            hotNavsMgrItem.Click += (s, e) => { _openHotNavsManager?.Invoke(); };
            menu.Items.Add(hotNavsMgrItem);

            var hotclicksMgrItem = new ToolStripMenuItem("Hotclicks Manager");
            hotclicksMgrItem.Click += (s, e) => { _openHotclicksManager?.Invoke(); };
            menu.Items.Add(hotclicksMgrItem);

            var mainWindowItem = new ToolStripMenuItem("Open Main Window");
            mainWindowItem.Click += (s, e) => { _openMainWindow?.Invoke(); };
            menu.Items.Add(mainWindowItem);

            var settingsItem = new ToolStripMenuItem("Settings");
            settingsItem.Click += (s, e) => { _openSettings?.Invoke(); };
            menu.Items.Add(settingsItem);

            var exitItem = new ToolStripMenuItem("Exit WinWork");
            exitItem.Click += (s, e) => { 
                _notifyIcon?.Dispose(); 
                // Exit the entire application process
                Environment.Exit(0);
            };
            menu.Items.Add(exitItem);
        }
        catch (Exception ex)
        {
            // If there's an error, show a simple menu
            var errorItem = new ToolStripMenuItem($"Error: {ex.Message}") { Enabled = false };
            menu.Items.Add(errorItem);
        }

        // Show menu next to tray icon
        var pos = Cursor.Position;
        menu.Show(pos);
    }

    private async Task<ContextMenuStrip> CreateHotNavsMenuAsync()
    {
        // Use reflection to access the private ShowMenuAsync method, or create a simple menu
        var menu = new ContextMenuStrip();
        
        try
        {
            // Get HotNavs service and build menu items
            var hotNavService = GetHotNavService();
            if (hotNavService != null)
            {
                var hotnavs = await hotNavService.GetAllAsync();
                foreach (var hv in hotnavs)
                {
                    var hvItem = new ToolStripMenuItem(hv.Name);
                    hvItem.Tag = hv;

                    hvItem.DropDownOpening += async (s, e) =>
                    {
                        if (hvItem.DropDownItems.Count == 0)
                        {
                            foreach (var root in hv.Roots.OrderBy(r => r.SortOrder))
                            {
                                var rootItem = await CreatePathMenuItemAsync(root.Path, hv.IncludeFiles, hv.MaxDepth ?? 16);
                                hvItem.DropDownItems.Add(rootItem);
                            }
                        }
                    };

                    hvItem.Click += (s, e) =>
                    {
                        var first = hv.Roots.OrderBy(r => r.SortOrder).FirstOrDefault();
                        if (first != null)
                        {
                            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(first.Path) { UseShellExecute = true }); } catch { }
                        }
                    };

                    menu.Items.Add(hvItem);
                }
            }
        }
        catch { }

        return menu;
    }

    private async Task<ContextMenuStrip> CreateWinWorkMenuAsync()
    {
        var menu = new ContextMenuStrip();
        
        try
        {
            // Get Link service and build menu items (all links like the old Hotclicks menu)
            var linkService = GetLinkService();
            if (linkService != null)
            {
                var rootLinks = await linkService.GetRootLinksAsync();
                
                foreach (var link in rootLinks.OrderBy(l => l.SortOrder))
                {
                    var linkItem = await CreateLinkMenuItemAsync(link);
                    menu.Items.Add(linkItem);
                }
            }
        }
        catch { }

        return menu;
    }

    private async Task<ContextMenuStrip> CreateHotclicksMenuAsync()
    {
        var menu = new ContextMenuStrip();
        
        try
        {
            // Get Link service and build menu items (only IsHotclick = true links)
            var linkService = GetLinkService();
            if (linkService != null)
            {
                var allLinks = await linkService.GetAllLinksAsync();
                var hotclickLinks = allLinks.Where(l => l.IsHotclick).OrderBy(l => l.SortOrder);
                
                foreach (var link in hotclickLinks)
                {
                    var linkItem = await CreateHotclickLinkMenuItemAsync(link);
                    menu.Items.Add(linkItem);
                }
            }
        }
        catch { }

        return menu;
    }

    private IHotNavService? GetHotNavService()
    {
        // Access the service from the HotNavsTrayService
        var field = typeof(HotNavsTrayService).GetField("_hotNavService", 
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return field?.GetValue(_hotNavsTray) as IHotNavService;
    }

    private ILinkService? GetLinkService()
    {
        // Access the service from the HotclicksTrayService
        var field = typeof(HotclicksTrayService).GetField("_linkService", 
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return field?.GetValue(_hotclicksTray) as ILinkService;
    }

    private async Task<ToolStripMenuItem> CreatePathMenuItemAsync(string path, bool includeFiles, int maxDepth)
    {
        // Reuse the logic from HotNavsTrayService
        var item = new ToolStripMenuItem(Path.GetFileName(path) != string.Empty ? Path.GetFileName(path) : path);
        
        try
        {
            if (!Directory.Exists(path))
            {
                item.Enabled = false;
                item.ToolTipText = "Path not found or inaccessible";
                return item;
            }

            var openItem = new ToolStripMenuItem("Open in Explorer");
            openItem.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { } };
            item.DropDownItems.Add(openItem);
            item.DropDownItems.Add(new ToolStripSeparator());

            var dirs = Directory.EnumerateDirectories(path).OrderBy(d => d).Take(20).ToList(); // Limit for performance
            var files = includeFiles ? Directory.EnumerateFiles(path).OrderBy(f => f).Take(20).ToList() : new List<string>();

            foreach (var d in dirs)
            {
                var sub = new ToolStripMenuItem(Path.GetFileName(d));
                sub.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(d) { UseShellExecute = true }); } catch { } };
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
        catch
        {
            item.Enabled = false;
        }

        return item;
    }

    private async Task<ToolStripMenuItem> CreateLinkMenuItemAsync(WinWork.Models.Link link)
    {
        var item = new ToolStripMenuItem(GetIconForLinkType(link.Type) + " " + link.Name);
        item.Tag = link;

        var linkService = GetLinkService();
        if (linkService != null)
        {
            var children = await linkService.GetChildLinksAsync(link.Id);
            
            if (children.Any())
            {
                item.DropDownOpening += async (s, e) =>
                {
                    if (item.DropDownItems.Count == 0)
                    {
                        foreach (var child in children.OrderBy(l => l.SortOrder))
                        {
                            var childItem = await CreateLinkMenuItemAsync(child);
                            item.DropDownItems.Add(childItem);
                        }
                    }
                };
            }
            else
            {
                var linkOpenerService = GetLinkOpenerService();
                item.Click += async (s, e) =>
                {
                    try
                    {
                        if (linkOpenerService != null)
                            await linkOpenerService.OpenAsync(link);
                    }
                    catch { }
                };
            }
        }

        return item;
    }

    private async Task<ToolStripMenuItem> CreateHotclickLinkMenuItemAsync(WinWork.Models.Link link)
    {
        var item = new ToolStripMenuItem(GetIconForLinkType(link.Type) + " " + link.Name);
        item.Tag = link;

        // Hotclick items are typically direct links (no children hierarchy needed for hotclicks)
        var linkOpenerService = GetLinkOpenerService();
        item.Click += async (s, e) =>
        {
            try
            {
                if (linkOpenerService != null)
                    await linkOpenerService.OpenAsync(link);
            }
            catch { }
        };

        return item;
    }

    private WinWork.Core.Services.ILinkOpenerService? GetLinkOpenerService()
    {
        var field = typeof(HotclicksTrayService).GetField("_linkOpenerService", 
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return field?.GetValue(_hotclicksTray) as WinWork.Core.Services.ILinkOpenerService;
    }

    private static string GetIconForLinkType(WinWork.Models.LinkType type) => type switch
    {
        WinWork.Models.LinkType.WebUrl => "🌐",
        WinWork.Models.LinkType.FilePath => "📄",
        WinWork.Models.LinkType.Folder => "📁",
        WinWork.Models.LinkType.FolderPath => "📂",
        WinWork.Models.LinkType.Application => "⚙️",
        WinWork.Models.LinkType.WindowsStoreApp => "📱",
        WinWork.Models.LinkType.SystemLocation => "🖥️",
        WinWork.Models.LinkType.Notes => "📝",
        WinWork.Models.LinkType.Terminal => "🖥️",
        _ => "🔗"
    };

    private ToolStripMenuItem? CloneMenuItem(ToolStripMenuItem? original)
    {
        if (original == null) return null;

        var clone = new ToolStripMenuItem(original.Text)
        {
            Tag = original.Tag,
            Enabled = original.Enabled,
            Font = original.Font
        };

        // Copy event handlers
        foreach (var handler in original.ClickEventHandlers())
        {
            clone.Click += (s, e) => handler.DynamicInvoke(s, e);
        }

        return clone;
    }

    public void Show()
    {
        if (_notifyIcon != null)
            _notifyIcon.Visible = true;
    }

    public void Hide()
    {
        if (_notifyIcon != null)
            _notifyIcon.Visible = false;
    }

    public void UpdateIcon(Icon icon)
    {
        if (_notifyIcon != null)
            _notifyIcon.Icon = icon;
    }

    public void Dispose()
    {
        _notifyIcon?.Dispose();
        _notifyIcon = null;
    }
}

// Extension method to get event handlers (simplified)
public static class ToolStripMenuItemExtensions
{
    public static IEnumerable<Delegate> ClickEventHandlers(this ToolStripMenuItem item)
    {
        // This is a simplified implementation - in practice, you'd need more complex reflection
        return new Delegate[0];
    }
}