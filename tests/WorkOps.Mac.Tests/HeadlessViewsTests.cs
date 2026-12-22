using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Input;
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
                    26 + i, 17 + i, (WeatherCondition)(i % 7))).ToArray(), new WeatherCurrent(12, 9, WeatherCondition.PartlyCloudy)), "C");
            await Capture(weather, "weather", output, preferences);
            Assert.Equal("Now 12°C, Partly cloudy, feels like 9°C", ToolTip.GetTip(weather));
            var today = weather.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Today");
            var current = weather.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == ToolTip.GetTip(weather) as string);
            Assert.False(current.IsVisible);
            var todayPoint = today.TranslatePoint(new Point(10, 8), weather)!.Value;
            weather.MouseMove(todayPoint);
            weather.MouseDown(todayPoint, MouseButton.Left);
            weather.MouseUp(todayPoint, MouseButton.Left);
            Assert.True(current.IsVisible);
            await Capture(weather, "weather-current-pinned", output, preferences);
            todayPoint = today.TranslatePoint(new Point(10, 8), weather)!.Value;
            weather.MouseDown(todayPoint, MouseButton.Left);
            weather.MouseUp(todayPoint, MouseButton.Left);
            Assert.False(current.IsVisible);
            weather.DisplayForecast(new("Dhaka", "Dhaka", DateTimeOffset.UtcNow, 0,
                Enumerable.Range(0, 7).Select(i => new WeatherDay(DateOnly.FromDateTime(DateTime.Today).AddDays(i),
                    20, 10, WeatherCondition.Clear)).ToArray(), new WeatherCurrent(12, 9, WeatherCondition.PartlyCloudy)), "F");
            Assert.Equal("Now 54°F, Partly cloudy, feels like 48°F", ToolTip.GetTip(weather));
            weather.Position = new PixelPoint(20000, -20000);
            await weather.SavePositionAsync();
            var saved = weather.Position;
            Assert.NotEqual(new PixelPoint(20000, -20000), saved);
            Assert.Equal(saved.X.ToString(), await workspace.ReadSettingAsync("Mac.Weather.Left"));
            Assert.Equal(saved.Y.ToString(), await workspace.ReadSettingAsync("Mac.Weather.Top"));
            weather.Position = new PixelPoint(0, 0);
            await weather.RestorePositionAsync();
            Assert.Equal(saved, weather.Position);
            weather.DisplayForecast(new("Dhaka", "Dhaka", DateTimeOffset.UtcNow, 0,
                Enumerable.Range(0, 7).Select(i => new WeatherDay(DateOnly.FromDateTime(DateTime.Today).AddDays(i),
                    20, 10, WeatherCondition.Clear)).ToArray()), "C");
            Assert.Null(ToolTip.GetTip(weather));
            Assert.False(current.IsVisible);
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
            settings.SelectSection("LAN sync");
            await Capture(settings, "settings-lan", output, preferences);
            Assert.Contains(settings.GetVisualDescendants().OfType<CheckBox>(), c => Equals(c.Content, "Share on local network"));
            var keyInput = settings.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == "PairKey");
            keyInput.Text = "transient-test-secret";
            settings.SelectSection("General");
            Dispatcher.UIThread.RunJobs();
            Assert.True(string.IsNullOrEmpty(keyInput.Text));
            settings.SelectSection("LAN sync");
            await Capture(settings, "settings-lan", output, preferences);

            settings.SelectSection("Widgets & privacy");
            await Capture(settings, "settings-widgets", output, preferences);
            settings.SelectSection("Data");
            await Capture(settings, "settings-data", output, preferences);
            foreach (var section in settings.Sections)
            {
                settings.SelectSection(section.Title);
                Assert.Equal(section.Title, settings.SelectedSection?.Title);
                await Capture(settings, "settings-" + section.Title.Split(' ')[0].ToLowerInvariant(), output, preferences);
            }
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

    [AvaloniaTheory]
    [InlineData("bad", "100")]
    [InlineData("20000", "-20000")]
    [InlineData("-20000", "20000")]
    public async Task Weather_RestoresSavedPosition_InsideVisibleScreen(string left, string top)
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Weather-" + Guid.NewGuid().ToString("N"));
        using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
        await workspace.InitializeAsync();
        await workspace.SetSettingAsync("Mac.Weather.Left", left);
        await workspace.SetSettingAsync("Mac.Weather.Top", top);
        var window = new WeatherWindow(workspace);
        try
        {
            window.Show();
            await window.RestorePositionAsync();
            var area = window.Screens.All[0].WorkingArea;
            Assert.InRange(window.Position.X, area.X, area.Right - 1);
            Assert.InRange(window.Position.Y, area.Y, area.Bottom - 1);
            await window.SavePositionAsync();
            Assert.Equal(window.Position.X.ToString(), await workspace.ReadSettingAsync("Mac.Weather.Left"));
        }
        finally
        {
            window.Close();
            await Task.Delay(30);
            SqliteConnection.ClearAllPools();
        }
    }

    [AvaloniaFact]
    public async Task Weather_DraggingToday_DoesNotPinCurrent()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Weather-" + Guid.NewGuid().ToString("N"));
        using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
        await workspace.InitializeAsync();
        var window = new WeatherWindow(workspace);
        try
        {
            window.DisplayForecast(new("London", "London", DateTimeOffset.UtcNow, 0,
                Enumerable.Range(0, 7).Select(i => new WeatherDay(DateOnly.FromDateTime(DateTime.Today).AddDays(i),
                    20, 10, WeatherCondition.Clear)).ToArray(), new WeatherCurrent(12, 9, WeatherCondition.PartlyCloudy)), "C");
            window.Show();
            await window.RestorePositionAsync();
            window.UpdateLayout();
            var today = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Today");
            var point = today.TranslatePoint(new Point(10, 8), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.Position = new PixelPoint(window.Position.X + 10, window.Position.Y + 10);
            window.MouseUp(point, MouseButton.Left);
            var current = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == ToolTip.GetTip(window) as string);
            Assert.False(current.IsVisible);
            Assert.Contains("Open-Meteo", window.Status.Text);
        }
        finally
        {
            window.Close();
            await Task.Delay(30);
            SqliteConnection.ClearAllPools();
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
