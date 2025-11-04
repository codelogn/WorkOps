using System.Drawing;
using System.Windows.Forms;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

public class HotNavsTrayService : IDisposable
{
    private readonly IHotNavService _hotNavService;
    private readonly WinWork.Core.Interfaces.ILinkService? _linkService;
    private readonly ILinkOpenerService? _linkOpenerService;
    private NotifyIcon? _notifyIcon;
    private Action? _openManager;
    private Action? _openMainWindow;

    public HotNavsTrayService(IHotNavService hotNavService, WinWork.Core.Interfaces.ILinkService? linkService = null, ILinkOpenerService? linkOpenerService = null)
    {
        _hotNavService = hotNavService;
        _linkService = linkService;
        _linkOpenerService = linkOpenerService;
    }

    /// <summary>
    /// Initialize the tray icon. Provide optional actions to open manager windows.
    /// </summary>
    public async Task InitializeAsync(Icon icon, Action? openManager = null, Action? openMainWindow = null)
    {
        if (_notifyIcon != null)
            return;

        _openManager = openManager;
        _openMainWindow = openMainWindow;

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

        // Add Hotnavs section
        var hotNavsHeader = new ToolStripMenuItem("📁 Hotnavs") { Font = new Font("Segoe UI", 9, FontStyle.Bold) };
        var hotnavs = await _hotNavService.GetAllAsync();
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
        menu.Items.Add(hotNavsHeader);

        // Add separator
        menu.Items.Add(new ToolStripSeparator());

        // Add Hotclicks section if service is available
        if (_linkService != null && _linkOpenerService != null)
        {
            var hotclicksHeader = new ToolStripMenuItem("🔗 Hotclicks") { Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            try
            {
                var rootLinks = await _linkService.GetRootLinksAsync();
                foreach (var link in rootLinks.OrderBy(l => l.SortOrder))
                {
                    var linkItem = await CreateLinkMenuItemAsync(link);
                    hotclicksHeader.DropDownItems.Add(linkItem);
                }
            }
            catch { 
                // If there's an error, add an error item
                hotclicksHeader.DropDownItems.Add(new ToolStripMenuItem("Error loading links") { Enabled = false });
            }
            menu.Items.Add(hotclicksHeader);
            menu.Items.Add(new ToolStripSeparator());
        }

        var settingsItem = new ToolStripMenuItem("Hotnavs Manager");
        settingsItem.Click += (s, e) => { _openManager?.Invoke(); };
        menu.Items.Add(settingsItem);

        if (_openMainWindow != null)
        {
            var mainWindowItem = new ToolStripMenuItem("Hotclicks Manager");
            mainWindowItem.Click += (s, e) => { _openMainWindow?.Invoke(); };
            menu.Items.Add(mainWindowItem);
        }

        var exitItem = new ToolStripMenuItem("Exit WinWork");
        exitItem.Click += (s, e) => { _notifyIcon?.Dispose(); };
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

    private async Task<ToolStripMenuItem> CreateLinkMenuItemAsync(Link link)
    {
        var item = new ToolStripMenuItem(GetIconForLinkType(link.Type) + " " + link.Name);
        item.Tag = link;

        if (_linkService != null)
        {
            var children = await _linkService.GetChildLinksAsync(link.Id);
            
            if (children.Any())
            {
                // This is a folder/container - create submenu with lazy loading
                item.DropDownOpening += async (s, e) =>
                {
                    if (item.DropDownItems.Count == 0)
                    {
                        foreach (var child in children.OrderBy(l => l.SortOrder))
                        {
                            var childItem = await CreateLinkMenuItemAsync(child);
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
                                    if (_linkOpenerService != null)
                                        await _linkOpenerService.OpenAsync(link);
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
                        if (_linkOpenerService != null)
                            await _linkOpenerService.OpenAsync(link);
                    }
                    catch { }
                };
            }
        }

        return item;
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
