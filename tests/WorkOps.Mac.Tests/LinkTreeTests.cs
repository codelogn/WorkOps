using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using WinWork.Models;
using WorkOps.Mac.Views;

namespace WorkOps.Mac.Tests;

public class LinkTreeTests
{
    private static Link L(int id, int? parent, string name, LinkType type = LinkType.WebUrl, int sort = 0,
        bool expanded = false, string url = "", string? notes = null) =>
        new() { Id = id, ParentId = parent, Name = name, Type = type, SortOrder = sort, IsExpanded = expanded, Url = url, NotesSearchText = notes };

    private static readonly Link[] Library =
    [
        L(1, null, "Work", LinkType.Folder, 2, expanded: true),
        L(2, 1, "Design", LinkType.Folder, 1),
        L(3, 2, "Figma board", sort: 1, url: "https://figma.com/file/x"),
        L(4, 1, "Team docs", sort: 2, url: "https://example.org/docs"),
        L(5, null, "Personal", LinkType.Folder, 1),
        L(6, 5, "Sunday pasta", LinkType.Notes, 1, notes: "Garlic, olive oil"),
        L(7, null, "Build server", LinkType.EventAutomation, 3),
        L(8, null, "Atlas", LinkType.WebUrl, 3, url: "https://atlas.example.org"),
    ];

    [Fact]
    public void Build_NestsAllTypes_InWindowsOrder_AndRestoresExpansion()
    {
        var roots = LinkTreeModel.Build(Library);
        Assert.Equal(["Personal", "Work", "Atlas", "Build server"], roots.Select(n => n.Name));
        var work = roots[1];
        Assert.True(work.IsExpanded);
        Assert.False(roots[0].IsExpanded);
        Assert.Equal(["Design", "Team docs"], work.Children.Select(n => n.Name));
        Assert.Equal("Figma board", Assert.Single(work.Children[0].Children).Name);
        Assert.Same(work, work.Children[0].Parent);
        // Windows-only types stay in the tree (as on Windows) but are flagged.
        Assert.False(roots[3].IsSupported);
        Assert.True(roots[2].IsSupported);
        Assert.Equal(8, roots.SelectMany(r => r.SelfAndDescendants()).Count());
    }

    [Fact]
    public void Search_KeepsMatchesAndTheirFolders_ExpandedForDisplayOnly()
    {
        var persisted = new List<(int, bool)>();
        var roots = LinkTreeModel.Build(Library, "figma", (n, v) => persisted.Add((n.Link.Id, v)));
        var work = Assert.Single(roots);
        var design = Assert.Single(work.Children);
        Assert.Equal("Figma board", Assert.Single(design.Children).Name);
        Assert.True(design.IsExpanded);
        Assert.False(Library[1].IsExpanded); // display expansion does not touch the stored value
        Assert.Empty(persisted);
        // A matching folder keeps its whole subtree; note text matches too; no match → empty.
        Assert.Equal(["Design", "Team docs"], Assert.Single(LinkTreeModel.Build(Library, "WORK")).Children.Select(n => n.Name));
        Assert.Equal("Sunday pasta", Assert.Single(Assert.Single(LinkTreeModel.Build(Library, "olive")).Children).Name);
        Assert.Empty(LinkTreeModel.Build(Library, "nothing-matches"));
    }

    [Fact]
    public void Expansion_UserTogglesAreReported_DisplayExpansionIsNot()
    {
        var persisted = new List<(int, bool)>();
        var library = Library.Select(l => L(l.Id, l.ParentId, l.Name, l.Type, l.SortOrder, l.IsExpanded)).ToArray();
        var roots = LinkTreeModel.Build(library, null, (n, v) => persisted.Add((n.Link.Id, v)));
        var personal = roots[0];
        personal.ShowExpanded();
        Assert.Empty(persisted);
        personal.IsExpanded = false;
        personal.IsExpanded = true;
        Assert.Equal([(5, false), (5, true)], persisted);
        Assert.True(library.Single(l => l.Id == 5).IsExpanded);
    }

    [Fact]
    public void ResolveDrop_FollowsWindowsRules_AndRejectsCycles()
    {
        Link Get(int id) => Library.Single(l => l.Id == id);
        Assert.Equal(new DropPlacement(5, null), LinkTreeModel.ResolveDrop(Library, Get(8), Get(5)));   // onto folder: append inside
        Assert.Equal(new DropPlacement(1, 3), LinkTreeModel.ResolveDrop(Library, Get(8), Get(4)));      // onto item: sibling after it
        Assert.Equal(new DropPlacement(null, null), LinkTreeModel.ResolveDrop(Library, Get(3), null));  // empty space: top level
        Assert.Null(LinkTreeModel.ResolveDrop(Library, Get(1), Get(1)));                                // self
        Assert.Null(LinkTreeModel.ResolveDrop(Library, Get(1), Get(2)));                                // into own subfolder
        Assert.Null(LinkTreeModel.ResolveDrop(Library, Get(1), Get(3)));                                // next to own descendant
        Assert.NotNull(LinkTreeModel.ResolveDrop(Library, Get(2), Get(5)));
    }

    [AvaloniaTheory]
    [InlineData(LinkType.Folder)][InlineData(LinkType.WebUrl)][InlineData(LinkType.Notes)][InlineData(LinkType.StickyNote)]
    [InlineData(LinkType.ToDo)][InlineData(LinkType.Terminal)][InlineData(LinkType.Spreadsheet)][InlineData(LinkType.FilePath)]
    public void Visuals_GiveEveryTypeAParseableIcon(LinkType type)
    {
        var (icon, tint) = LinkTypeVisuals.For(type);
        Assert.NotNull(Avalonia.Media.Geometry.Parse(icon));
        Assert.True(Avalonia.Media.Color.TryParse(tint, out _));
    }

    [Fact]
    public void Visuals_DistinguishTypes_AndLabelWindowsOnlyItems()
    {
        Assert.NotEqual(LinkTypeVisuals.For(LinkType.Folder).Icon, LinkTypeVisuals.For(LinkType.WebUrl).Icon);
        Assert.NotEqual(LinkTypeVisuals.For(LinkType.Notes).Icon, LinkTypeVisuals.For(LinkType.StickyNote).Icon);
        Assert.Equal("Windows only · EventAutomation", LinkTypeVisuals.Describe(L(1, null, "x", LinkType.EventAutomation)));
        Assert.Equal("Terminal · shell", LinkTypeVisuals.Describe(L(1, null, "x", LinkType.Terminal)));
        Assert.Equal("Server · not set up", LinkTypeVisuals.Describe(L(1, null, "x", LinkType.Server)));
        Assert.Equal("Folder", LinkTypeVisuals.Describe(L(1, null, "x", LinkType.Folder)));
    }

    [Fact]
    public async Task Workspace_MoveAndExpansion_UseTheSharedSchema()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Tree-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            foreach (var seed in (await workspace.ReadLibraryAsync()).Where(link => link.ParentId == null))
                await workspace.DeleteAsync(seed.Id);
            var folder = await workspace.SaveLinkAsync(new(0, null, "Work", LinkType.Folder, "", "", ""));
            var sub = await workspace.SaveLinkAsync(new(0, folder.Id, "Design", LinkType.Folder, "", "", ""));
            var link = await workspace.SaveLinkAsync(new(0, null, "Docs", LinkType.WebUrl, "https://example.org", "", ""));
            var changed = 0;
            workspace.Changed += (_, _) => changed++;

            await workspace.MoveAsync(link.Id, folder.Id);
            var library = await workspace.ReadLibraryAsync();
            var moved = library.Single(l => l.Id == link.Id);
            Assert.Equal(folder.Id, moved.ParentId);
            Assert.True(moved.SortOrder > library.Single(l => l.Id == sub.Id).SortOrder);
            Assert.Equal(1, changed);
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.MoveAsync(folder.Id, sub.Id));
            Assert.Null((await workspace.ReadLibraryAsync()).Single(l => l.Id == folder.Id).ParentId);

            var updatedBefore = library.Single(l => l.Id == folder.Id).UpdatedAt;
            await workspace.SetExpandedAsync(folder.Id, true);
            var stored = (await workspace.ReadLibraryAsync()).Single(l => l.Id == folder.Id);
            Assert.True(stored.IsExpanded);
            Assert.Equal(updatedBefore, stored.UpdatedAt);
            Assert.Equal(1, changed); // expanding never rebuilds windows
            await workspace.SetExpandedAsync(folder.Id, false);
            Assert.False((await workspace.ReadLibraryAsync()).Single(l => l.Id == folder.Id).IsExpanded);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [AvaloniaFact]
    public async Task MainWindow_Tree_SelectionOpenSearchExpansionMenuAndDragDrop()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-TreeUi-" + Guid.NewGuid().ToString("N"));
        var output = Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR") ?? Path.Combine(directory, "headless");
        Directory.CreateDirectory(output);
        var process = new FakeProcess();
        MainWindow? main = null;
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), process);
            await workspace.InitializeAsync();
            foreach (var seed in (await workspace.ReadLibraryAsync()).Where(link => link.ParentId == null))
                await workspace.DeleteAsync(seed.Id);
            var work = await workspace.SaveLinkAsync(new(0, null, "Work", LinkType.Folder, "", "", ""));
            var design = await workspace.SaveLinkAsync(new(0, work.Id, "Design", LinkType.Folder, "", "", ""));
            await workspace.SaveLinkAsync(new(0, work.Id, "Team docs", LinkType.WebUrl, "https://example.org/docs", "", "work"));
            var figma = await workspace.SaveLinkAsync(new(0, design.Id, "Figma board", LinkType.WebUrl, "https://figma.com/file/x", "", "design"));
            await workspace.SaveLinkAsync(new(0, design.Id, "Brand guide", LinkType.FilePath, "/Users/robi/Documents/Brand.pdf", "", ""));
            var personal = await workspace.SaveLinkAsync(new(0, null, "Personal", LinkType.Folder, "", "", ""));
            await workspace.SaveLinkAsync(new(0, personal.Id, "Sunday pasta", LinkType.Notes, "", "Garlic, olive oil", ""));
            var calendar = await workspace.SaveLinkAsync(new(0, null, "Calendar", LinkType.WebUrl, "https://calendar.example.org", "", "daily"));
            await workspace.SetExpandedAsync(work.Id, true);
            await workspace.SetExpandedAsync(design.Id, true);
            var preferences = await workspace.ReadPreferencesAsync();

            main = new MainWindow(workspace);
            await main.RefreshAsync();
            await Capture(main, "main-tree", output, preferences);
            var tree = main.GetVisualDescendants().OfType<TreeView>().Single();
            var list = main.GetVisualDescendants().OfType<ListBox>().Single();
            Assert.Equal(["Work", "Personal", "Calendar"], main.TreeRoots.Select(n => n.Name));
            var workNode = main.TreeRoots[0];
            Assert.True(workNode.IsExpanded);
            TreeViewItem ItemFor(string name) => tree.GetVisualDescendants().OfType<TreeViewItem>()
                .Single(i => (i.DataContext as LinkTreeNode)?.Name == name);
            Assert.True(ItemFor("Work").IsExpanded);
            Assert.True(ItemFor("Figma board").IsVisible);   // restored expansion shows nested items
            Assert.False(ItemFor("Personal").IsExpanded);

            // Selecting a folder drives the list; selecting an item shows its folder with it selected.
            tree.SelectedItem = workNode;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(work.Id, main.CurrentFolder);
            Assert.Equal(["Design", "Team docs"], list.Items.Cast<Link>().Select(l => l.Name));
            tree.SelectedItem = LinkTreeModel.Find(main.TreeRoots, figma.Id);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(design.Id, main.CurrentFolder);
            Assert.Equal(figma.Id, Assert.IsType<Link>(list.SelectedItem).Id);
            await Capture(main, "main-tree-selected", output, preferences);

            // Enter on an item opens it through the platform opener.
            var calls = process.Calls.Count;
            tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            for (var i = 0; i < 100 && process.Calls.Count == calls; i++) await Task.Delay(10);
            Assert.Contains(process.Calls.Skip(calls), c => c.Arguments.Contains("https://figma.com/file/x"));

            // Expanding a folder in the tree is remembered in the shared database.
            ItemFor("Personal").IsExpanded = true;
            for (var i = 0; i < 100 && !(await workspace.ReadLibraryAsync()).Single(l => l.Id == personal.Id).IsExpanded; i++) await Task.Delay(10);
            Assert.True((await workspace.ReadLibraryAsync()).Single(l => l.Id == personal.Id).IsExpanded);

            // Search filters the tree to matches and their folders.
            var search = main.GetVisualDescendants().OfType<TextBox>().Single();
            await workspace.SetExpandedAsync(design.Id, false);
            await main.RefreshAsync();
            search.Text = "figma";
            Dispatcher.UIThread.RunJobs();
            var filtered = Assert.Single(main.TreeRoots);
            var filteredDesign = Assert.Single(filtered.Children);
            Assert.True(filteredDesign.IsExpanded);
            Assert.Equal("Figma board", Assert.Single(filteredDesign.Children).Name);
            await Capture(main, "main-tree-search", output, preferences);
            Assert.False((await workspace.ReadLibraryAsync()).Single(l => l.Id == design.Id).IsExpanded);
            search.Text = "";
            Dispatcher.UIThread.RunJobs();

            // Context menu: Windows tree actions; "Move to top level" really moves.
            var calendarMenu = main.BuildNodeMenu(LinkTreeModel.Find(main.TreeRoots, calendar.Id)!);
            var headers = calendarMenu.Items.OfType<MenuItem>().ToDictionary(m => (string)m.Header!);
            Assert.Equal(["Open", "Edit…", "Rename…", "Cut", "Copy", "Paste here", "Duplicate", "Add to Favorites", "Copy URL",
                "New item here…", "New folder here…", "Move to top level", "Delete…", "Refresh"], headers.Keys);
            Assert.False(headers["Paste here"].IsEnabled); // Nothing cut or copied yet.
            Assert.False(headers["Move to top level"].IsEnabled);
            var figmaMenu = main.BuildNodeMenu(LinkTreeModel.Find(main.TreeRoots, figma.Id)!);
            figmaMenu.Items.OfType<MenuItem>().Single(m => (string)m.Header! == "Move to top level")
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            for (var i = 0; i < 100 && (await workspace.ReadLibraryAsync()).Single(l => l.Id == figma.Id).ParentId != null; i++) await Task.Delay(10);
            Assert.Null((await workspace.ReadLibraryAsync()).Single(l => l.Id == figma.Id).ParentId);
            for (var i = 0; i < 100 && LinkTreeModel.Find(main.TreeRoots, figma.Id)?.Parent != null; i++) await Task.Delay(10);
            Assert.Contains(main.TreeRoots, n => n.Link.Id == figma.Id);

            // Drag and drop through headless input: Calendar onto the Personal folder.
            main.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var target = ItemFor("Personal").GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Personal");
            var point = target.TranslatePoint(new Point(10, 6), main)!.Value;
#pragma warning disable CS0618
            var data = new DataObject();
            data.Set(MainWindow.LinkFormat, calendar.Id.ToString());
            main.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Move, RawInputModifiers.None);
            main.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Move, RawInputModifiers.None);
            Assert.Contains("dropTarget", ItemFor("Personal").Classes);
            main.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Move, RawInputModifiers.None);
#pragma warning restore CS0618
            for (var i = 0; i < 100 && (await workspace.ReadLibraryAsync()).Single(l => l.Id == calendar.Id).ParentId != personal.Id; i++) await Task.Delay(10);
            Assert.Equal(personal.Id, (await workspace.ReadLibraryAsync()).Single(l => l.Id == calendar.Id).ParentId);
            Assert.DoesNotContain("dropTarget", ItemFor("Personal").Classes);

            // A folder can't go into its own subfolder; Windows-only items explain instead of failing silently.
            await Assert.ThrowsAsync<InvalidOperationException>(() => main.MoveAsync(work, design));
            var terminal = new Link { Id = -1, Name = "Build server", Type = LinkType.EventAutomation };
            Assert.Contains("Windows app", (await Assert.ThrowsAsync<InvalidOperationException>(() => main.OpenAsync(terminal))).Message);
        }
        finally
        {
            main?.Close();
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory) && !output.StartsWith(directory, StringComparison.Ordinal)) Directory.Delete(directory, true);
        }
    }

    private static async Task Capture(GlassWindow window, string name, string output, MacPreferences preferences)
    {
        window.ApplyAppearance(preferences);
        window.Show();
        window.UpdateLayout();
        await Task.Delay(30);
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(output, name + "-headless.png"));
    }
}
