using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

namespace WorkOps.Mac.Platform;

public sealed class MacTrayService(IMacProcess process, IToastService notifications) : ISystemTrayService, IDisposable
{
    private TrayIcon? _icon;
    public event EventHandler? ShowMainWindow;
    public event EventHandler? ExitApplication;
    public Action? QuickNotesRequested { get; set; }
    public bool IsVisible => _icon?.IsVisible == true;
    public void Initialize(string applicationName, Stream? icon = null)
    {
        _icon?.Dispose();
        using var fallback = icon == null ? AssetLoader.Open(new Uri("avares://WorkOps.Mac/Assets/workops.png")) : null;
        _icon = new TrayIcon { ToolTipText = applicationName, Icon = new WindowIcon(icon ?? fallback!), IsVisible = false };
        RefreshMenu([], []);
    }
    public void RefreshMenu(IReadOnlyList<HotNav> hotnavs, IReadOnlyList<Link> links)
    {
        if (_icon == null) return;
        var menu = new NativeMenu();
        menu.Items.Add(Item("Open WorkOps", () => ShowMainWindow?.Invoke(this, EventArgs.Empty)));
        menu.Items.Add(Item("Quick note", () => QuickNotesRequested?.Invoke()));
        menu.Items.Add(new NativeMenuItemSeparator());
        var navMenu = new NativeMenu();
        foreach (var nav in hotnavs.OrderBy(n => n.SortOrder))
        {
            var roots = new NativeMenu();
            foreach (var root in nav.Roots.OrderBy(r => r.SortOrder))
                roots.Items.Add(PathItem(root.Path, nav.IncludeFiles, Math.Clamp(nav.MaxDepth ?? 16, 0, 16)));
            if (roots.Items.Count == 0) roots.Items.Add(new NativeMenuItem("No folders configured") { IsEnabled = false });
            navMenu.Items.Add(new NativeMenuItem(nav.Name) { Menu = roots });
        }
        if (navMenu.Items.Count == 0)
            navMenu.Items.Add(new NativeMenuItem("Add a Hot Nav folder in Settings") { IsEnabled = false });
        menu.Items.Add(new NativeMenuItem("Hot navs") { Menu = navMenu });
        var quick = new NativeMenu();
        foreach (var link in links.Where(l => l.IsHotclick || l.TrayMenuPlacement is "MainMenu" or "QuickLaunch"))
            if (link.Type is LinkType.WebUrl or LinkType.FilePath or LinkType.Application or LinkType.FolderPath)
                quick.Items.Add(Item(link.Name, () => OpenTarget(link.Url ?? "", link.Type)));
        if (quick.Items.Count > 0) menu.Items.Add(new NativeMenuItem("Quick launch") { Menu = quick });
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(Item("Quit WorkOps", () => ExitApplication?.Invoke(this, EventArgs.Empty)));
        _icon.Menu = menu;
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
                    children.Items.Add(new NativeMenuItem("Limited preview · Open folder for all items") { IsEnabled = false });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { children.Items.Add(new NativeMenuItem("Folder cannot be read") { IsEnabled = false }); }
        }
        // Seed only a placeholder. NativeMenu.NeedsUpdate lazily scans a single opened folder.
        children.Items.Add(new NativeMenuItem("Open to browse…"));
        children.NeedsUpdate += (_, _) => Populate();
        item.Menu = children;
        return item;
    }
    private static NativeMenuItem Item(string name, Action action)
    {
        var item = new NativeMenuItem(name);
        item.Click += (_, _) => Dispatcher.UIThread.Post(action);
        return item;
    }
    private async void OpenTarget(string path, LinkType type)
    {
        try { await new MacLinkOpener(process).OpenAsync(path, type); }
        catch (Exception ex) { notifications.ShowReminder("Unable to open item", ex.Message); }
    }
    public void Show() { if (_icon != null) _icon.IsVisible = true; }
    public void Hide() { if (_icon != null) _icon.IsVisible = false; }
    public void ShowBalloonTip(string title, string text, TrayNotificationIcon icon = TrayNotificationIcon.Info, int timeout = 3000)
        => notifications.ShowReminder(title, text);
    public void UpdateIcon(Stream icon) { if (_icon != null) _icon.Icon = new WindowIcon(icon); }
    public void UpdateText(string text) { if (_icon != null) _icon.ToolTipText = text; }
    public void Dispose() { _icon?.Dispose(); _icon = null; QuickNotesRequested = null; }
}
