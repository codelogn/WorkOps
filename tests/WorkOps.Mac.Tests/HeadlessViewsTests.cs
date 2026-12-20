using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using WinWork.Core.Services;
using WinWork.Models;
using WorkOps.Mac.Views;

[assembly: AvaloniaTestApplication(typeof(WorkOps.Mac.Tests.TestAppBuilder))]

namespace WorkOps.Mac.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class HeadlessViewsTests
{
    [AvaloniaFact]
    public async Task RealViews_RenderHeadlessly_AndQuickNoteSaveUsesTheDatabase()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Render-" + Guid.NewGuid().ToString("N"));
        var output = Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR") ?? Path.Combine(directory, "headless");
        Directory.CreateDirectory(output);
        var windows = new List<Window>();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
                foreach (var seed in (await workspace.ReadLibraryAsync()).Where(link => link.ParentId == null))
                    await workspace.DeleteAsync(seed.Id);
            var preferences = await workspace.ReadPreferencesAsync();
            var main = new MainWindow(workspace);
            windows.Add(main);
            await main.RefreshAsync();
            await Capture(main, "main-empty", output, preferences);
            await workspace.SaveLinkAsync(new(0, null, "Avalonia documentation", LinkType.WebUrl,
                "https://docs.avaloniaui.net", "", "development, reference"));
            await workspace.SaveLinkAsync(new(0, null, "Open-Meteo", LinkType.WebUrl,
                "https://open-meteo.com", "", "weather"));
            await workspace.SaveQuickNoteAsync("Plan the next release\nKeep the first version focused.");
            await main.RefreshAsync();
            await Capture(main, "main-library", output, preferences);
            var rowTexts = main.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Assert.Equal(3, rowTexts.Count(t => t.StartsWith("Created ")));
            Assert.Equal(3, rowTexts.Count(t => t.StartsWith("Updated ")));
            var search = main.GetVisualDescendants().OfType<TextBox>().Single();
            search.Text = "Avalonia";
            await Task.Delay(30);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(main.GetVisualDescendants().OfType<ListBox>().Single().Items);
            await Capture(main, "main-search", output, preferences);
            search.Text = "";
            using var notifications = new Platform.MacNotifications(new FakeProcess());
            using var tray = new Platform.MacTrayService(new FakeProcess(), notifications);
            tray.Initialize("WorkOps headless test");
            tray.RefreshMenu(await workspace.ReadHotNavsAsync(), await workspace.ReadLibraryAsync());
            var editor = new LinkEditorWindow(workspace, (await workspace.ReadLibraryAsync()).First(l => l.Type == LinkType.WebUrl));
            windows.Add(editor);
            await Capture(editor, "link-editor", output, preferences);
            var editorTexts = editor.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Assert.Single(editorTexts.Where(t => t.StartsWith("Created ")));
            Assert.Single(editorTexts.Where(t => t.StartsWith("Updated ")));
            var note = new QuickNoteWindow(workspace) { NoteText = "A new idea, ready to save.\nEvery save is an independent note." };
            windows.Add(note);
            await Capture(note, "quick-note", output, preferences);
            var before = (await workspace.ReadLibraryAsync()).Count;
            var save = note.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Save new note");
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 100 && (await workspace.ReadLibraryAsync()).Count == before; i++) await Task.Delay(10);
            Assert.Equal(before + 1, (await workspace.ReadLibraryAsync()).Count);
            Assert.Empty(note.NoteText);
            note.SetExpanded(false);
            await Capture(note, "quick-note-collapsed", output, preferences);
            var weather = new WeatherWindow(workspace);
            windows.Add(weather);
            weather.DisplayForecast(new("Dhaka", "Dhaka, Bangladesh", DateTimeOffset.UtcNow, 21600,
                Enumerable.Range(0, 7).Select(i => new WeatherDay(DateOnly.FromDateTime(DateTime.Today).AddDays(i),
                    26 + i, 17 + i, (WeatherCondition)(i % 7))).ToArray()), "C");
            await Capture(weather, "weather", output, preferences);
            var recent = new RecentItemsWindow(workspace, new RecentItemsService(new Platform.MacRecentItemsSource(new FakeProcess())), new FakeProcess());
            windows.Add(recent);
            recent.DisplayItems([
                new("Project brief.pdf", "/Users/fixture/Documents/Project brief.pdf", DateTimeOffset.UtcNow, RecentItemKind.File),
                new("Notes.app", "/Applications/Notes.app", DateTimeOffset.UtcNow.AddMinutes(-8), RecentItemKind.App),
                new("Avalonia documentation", "https://docs.avaloniaui.net", DateTimeOffset.UtcNow.AddHours(-1), RecentItemKind.Site)]);
            await Capture(recent, "recent-items", output, preferences);
            var settings = new SettingsWindow(workspace, preferences with { City = "Dhaka" }, _ => Task.CompletedTask);
            windows.Add(settings);
            await Capture(settings, "settings", output, preferences);
            var tabs = settings.GetVisualDescendants().OfType<TabControl>().Single();
            tabs.SelectedIndex = 1;
            await Capture(settings, "settings-widgets", output, preferences);
            tabs.SelectedIndex = 2;
            await Capture(settings, "settings-data", output, preferences);
            var confirm = new ConfirmWindow("Delete “Project brief”?", "This removes the link, not the file on disk.");
            windows.Add(confirm);
            await Capture(confirm, "delete-confirmation", output, preferences);
        }
        finally
        {
            foreach (var window in windows) window.Close();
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
