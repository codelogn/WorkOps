using System.Drawing;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Utils;
using WinWork.Models;

namespace WinWork.Core.Services;

public class HotclicksTrayService : IDisposable
{
    private readonly IServiceProvider _serviceProvider;
    private NotifyIcon? _notifyIcon;
    private Action? _openManager;

    public HotclicksTrayService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Initialize the tray icon. Provide an optional action to open the manager window (UI responsibility).
    /// </summary>
    public async Task InitializeAsync(Icon icon, Action? openManager = null)
    {
        if (_notifyIcon != null)
            return;

        _openManager = openManager;

        _notifyIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "Hotclicks",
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
        
        // Load main app background color/opacity settings (same as all windows)
        var settingsService = _serviceProvider.GetService<ISettingsService>();
        string menuColorHex = "#2B2D30";
        int menuOpacity = 95;
        
        if (settingsService != null)
        {
            menuColorHex = await settingsService.GetBackgroundColorAsync();
            menuOpacity = await settingsService.GetBackgroundOpacityAsync();
        }
        
        Color baseColor = ColorTranslator.FromHtml(menuColorHex);
        int alpha = (int)(menuOpacity / 100.0 * 255);
        Color menuColor = Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B);
        
        menu.RenderMode = ToolStripRenderMode.Professional;
        menu.Renderer = new DarkToolStripRenderer(menuColor);
        menu.BackColor = menuColor;
        menu.ForeColor = Color.FromArgb(240, 240, 240);
        menu.ShowImageMargin = false;
        menu.AutoSize = true;
        menu.Padding = new Padding(4);
        menu.DropShadowEnabled = true;
        menu.Opacity = menuOpacity / 100.0;
        
        try
        {
            using (var scope = _serviceProvider.CreateScope())
            {
                var linkService = scope.ServiceProvider.GetRequiredService<ILinkService>();
                var linkOpenerService = scope.ServiceProvider.GetRequiredService<ILinkOpenerService>();
                
                // Get all root links (top-level items in the tree)
                var rootLinks = await linkService.GetRootLinksAsync();
                
                foreach (var link in rootLinks.OrderBy(l => l.SortOrder))
                {
                    var linkItem = await CreateLinkMenuItemAsync(link, linkService, linkOpenerService);
                    menu.Items.Add(linkItem);
                }

                // Add separator and management options
                if (rootLinks.Any())
                    menu.Items.Add(new ToolStripSeparator());
                    
                var managerItem = new ToolStripMenuItem("Open Hotclicks Manager");
                managerItem.Click += (s, e) => { _openManager?.Invoke(); };
                menu.Items.Add(managerItem);

                var exitItem = new ToolStripMenuItem("Exit Hotclicks");
                exitItem.Click += (s, e) => { _notifyIcon?.Dispose(); };
                menu.Items.Add(exitItem);
            }
        }
        catch (Exception ex)
        {
            // If there's an error loading links, show error item
            var errorItem = new ToolStripMenuItem($"Error: {ex.Message}") { Enabled = false };
            menu.Items.Add(errorItem);
        }

        // Show menu next to tray icon
        var pos = Cursor.Position;
        menu.Show(pos);
    }

    private void ShowContextMenu()
    {
        _ = ShowMenuAsync();
    }

    private async Task<ToolStripMenuItem> CreateLinkMenuItemAsync(Link link, ILinkService linkService, ILinkOpenerService linkOpenerService)
    {
        var item = new ToolStripMenuItem(link.Name);
        item.Tag = link;
        
        // Set icon based on link type
        item.Text = GetIconForLinkType(link.Type) + " " + link.Name;

        // Check if this link has children
        var children = await linkService.GetChildLinksAsync(link.Id);
        
        if (children.Any())
        {
            // This is a folder/container - create submenu with lazy loading
            item.DropDownOpening += async (s, e) =>
            {
                if (item.DropDownItems.Count == 0)
                {
                    await PopulateSubMenuAsync(item, link, linkService, linkOpenerService);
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
                catch (Exception ex)
                {
                    // Could show a message box or just fail silently
                    System.Diagnostics.Debug.WriteLine($"Failed to open link {link.Name}: {ex.Message}");
                }
            };
        }

        return item;
    }

    private async Task PopulateSubMenuAsync(ToolStripMenuItem menuItem, Link parentLink, ILinkService linkService, ILinkOpenerService linkOpenerService)
    {
        try
        {
            // If already populated, skip
            if (menuItem.DropDownItems.Count > 0)
                return;

            var children = await linkService.GetChildLinksAsync(parentLink.Id);
            
            foreach (var child in children.OrderBy(l => l.SortOrder))
            {
                var childItem = await CreateLinkMenuItemAsync(child, linkService, linkOpenerService);
                menuItem.DropDownItems.Add(childItem);
            }

            // If this folder link itself can be opened (has a URL/path), add an "Open" option at the top
            if (!string.IsNullOrWhiteSpace(parentLink.Url))
            {
                var openParentItem = new ToolStripMenuItem("📂 Open This Folder");
                openParentItem.Click += async (s, e) =>
                {
                    try
                    {
                        await linkOpenerService.OpenAsync(parentLink);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to open parent link {parentLink.Name}: {ex.Message}");
                    }
                };
                
                // Insert at the top
                menuItem.DropDownItems.Insert(0, openParentItem);
                if (children.Any())
                    menuItem.DropDownItems.Insert(1, new ToolStripSeparator());
            }
        }
        catch (Exception ex)
        {
            var errorItem = new ToolStripMenuItem($"Error loading: {ex.Message}") { Enabled = false };
            menuItem.DropDownItems.Add(errorItem);
        }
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
        LinkType.Terminal => "💻",
        LinkType.Time => "⏰",
        LinkType.ToDo => "☑️",
        _ => "🔗"
    };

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