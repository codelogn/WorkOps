using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using WinWork.Core.Services;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Tests;

/// <summary>
/// Headless Avalonia has no native menu exporter, so the macOS failure never surfaces there. This port of
/// Avalonia.Native's __MicroComIAvnMenuProxy.Update / __MicroComIAvnMenuItemProxy.Update (11.3) keeps its
/// rules: the native proxy is bound to the first NativeMenu instance it exports and throws
/// ArgumentException("The menu being updated does not match.", "menu") when handed a different one.
/// </summary>
internal sealed class NativeMenuProxy(NativeMenu managed)
{
    private readonly List<NativeItemProxy> _items = [];
    public void Update(NativeMenu menu)
    {
        if (menu != managed) throw new ArgumentException("The menu being updated does not match.", nameof(menu));
        for (var i = 0; i < menu.Items.Count; i++)
        {
            var proxy = i < _items.Count && _items[i].Managed == menu.Items[i] ? _items[i]
                : _items.FirstOrDefault(p => p.Managed == menu.Items[i]);
            if (proxy == null) { proxy = new NativeItemProxy(menu.Items[i]); _items.Insert(Math.Min(i, _items.Count), proxy); }
            else if (_items.IndexOf(proxy) != i) { _items.Remove(proxy); _items.Insert(i, proxy); }
            if (menu.Items[i] is NativeMenuItem item) proxy.Update(item);
        }
        while (_items.Count > menu.Items.Count) _items.RemoveAt(_items.Count - 1);
    }
}

internal sealed class NativeItemProxy(NativeMenuItemBase managed)
{
    private NativeMenuProxy? _sub;
    public NativeMenuItemBase Managed { get; } = managed;
    public void Update(NativeMenuItem item)
    {
        if (item.Menu != null) { _sub ??= new NativeMenuProxy(item.Menu); _sub.Update(item.Menu); }
        else _sub = null;
    }
}

/// <summary>Mirrors AvaloniaNativeMenuExporter for a TrayIcon: first SetNativeMenu creates the proxy.</summary>
internal sealed class FakeTrayExporter
{
    private NativeMenuProxy? _root;
    public void SetNativeMenu(NativeMenu? menu)
    {
        menu ??= new NativeMenu();
        _root ??= new NativeMenuProxy(menu);
        _root.Update(menu);
    }
    public static FakeTrayExporter Attach(TrayIcon icon)
    {
        var exporter = new FakeTrayExporter();
        if (icon.Menu != null) exporter.SetNativeMenu(icon.Menu);
        icon.PropertyChanged += (_, e) => { if (e.Property == TrayIcon.MenuProperty) exporter.SetNativeMenu(icon.Menu); };
        return exporter;
    }
}

public class NativeMenuContractTests
{
    private static TrayIcon IconOf(MacTrayService tray) =>
        (TrayIcon)typeof(MacTrayService).GetField("_icon", System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance)!.GetValue(tray)!;

    [AvaloniaFact]
    public void RefreshMenu_AfterInitialize_DoesNotReplaceTheExportedMenu()
    {
        // The exact startup sequence of MacSession: Initialize, then ApplyAsync -> RefreshMenu -> Show.
        using var notifications = new MacNotifications(new FakeProcess());
        using var tray = new MacTrayService(new FakeProcess(), notifications);
        tray.Initialize("WorkOps");
        var icon = IconOf(tray);
        var exporter = FakeTrayExporter.Attach(icon);
        var links = new List<Link> { new() { Id = 1, Name = "Docs", Type = LinkType.WebUrl, Url = "https://example.com",
            IsHotclick = true, TrayMenuPlacement = "QuickLaunch" } };

        var error = Record.Exception(() =>
        {
            tray.RefreshMenu([], links);
            exporter.SetNativeMenu(icon.Menu); // the native side re-syncs after collection changes
            tray.RefreshMenu([], []);
            exporter.SetNativeMenu(icon.Menu);
            tray.Show();
        });

        Assert.Null(error);
        Assert.True(tray.IsVisible);
    }

    [AvaloniaFact]
    public void FolderSubmenu_NeedsUpdate_MutatesTheSameMenuInstance()
    {
        var root = Path.Combine(Path.GetTempPath(), "WorkOps-Tray-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Projects"));
        File.WriteAllText(Path.Combine(root, "readme.txt"), "x");
        try
        {
            using var notifications = new MacNotifications(new FakeProcess());
            using var tray = new MacTrayService(new FakeProcess(), notifications);
            tray.Initialize("WorkOps");
            var icon = IconOf(tray);
            var exporter = FakeTrayExporter.Attach(icon);
            var nav = new HotNav { Name = "Work", IncludeFiles = true, Roots = [new HotNavRoot { Path = root }] };
            tray.RefreshMenu([nav], []);
            exporter.SetNativeMenu(icon.Menu);
            var navMenu = icon.Menu!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Hotnavs").Menu!;
            var folder = navMenu.Items.OfType<NativeMenuItem>().Single().Menu!.Items.OfType<NativeMenuItem>().Single();
            var before = folder.Menu;
            typeof(INativeMenuExporterEventsImplBridge).GetMethod("RaiseNeedsUpdate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(folder.Menu, null); // what Avalonia.Native raises when macOS is about to show the submenu
            exporter.SetNativeMenu(icon.Menu);
            Assert.Same(before, folder.Menu);
            Assert.Contains(folder.Menu!.Items.OfType<NativeMenuItem>(), i => i.Header == "Projects");
            Assert.Contains(folder.Menu!.Items.OfType<NativeMenuItem>(), i => i.Header == "readme.txt");
        }
        finally { Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public void TrayMenu_MirrorsTheWindowsTrayMenu()
    {
        using var notifications = new MacNotifications(new FakeProcess());
        using var tray = new MacTrayService(new FakeProcess(), notifications);
        tray.Initialize("WorkOps");
        var tag = new Tag { Id = 1, Name = "dev" };
        var folder = new Link { Id = 10, Name = "Bookmarks", Type = LinkType.Folder };
        var child = new Link { Id = 11, ParentId = 10, Name = "GitHub", Type = LinkType.WebUrl, Url = "https://github.com", IsHotclick = true };
        child.LinkTags.Add(new LinkTag { Tag = tag, TagId = 1, LinkId = 11 });
        var quick = new Link { Id = 12, Name = "Mail", Type = LinkType.WebUrl, Url = "https://mail.example", TrayMenuPlacement = "QuickLaunch" };
        var main = new Link { Id = 13, Name = "Calendar", Type = LinkType.WebUrl, Url = "https://cal.example", TrayMenuPlacement = "MainMenu" };
        tray.RefreshMenu([], [folder, child, quick, main]);

        var headers = tray.Menu.Items.Select(i => i is NativeMenuItemSeparator ? "—" : ((NativeMenuItem)i).Header).ToArray();
        Assert.Equal(["⚪ LAN sync off", "Sync now", "—", "Hotnavs", "—", "WorkOps", "—", "Hotclicks", "Recent items", "—", "Search WorkOps", "—", "Tools", "—",
            "Hotnavs Manager", "Quick Notes", "Share files", "Computer chat", "Open Main Window", "Quick Launch", "—", "Calendar", "—",
            "Settings…", "—", "Quit WorkOps"], headers);
        NativeMenu Sub(NativeMenu m, string h) => m.Items.OfType<NativeMenuItem>().Single(i => i.Header == h).Menu!;
        Assert.Equal("GitHub", Sub(Sub(tray.Menu, "WorkOps"), "Bookmarks").Items.OfType<NativeMenuItem>().Single().Header);
        Assert.Equal("GitHub", Sub(Sub(tray.Menu, "Hotclicks"), "dev").Items.OfType<NativeMenuItem>().Single().Header);
        Assert.Equal("Mail", Sub(tray.Menu, "Quick Launch").Items.OfType<NativeMenuItem>().Single().Header);
        Assert.Equal(["To-dos", "Notifications", "Weather"],
            Sub(tray.Menu, "Tools").Items.OfType<NativeMenuItem>().Select(i => i.Header!).ToArray());
        Assert.True(MacOSProperties.GetIsTemplateIcon(IconOf(tray)));
        Assert.Same(tray.Menu, IconOf(tray).Menu);
        // The sync line is informational; Sync now shows only while paired, and updates happen in place.
        Assert.False(tray.SyncItem!.IsEnabled);
        var syncNow = tray.Menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Sync now");
        Assert.False(syncNow.IsVisible);
        var before = tray.SyncItem;
        tray.SetSyncStatus(Sync.SyncStatusDisplay.For(true, false, "Up to date", DateTime.UtcNow, DateTime.UtcNow), paired: true);
        Assert.Same(before, tray.SyncItem);
        Assert.Equal("🟢 Last synced just now", tray.SyncItem!.Header);
        Assert.True(syncNow.IsVisible);
        Assert.Equal("WorkOps · last sync went well", IconOf(tray).ToolTipText);
        var synced = 0;
        tray.SyncNowRequested = () => synced++;
        ((INativeMenuItemExporterEventsImplBridge)syncNow).RaiseClicked();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, synced);

        var opened = new List<string>();
        tray.SearchRequested = () => opened.Add("search");
        tray.SettingsRequested = () => opened.Add("settings");
        var settings = tray.Menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Settings…");
        ((INativeMenuItemExporterEventsImplBridge)settings).RaiseClicked();
        ((INativeMenuItemExporterEventsImplBridge)tray.Menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Search WorkOps")).RaiseClicked();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["settings", "search"], opened);
    }

    private static void RaiseNeedsUpdate(NativeMenu menu) =>
        typeof(INativeMenuExporterEventsImplBridge).GetMethod("RaiseNeedsUpdate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(menu, null);

    private static string[] Headers(NativeMenu menu) =>
        menu.Items.Select(i => i is NativeMenuItemSeparator ? "—" : ((NativeMenuItem)i).Header!).ToArray();

    [AvaloniaFact]
    public async Task RecentItems_FillTheSameSubmenu_GroupedByKind()
    {
        using var notifications = new MacNotifications(new FakeProcess());
        var process = new FakeProcess();
        using var tray = new MacTrayService(process, notifications);
        tray.Initialize("WorkOps");
        var exporter = FakeTrayExporter.Attach(IconOf(tray));
        var now = DateTimeOffset.UtcNow;
        var reads = 0;
        var files = Enumerable.Range(1, 12).Select(i => new RecentItem($"File {i}.txt", $"/tmp/File {i}.txt", now.AddMinutes(-i), RecentItemKind.File));
        IReadOnlyList<RecentItem> items = [.. files,
            new("Notes.app", "/Applications/Notes.app", now.AddMinutes(-3.5), RecentItemKind.App),
            new("Example", "https://example.com", now.AddHours(-2.5), RecentItemKind.Site)];
        tray.RecentItemsProvider = () => { reads++; return Task.FromResult(items); };
        tray.RefreshMenu([], []);
        var recent = tray.RecentMenu!;
        Assert.Equal(["Reading recent items…"], Headers(recent));

        await tray.RefreshRecentAsync();
        exporter.SetNativeMenu(tray.Menu);
        Assert.Same(recent, tray.RecentMenu);
        var headers = Headers(recent);
        Assert.Equal("Files", headers[0]);
        Assert.Equal(MacTrayService.RecentPerKind, headers.Count(h => h.StartsWith("File ", StringComparison.Ordinal)));
        Assert.Equal(["—", "Apps", "Notes.app · 3m ago", "—", "Websites", "Example · 2h ago", "—", "Refresh"], headers[^8..]);
        Assert.False(recent.Items.OfType<NativeMenuItem>().First().IsEnabled); // group titles are labels

        // Opening the submenu again within a minute reuses the list; Refresh always reads again.
        RaiseNeedsUpdate(recent);
        await Task.Yield();
        Assert.Equal(1, reads);
        ((INativeMenuItemExporterEventsImplBridge)recent.Items.OfType<NativeMenuItem>().Last()).RaiseClicked();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, reads);

        // A rebuilt menu shows the cached list at once.
        tray.RefreshMenu([], []);
        Assert.Contains("Notes.app · 3m ago", Headers(tray.RecentMenu!));
    }

    [AvaloniaFact]
    public async Task RecentItems_EmptyFailingOrMissingSource_SaySo()
    {
        using var notifications = new MacNotifications(new FakeProcess());
        using var tray = new MacTrayService(new FakeProcess(), notifications);
        tray.Initialize("WorkOps");
        Assert.Equal(["Recent items are unavailable"], Headers(tray.RecentMenu!));
        await tray.RefreshRecentAsync(); // no provider: nothing to do

        tray.RecentItemsProvider = () => Task.FromResult<IReadOnlyList<RecentItem>>([]);
        await tray.RefreshRecentAsync();
        Assert.Equal(["No recent items · Spotlight may be off or still indexing", "—", "Refresh"], Headers(tray.RecentMenu!));

        using var failing = new MacTrayService(new FakeProcess(), notifications);
        failing.Initialize("WorkOps");
        failing.RecentItemsProvider = () => throw new IOException("Spotlight unavailable");
        await failing.RefreshRecentAsync();
        Assert.StartsWith("No recent items", Headers(failing.RecentMenu!)[0]);
    }

    [Theory]
    [InlineData(RecentItemKind.Site, "https://example.com", LinkType.WebUrl)]
    [InlineData(RecentItemKind.App, "/Applications/Notes.APP", LinkType.Application)]
    [InlineData(RecentItemKind.File, "/Users/me/report.pdf", LinkType.FilePath)]
    public void RecentLinkType_PicksHowItOpens(RecentItemKind kind, string target, LinkType expected) =>
        Assert.Equal(expected, MacTrayService.RecentLinkType(new("x", target, DateTimeOffset.UtcNow, kind)));

    [Fact]
    public void RecentLabel_ShortensLongNames()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal("a.txt · Just now", MacTrayService.RecentLabel(new("a.txt", "/a.txt", now, RecentItemKind.File), now));
        var label = MacTrayService.RecentLabel(new(new string('n', 80), "/n", now, RecentItemKind.File), now);
        Assert.StartsWith(new string('n', 59) + "… · ", label);
    }

    [AvaloniaFact]
    public async Task MainWindow_SelectionActions_AreEnabledOnlyWithASelection()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Actions-" + Guid.NewGuid().ToString("N"));
        using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
        await workspace.InitializeAsync();
        var main = new Views.MainWindow(workspace);
        main.Show();
        await main.RefreshAsync();
        Dispatcher.UIThread.RunJobs();
        Button Find(string label) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(main).OfType<Button>()
            .Single(b => Equals(ToolTip.GetTip(b), label));
        Assert.False(Find("Open").IsEnabled);
        Assert.True(Find("New item").IsEnabled);
        var list = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(main).OfType<ListBox>().Single();
        list.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find("Open").IsEnabled && Find("Edit").IsEnabled && Find("Delete").IsEnabled);
        Assert.True(Find("Delete").Classes.Contains("danger"));
        main.Close();
    }

    [AvaloniaFact]
    public void Application_IsNamedWorkOps_WithAWorkOpsAppMenu()
    {
        Assert.Equal("WorkOps", Application.Current!.Name);
        var menu = NativeMenu.GetMenu(Application.Current)!;
        var headers = menu.Items.OfType<NativeMenuItem>().Select(i => i.Header).ToArray();
        Assert.Contains("About WorkOps", headers);
        Assert.Contains("Settings…", headers);
        Assert.DoesNotContain(headers, h => h!.Contains("Avalonia"));
    }
}
