using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

namespace WorkOps.Mac.Platform;

/// <summary>
/// Menu-bar status item. Mirrors the Windows HotNavsTrayService menu where macOS has an equivalent.
/// Avalonia.Native binds its native NSMenu proxy to the first NativeMenu instance it exports and throws
/// "The menu being updated does not match. (Parameter 'menu')" if TrayIcon.Menu (or an existing item's
/// submenu) is later replaced by another instance. The root menu is therefore created once and only its
/// Items are rebuilt; submenus always hang off newly created items.
/// </summary>
public sealed class MacTrayService(IMacProcess process, IToastService notifications) : ISystemTrayService, IDisposable
{
    private const string TemplateIconUri = "avares://WorkOps.Mac/Assets/tray-template.png";
    private TrayIcon? _icon;
    private WindowIcon? _own;
    private string? _waiting;
    private readonly NativeMenu _menu = new();
    public event EventHandler? ShowMainWindow;
    public event EventHandler? ExitApplication;
    public Action? QuickNotesRequested { get; set; }
    public Action? SearchRequested { get; set; }
    public Action? SettingsRequested { get; set; }
    public Action? TodosRequested { get; set; }
    public Action? NotificationsRequested { get; set; }
    public Action? WeatherRequested { get; set; }
    public Action? RecentRequested { get; set; }
    public Action? SyncNowRequested { get; set; }
    public Action? FilesRequested { get; set; }
    public Action? ChatRequested { get; set; }
    private WorkOps.Mac.Sync.SyncStatusDisplay _sync = WorkOps.Mac.Sync.SyncStatusDisplay.For(false, false, "", null, DateTime.UtcNow);
    private bool _syncPaired;
    private NativeMenuItem? _syncItem;
    private NativeMenuItem? _syncNowItem;
    /// <summary>The status line at the top of the menu (rebuilt with the menu; updated in place in between).</summary>
    public NativeMenuItem? SyncItem => _syncItem;
    public bool IsVisible => _icon?.IsVisible == true;
    /// <summary>The single root menu exported to the status item. Its identity never changes.</summary>
    public NativeMenu Menu => _menu;
    public TrayIcon? Icon => _icon;

    public void Initialize(string applicationName, Stream? icon = null)
    {
        _icon?.Dispose();
        using var template = icon == null ? AssetLoader.Open(new Uri(TemplateIconUri)) : null;
        _own = new WindowIcon(icon ?? template!);
        _icon = new TrayIcon { ToolTipText = _waiting ?? applicationName, Icon = _own, IsVisible = false };
        // Monochrome template image: macOS tints it for light/dark menu bars and the highlighted state.
        if (icon == null) MacOSProperties.SetIsTemplateIcon(_icon, true);
        RefreshMenu([], []);
        _icon.Menu = _menu; // Assigned exactly once per TrayIcon.
    }

    public void RefreshMenu(IReadOnlyList<HotNav> hotnavs, IReadOnlyList<Link> links)
    {
        var items = BuildItems(hotnavs, links);
        _menu.Items.Clear();
        foreach (var item in items) _menu.Items.Add(item);
    }

    private List<NativeMenuItemBase> BuildItems(IReadOnlyList<HotNav> hotnavs, IReadOnlyList<Link> links)
    {
        var items = new List<NativeMenuItemBase>();
        // LAN sync at a glance: a coloured light and when this Mac last synced. Sync now only while paired.
        _syncItem = new NativeMenuItem(_sync.MenuText) { IsEnabled = false };
        items.Add(_syncItem);
        _syncNowItem = Item("Sync now", () => SyncNowRequested?.Invoke());
        _syncNowItem.IsVisible = _syncPaired;
        items.Add(_syncNowItem);
        items.Add(new NativeMenuItemSeparator());
        var navMenu = new NativeMenu();
        foreach (var nav in hotnavs.OrderBy(n => n.SortOrder))
        {
            var roots = new NativeMenu();
            foreach (var root in nav.Roots.OrderBy(r => r.SortOrder))
                roots.Items.Add(PathItem(root.Path, nav.IncludeFiles, Math.Clamp(nav.MaxDepth ?? 16, 0, 16)));
            if (roots.Items.Count == 0) roots.Items.Add(Disabled("No folders configured"));
            navMenu.Items.Add(new NativeMenuItem(nav.Name) { Menu = roots });
        }
        if (navMenu.Items.Count == 0) navMenu.Items.Add(Disabled("Add a Hot Nav folder in Settings"));
        items.Add(new NativeMenuItem("Hotnavs") { Menu = navMenu });
        items.Add(new NativeMenuItemSeparator());

        var byParent = links.ToLookup(l => l.ParentId);
        var library = new NativeMenu();
        foreach (var link in byParent[null].OrderBy(l => l.SortOrder).ThenBy(l => l.Name))
            if (LinkItem(link, byParent, 8) is { } item) library.Items.Add(item);
        if (library.Items.Count == 0) library.Items.Add(Disabled("No links yet"));
        items.Add(new NativeMenuItem("WorkOps") { Menu = library });
        items.Add(new NativeMenuItemSeparator());

        items.Add(new NativeMenuItem("Hotclicks") { Menu = HotclicksMenu(links) });
        items.Add(new NativeMenuItemSeparator());

        items.Add(Item("Search WorkOps", () => SearchRequested?.Invoke()));
        items.Add(new NativeMenuItemSeparator());
        items.Add(new NativeMenuItem("Tools")
        {
            Menu = new NativeMenu
            {
                Item("To-dos", () => TodosRequested?.Invoke()),
                Item("Notifications", () => NotificationsRequested?.Invoke()),
                Item("Weather", () => WeatherRequested?.Invoke()),
                Item("Recent items", () => RecentRequested?.Invoke())
            }
        });
        items.Add(new NativeMenuItemSeparator());
        // Hot navs are managed in Settings on the Mac.
        items.Add(Item("Hotnavs Manager", () => SettingsRequested?.Invoke()));
        items.Add(Item("Quick Notes", () => QuickNotesRequested?.Invoke()));
        items.Add(Item("Share files", () => FilesRequested?.Invoke()));
        items.Add(Item("Computer chat", () => ChatRequested?.Invoke()));
        items.Add(Item("Open Main Window", () => ShowMainWindow?.Invoke(this, EventArgs.Empty)));

        var quick = new NativeMenu();
        foreach (var link in links.Where(l => Placement(l, "QuickLaunch")).OrderBy(l => l.SortOrder))
            if (LinkItem(link, byParent, 8) is { } item) quick.Items.Add(item);
        if (quick.Items.Count > 0) items.Add(new NativeMenuItem("Quick Launch") { Menu = quick });
        var main = links.Where(l => Placement(l, "MainMenu")).OrderBy(l => l.SortOrder)
            .Select(l => LinkItem(l, byParent, 8)).OfType<NativeMenuItem>().ToArray();
        if (main.Length > 0)
        {
            items.Add(new NativeMenuItemSeparator());
            items.AddRange(main);
        }
        items.Add(new NativeMenuItemSeparator());
        items.Add(Item("Settings…", () => SettingsRequested?.Invoke()));
        items.Add(new NativeMenuItemSeparator());
        items.Add(Item("Quit WorkOps", () => ExitApplication?.Invoke(this, EventArgs.Empty)));
        return items;
    }

    private static bool Placement(Link link, string value) =>
        string.Equals(link.TrayMenuPlacement?.Trim(), value, StringComparison.OrdinalIgnoreCase);

    private NativeMenu HotclicksMenu(IReadOnlyList<Link> links)
    {
        var menu = new NativeMenu();
        var groups = links.Where(l => l.IsHotclick && l.Type != LinkType.Folder && MacLinkOpener.SupportedTypes.Contains(l.Type)
                && (OpenItemRequested != null || l.Type is not (LinkType.Notes or LinkType.StickyNote)))
            .SelectMany(l => l.LinkTags.Count == 0 ? [("Untagged", l)] : l.LinkTags.Select(t => (t.Tag.Name, l)))
            .GroupBy(g => g.Item1).OrderBy(g => g.Key == "Untagged").ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            var tag = new NativeMenu();
            foreach (var (_, link) in group.OrderBy(x => x.Item2.SortOrder).ThenBy(x => x.Item2.Name))
                tag.Items.Add(Item(link.Name, () => OpenLink(link)));
            menu.Items.Add(new NativeMenuItem(group.Key) { Menu = tag });
        }
        if (menu.Items.Count == 0) menu.Items.Add(Disabled("No hotclick items"));
        return menu;
    }

    private NativeMenuItem? LinkItem(Link link, ILookup<int?, Link> byParent, int depth)
    {
        if (link.Type == LinkType.Folder)
        {
            var children = new NativeMenu();
            if (depth > 0)
                foreach (var child in byParent[link.Id].OrderBy(l => l.SortOrder).ThenBy(l => l.Name))
                    if (LinkItem(child, byParent, depth - 1) is { } item) children.Items.Add(item);
            if (children.Items.Count == 0) children.Items.Add(Disabled("Empty folder"));
            return new NativeMenuItem(link.Name) { Menu = children };
        }
        if (!MacLinkOpener.SupportedTypes.Contains(link.Type) ||
            (OpenItemRequested == null && link.Type is LinkType.Notes or LinkType.StickyNote))
            return null;
        return Item(link.Name, () => OpenLink(link));
    }

    private NativeMenuItem PathItem(string path, bool includeFiles, int depth)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(name)) name = path;
        var item = new NativeMenuItem(name);
        if (!Path.IsPathFullyQualified(path) || (!Directory.Exists(path) && !File.Exists(path)))
        {
            item.Header = name + " (unavailable on this Mac)"; item.IsEnabled = false; return item;
        }
        if (!Directory.Exists(path) || path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) || depth == 0)
        {
            item.Click += (_, _) => OpenTarget(path, Directory.Exists(path) ? LinkType.FolderPath : LinkType.FilePath);
            return item;
        }
        var children = new NativeMenu();
        void Populate()
        {
            // Mutates this submenu's own Items; the NativeMenu instance attached to the item never changes.
            children.Items.Clear();
            children.Items.Add(Item("Open folder", () => OpenTarget(path, LinkType.FolderPath)));
            children.Items.Add(new NativeMenuItemSeparator());
            try
            {
                var entries = Directory.EnumerateFileSystemEntries(path).Take(501).ToArray();
                foreach (var child in entries
                    .Where(p => !Path.GetFileName(p).StartsWith('.') &&
                        (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0 &&
                        (includeFiles || Directory.Exists(p)))
                    .OrderBy(p => !Directory.Exists(p)).ThenBy(Path.GetFileName).Take(100))
                    children.Items.Add(PathItem(child, includeFiles, depth - 1));
                if (entries.Length > 100)
                    children.Items.Add(Disabled("Limited preview · Open folder for all items"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { children.Items.Add(Disabled("Folder cannot be read")); }
        }
        // Seed only a placeholder. NativeMenu.NeedsUpdate lazily scans a single opened folder.
        children.Items.Add(new NativeMenuItem("Open to browse…"));
        children.NeedsUpdate += (_, _) => Populate();
        item.Menu = children;
        return item;
    }
    private static NativeMenuItem Disabled(string text) => new(text) { IsEnabled = false };
    private static NativeMenuItem Item(string name, Action action)
    {
        var item = new NativeMenuItem(name);
        item.Click += (_, _) => Dispatcher.UIThread.Post(action);
        return item;
    }
    /// <summary>Opens a library item the same way the main window does (every item type), when the session provides it.</summary>
    public Func<Link, Task>? OpenItemRequested { get; set; }
    private async void OpenLink(Link link)
    {
        if (OpenItemRequested == null) { OpenTarget(link.Url ?? "", link.Type); return; }
        try { await OpenItemRequested(link); }
        catch (Exception ex) { notifications.ShowReminder("Unable to open item", ex.Message); }
    }
    private async void OpenTarget(string path, LinkType type)
    {
        try { await new MacLinkOpener(process).OpenAsync(path, type); }
        catch (Exception ex) { notifications.ShowReminder("Unable to open item", ex.Message); }
    }
    /// <summary>Updates the sync line and tooltip without rebuilding the menu.</summary>
    public void SetSyncStatus(WorkOps.Mac.Sync.SyncStatusDisplay display, bool paired)
    {
        _sync = display; _syncPaired = paired;
        if (_syncItem != null) _syncItem.Header = display.MenuText;
        if (_syncNowItem != null) _syncNowItem.IsVisible = paired;
        if (_icon != null) _icon.ToolTipText = _waiting ?? display.ToolTip;
    }
    /// <summary>Another picture for the icon, in one colour like its own, or its own again.</summary>
    public void ShowPicture(WindowIcon? picture) { if (_icon != null && (picture ?? _own) is { } icon) _icon.Icon = icon; }
    /// <summary>So many chat messages wait: the tooltip says so in place of the sync line.</summary>
    public void ShowWaiting(int count)
    {
        _waiting = count == 0 ? null : WinWork.Core.FileSharing.ChatText.Waiting(count);
        if (_icon != null) _icon.ToolTipText = _waiting ?? _sync.ToolTip;
    }
    public void Show() { if (_icon != null) _icon.IsVisible = true; }
    public void Hide() { if (_icon != null) _icon.IsVisible = false; }
    public void ShowBalloonTip(string title, string text, TrayNotificationIcon icon = TrayNotificationIcon.Info, int timeout = 3000)
        => notifications.ShowReminder(title, text);
    public void UpdateIcon(Stream icon)
    {
        if (_icon == null) return;
        MacOSProperties.SetIsTemplateIcon(_icon, false);
        _icon.Icon = _own = new WindowIcon(icon);
    }
    public void UpdateText(string text) { if (_icon != null) _icon.ToolTipText = text; }
    public void Dispose()
    {
        _icon?.Dispose(); _icon = null;
        QuickNotesRequested = SearchRequested = SettingsRequested = TodosRequested =
            NotificationsRequested = WeatherRequested = RecentRequested = SyncNowRequested = FilesRequested = ChatRequested = null;
        OpenItemRequested = null;
    }
}
