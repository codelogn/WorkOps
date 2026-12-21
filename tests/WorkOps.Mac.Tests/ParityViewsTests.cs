using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using WinWork.Models;
using WorkOps.Mac.Views;

namespace WorkOps.Mac.Tests;

/// <summary>Headless renders and interactions of the parity windows (not macOS runtime screenshots).</summary>
public class ParityViewsTests
{
    private static async Task<(MacWorkspace Workspace, string Dir, string Output)> SetupAsync()
    {
        var dir = Path.Combine(Path.GetTempPath(), "WorkOps-ParityViews-" + Guid.NewGuid().ToString("N"));
        var output = Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR") ?? Path.Combine(dir, "headless");
        Directory.CreateDirectory(output);
        var workspace = new MacWorkspace(Path.Combine(dir, "workops.db"), new FakeProcess());
        await workspace.InitializeAsync();
        foreach (var seed in (await workspace.ReadLibraryAsync()).Where(l => l.ParentId == null)) await workspace.DeleteAsync(seed.Id);
        return (workspace, dir, output);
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

    private static void Cleanup(string dir, string output)
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir) && !output.StartsWith(dir, StringComparison.Ordinal)) Directory.Delete(dir, true);
    }

    [AvaloniaFact]
    public async Task Editor_ShowsOnlyTheChosenTypesSection_AndBuildsServerAndServiceEdits()
    {
        var (workspace, dir, output) = await SetupAsync();
        try
        {
            using (workspace)
            {
                var preferences = await workspace.ReadPreferencesAsync();
                var editor = new LinkEditorWindow(workspace, initialType: LinkType.Server);
                await Capture(editor, "editor-server", output, preferences);
                Assert.True(editor.HostBox.IsEffectivelyVisible);
                Assert.False(editor.UrlBox.IsEffectivelyVisible);
                editor.NameBox.Text = "Prod"; editor.HostBox.Text = "prod.example"; editor.UserBox.Text = "ops"; editor.PortBox.Text = "2222";
                editor.KeyBox.Text = "~/.ssh/id_ed25519";
                var edit = editor.BuildEdit();
                var server = ServerConfig.FromJson(edit.ServerConfigJson)!;
                Assert.Equal(("prod.example", 2222, "ops", "~/.ssh/id_ed25519"), (server.Host, server.Port, server.Username, server.KeyPath));
                Assert.Null(edit.ServerPassword);
                editor.PortBox.Text = "70000";
                Assert.Throws<ArgumentException>(() => editor.BuildEdit());
                editor.Close();

                var service = new LinkEditorWindow(workspace, initialType: LinkType.WebService);
                await Capture(service, "editor-web-service", output, preferences);
                service.NameBox.Text = "Create"; service.MethodBox.SelectedItem = "POST"; service.ServiceUrlBox.Text = "https://api.example/x";
                service.HeadersBox.Text = "Accept: application/json"; service.BodyTypeBox.SelectedIndex = 1; service.BodyBox.Text = "{}";
                var config = WebServiceConfig.FromJson(service.BuildEdit().WebServiceConfigJson)!;
                Assert.Equal(("POST", HttpBodyType.Json, "{}"), (config.Method, config.BodyType, config.Body));
                await service.SaveAsync();
                Assert.Equal(LinkType.WebService, Assert.Single(await workspace.ReadLibraryAsync()).Type);

                var terminals = new LinkEditorWindow(workspace, initialType: LinkType.Terminals);
                terminals.NameBox.Text = "Dev";
                terminals.Profiles.AddRow(new TerminalProfile { Name = "web", Mode = TerminalProfileMode.Local, Local = new() });
                await Capture(terminals, "editor-terminal-workspace", output, preferences);
                Assert.Equal("web", Assert.Single(TerminalsConfig.FromJson(terminals.BuildEdit().TerminalsConfigJson)!.Profiles).Name);
                terminals.Close();
            }
        }
        finally { Cleanup(dir, output); }
    }

    [AvaloniaFact]
    public async Task MainWindow_FavoritesRecentAndClipboard()
    {
        var (workspace, dir, output) = await SetupAsync();
        MainWindow? main = null;
        try
        {
            using (workspace)
            {
                var folder = await workspace.SaveItemAsync(new ItemEdit { Name = "Work", Type = LinkType.Folder });
                var docs = await workspace.SaveItemAsync(new ItemEdit { Name = "Docs", Type = LinkType.WebUrl, Url = "https://docs.example", IsFavorite = true });
                await workspace.SaveItemAsync(new ItemEdit { Name = "Deploy", Type = LinkType.Terminal, Command = "make deploy", ParentId = folder.Id });
                main = new MainWindow(workspace);
                main.Show();
                await main.RefreshAsync();
                main.ShowView(MainWindow.LibraryView.Favorites);
                Assert.Equal("Docs", Assert.Single(Rows(main)).Name);
                await Capture(main, "main-favorites", output, await workspace.ReadPreferencesAsync());
                main.ShowView(MainWindow.LibraryView.Recent);
                Assert.Empty(Rows(main));
                await workspace.MarkOpenedAsync(docs.Id);
                await main.RefreshAsync();
                Assert.Equal("Docs", Assert.Single(Rows(main)).Name);
                main.ShowView(MainWindow.LibraryView.Library);

                main.SetClipboard(docs, cut: false);
                await main.PasteAsync(folder.Id);
                Assert.Contains(await workspace.ReadLibraryAsync(), l => l.ParentId == folder.Id && l.Name == "Docs (Copy)");
                Assert.NotNull(main.ItemClip); // A copy can be pasted again.
                main.SetClipboard(docs, cut: true);
                await main.PasteAsync(folder.Id);
                Assert.Equal(folder.Id, (await workspace.ReadItemAsync(docs.Id))!.ParentId);
                Assert.Null(main.ItemClip); // A cut pastes once.
                var menu = main.BuildItemMenu((await workspace.ReadItemAsync(docs.Id))!).Items.OfType<MenuItem>().Select(m => (string)m.Header!).ToArray();
                Assert.Contains("Remove from Favorites", menu);
                Assert.Contains("Copy URL", menu);
                var deploy = (await workspace.ReadLibraryAsync()).Single(l => l.Name == "Deploy");
                Assert.Equal("Terminal · make deploy", LinkTypeVisuals.Describe(deploy));
            }
        }
        finally { main?.Close(); Cleanup(dir, output); }
    }

    private static Link[] Rows(MainWindow main) =>
        main.GetVisualDescendants().OfType<ListBox>().First().ItemsSource!.Cast<Link>().ToArray();

    [AvaloniaFact]
    public async Task Spreadsheet_EditsSortsReplacesAndSavesToTheSharedFormat()
    {
        var (workspace, dir, output) = await SetupAsync();
        try
        {
            using (workspace)
            {
                var item = await workspace.SaveItemAsync(new ItemEdit { Name = "Budget", Type = LinkType.Spreadsheet });
                var window = new SpreadsheetWindow(workspace, item);
                window.Show();
                await window.LoadAsync();
                window.ImportText("Item,Cost\nRent,1200\nFood,300", tabs: false);
                Assert.Equal("Rent", window.Matrix[1][0]);
                Assert.Equal(1, window.ReplaceAll("food", "Groceries"));
                await Capture(window, "spreadsheet", output, await workspace.ReadPreferencesAsync());
                await window.SaveAsync();
                var saved = (await workspace.ReadItemAsync(item.Id))!;
                Assert.Contains("Groceries", saved.SpreadsheetSearchText);
                var config = SpreadsheetConfig.FromJson(saved.SpreadsheetConfigJson)!;
                Assert.Contains(config.Sheets[0].Cells, c => c is { R: 2, C: 0, Value: "Groceries" });
                window.Close();
            }
        }
        finally { Cleanup(dir, output); }
    }

    [AvaloniaFact]
    public async Task ManagementWindows_Render_AndTagSaveWorks()
    {
        var (workspace, dir, output) = await SetupAsync();
        try
        {
            using (workspace)
            {
                var preferences = await workspace.ReadPreferencesAsync();
                await workspace.SaveItemAsync(new ItemEdit { Name = "Docs", Type = LinkType.WebUrl, Url = "https://x.example", Tags = "reading" });
                var tags = new TagsWindow(workspace);
                await tags.RefreshAsync();
                await Capture(tags, "tags", output, preferences);
                tags.NameBox.Text = "travel"; tags.ColorBox.Text = "#30D158";
                await tags.SaveAsync();
                Assert.Contains(await workspace.ReadTagsAsync(), t => t.Tag.Name == "travel");
                var navs = new HotNavsWindow(workspace);
                await navs.RefreshAsync();
                await Capture(navs, "hot-navs", output, preferences);
                await Capture(new TransferWindow(workspace, ""), "import-export", output, preferences);
                await workspace.SaveItemAsync(new ItemEdit { Name = "Launch", Type = LinkType.ToDo, StartAtUtc = DateTime.UtcNow.AddHours(5) });
                var times = new TimesWindow(workspace);
                await times.RefreshAsync();
                await Capture(times, "times", output, preferences);
                Assert.Contains(times.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("In 4h") == true);
                var note = await workspace.SaveItemAsync(new ItemEdit { Name = "Sticky", Type = LinkType.StickyNote, Notes = "Call Sam", StickyNoteColor = "#FFF59D" });
                var sticky = new NoteWindow(workspace, note);
                await Capture(sticky, "sticky-note", output, preferences);
                sticky.Editor.Text = "Call Sam at 3";
                await sticky.SaveAsync();
                Assert.Equal("Call Sam at 3", (await workspace.ReadItemAsync(note.Id))!.Notes);
                foreach (var window in new Window[] { tags, navs, times, sticky }) window.Close();
            }
        }
        finally { Cleanup(dir, output); }
    }

    [AvaloniaFact]
    public async Task Shortcuts_CopyPasteDuplicate_IgnoreTextFields()
    {
        var (workspace, dir, output) = await SetupAsync();
        MainWindow? main = null;
        try
        {
            using (workspace)
            {
                var docs = await workspace.SaveItemAsync(new ItemEdit { Name = "Docs", Type = LinkType.WebUrl, Url = "https://docs.example" });
                main = new MainWindow(workspace);
                main.Show();
                await main.RefreshAsync();
                main.GetVisualDescendants().OfType<ListBox>().First().SelectedIndex = 0;
                main.GetVisualDescendants().OfType<ListBox>().First().Focus();
                Assert.True(main.HandleShortcut(Key.C, KeyModifiers.Meta));
                Assert.Equal(docs.Id, main.ItemClip!.Id);
                Assert.False(main.HandleShortcut(Key.C, KeyModifiers.Control)); // Cmd, not Ctrl, on Mac.
                Assert.True(main.HandleShortcut(Key.D, KeyModifiers.Meta));
                for (var i = 0; i < 100 && (await workspace.ReadLibraryAsync()).Count < 2; i++) await Task.Delay(10);
                Assert.Contains(await workspace.ReadLibraryAsync(), l => l.Name == "Docs (Copy)");
                main.FocusSearch();
                Assert.False(main.HandleShortcut(Key.V, KeyModifiers.Meta)); // The search box keeps its own paste.
            }
        }
        finally { main?.Close(); Cleanup(dir, output); }
    }
}
