using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using WorkOps.Mac.Views;

namespace WorkOps.Mac.Tests;

public class AppearanceLogicTests
{
    [Theory]
    [InlineData("#2B2D30", true)][InlineData("2b2d30", true)][InlineData("#FF2B2D30", true)]
    [InlineData("  #80112233 ", true)][InlineData("#FFF", false)][InlineData("#GG2D30", false)]
    [InlineData("red", false)][InlineData("", false)][InlineData(null, false)][InlineData("#1234567", false)]
    public void IsValidColor_MatchesSharedSettingsRule(string? value, bool expected) =>
        Assert.Equal(expected, MacAppearance.IsValidColor(value));

    [Theory]
    [InlineData("#2b2d30", "#FF2B2D30")][InlineData("2B2D30", "#FF2B2D30")]
    [InlineData(" #80aabbcc ", "#80AABBCC")][InlineData("#FF000000", "#FF000000")]
    public void TryNormalizeColor_ProducesWindowsPickerForm(string input, string expected)
    {
        Assert.True(MacAppearance.TryNormalizeColor(input, out var hex));
        Assert.Equal(expected, hex);
    }

    [Fact]
    public void TryNormalizeColor_RejectsInvalid_AndReturnsDefault()
    {
        Assert.False(MacAppearance.TryNormalizeColor("blue", out var hex));
        Assert.Equal(MacAppearance.DefaultColor, hex);
    }

    [Theory]
    [InlineData(0, 10)][InlineData(9.4, 10)][InlineData(54.5, 55)][InlineData(54.4, 54)]
    [InlineData(100, 100)][InlineData(180, 100)][InlineData(double.NaN, 95)]
    public void ClampOpacity_RoundsToWholePercentInRange(double input, int expected) =>
        Assert.Equal(expected, MacAppearance.ClampOpacity(input));

    [Fact]
    public void StyleFor_MatchesWindows_WholeWindowFadeOrWidgetBackground()
    {
        // Ordinary windows: the colour as saved (its own alpha) and WPF-style Window.Opacity.
        Assert.Equal((Color.Parse("#802B2D30"), 0.6), MacAppearance.StyleFor(60, "#802B2D30", widget: false));
        Assert.Equal(0.1, MacAppearance.StyleFor(1, "#2B2D30", widget: false).WindowOpacity); // clamped to 10%
        // Widgets: only the background alpha follows the opacity (replacing the colour's alpha), text stays solid.
        Assert.Equal((Color.FromArgb(153, 0x2B, 0x2D, 0x30), 1.0), MacAppearance.StyleFor(60, "#802B2D30", widget: true));
        Assert.Equal(255, MacAppearance.StyleFor(100, "#102030", widget: true).Background.A);
    }

    [Fact]
    public void BackgroundFor_FadesOnlyAlpha_AndMultipliesColorAlpha()
    {
        var solid = MacAppearance.BackgroundFor(95, "#2B2D30");
        Assert.Equal(Color.FromArgb(242, 0x2B, 0x2D, 0x30), solid);
        Assert.Equal(255, MacAppearance.BackgroundFor(100, "#FF102030").A);
        // A Windows-picked #80 colour at 50% → 0.5 × 128/255 ≈ 64.
        Assert.Equal(64, MacAppearance.BackgroundFor(50, "#80102030").A);
        Assert.Equal(26, MacAppearance.BackgroundFor(1, "#102030").A); // clamped to 10%
        Assert.Equal(Color.Parse("#2B2D30").R, MacAppearance.BackgroundFor(80, "not-a-colour").R);
    }

    [Fact]
    public void Presets_AreValidUniqueAndStartWithTheSharedDefault()
    {
        Assert.Equal(MacAppearance.DefaultColor, MacAppearance.Presets[0].Color);
        Assert.All(MacAppearance.Presets, p => Assert.True(MacAppearance.TryNormalizeColor(p.Color, out var n) && n == p.Color));
        Assert.Equal(MacAppearance.Presets.Count, MacAppearance.Presets.Select(p => p.Color).Distinct().Count());
        Assert.Equal("#FF2B2D30", MacAppearance.ToHex(MacAppearance.ParseColor("#2b2d30")));
        Assert.Equal("40%", MacAppearance.FormatOpacity(39.6));
    }

    [Fact]
    public void DefaultOpacity_MirrorsSharedSettingsEditionDefaults()
    {
        Assert.Equal(80, MacAppearance.DefaultOpacityFor(WinWork.Core.Utils.FeatureEdition.Free));
        Assert.Equal(95, MacAppearance.DefaultOpacityFor(WinWork.Core.Utils.FeatureEdition.Pro));
    }

    [Fact]
    public async Task DefaultOpacity_EqualsWhatSharedSettingsServiceReportsOnAFreshDatabase()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-AppearanceDefault-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var fresh = await workspace.ReadPreferencesAsync();
            Assert.Equal(MacAppearance.CurrentDefaultOpacity, fresh.Opacity);
            Assert.Equal(MacAppearance.DefaultColor, fresh.BackgroundColor);
        }
        finally { SqliteConnection.ClearAllPools(); try { Directory.Delete(directory, true); } catch { } }
    }

    [Fact]
    public async Task DebouncedSaver_SavesOnlyTheLatestValueAfterQuietPeriod()
    {
        var saves = new List<(int, string)>();
        var saver = new DebouncedAppearanceSaver((o, c) => { lock (saves) saves.Add((o, c)); return Task.CompletedTask; },
            TimeSpan.FromMilliseconds(80));
        saver.Schedule(90, "#FF000000");
        saver.Schedule(80, "#FF111111");
        saver.Schedule(70, "#FF222222");
        Assert.Empty(saves);
        await Task.Delay(400);
        Assert.Equal([(70, "#FF222222")], saves);
    }

    [Fact]
    public async Task DebouncedSaver_FlushSavesImmediately_AndReportsErrors()
    {
        var saves = 0;
        var saver = new DebouncedAppearanceSaver((_, _) => { saves++; return Task.CompletedTask; }, TimeSpan.FromMinutes(5));
        saver.Schedule(60, "#FF000000");
        await saver.FlushAsync();
        Assert.Equal(1, saves);
        await saver.FlushAsync(); // nothing pending
        Assert.Equal(1, saves);

        Exception? reported = null;
        var failing = new DebouncedAppearanceSaver((_, _) => throw new IOException("disk full"), TimeSpan.FromMinutes(5));
        failing.Saved += e => reported = e;
        failing.Schedule(60, "#FF000000");
        await failing.FlushAsync();
        Assert.IsType<IOException>(reported);
        Assert.Same(reported, failing.LastError);
    }
}

public class AppearancePersistenceTests
{
    [Fact]
    public async Task SaveAppearance_WritesSharedWindowsKeys_AndRejectsInvalidWithoutPartialWrites()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Appearance-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess()))
            {
                await workspace.InitializeAsync();
                await workspace.SaveAppearanceAsync(72, "1b2838");
                Assert.Equal("72", await workspace.ReadSettingAsync("BackgroundOpacity"));
                Assert.Equal("#FF1B2838", await workspace.ReadSettingAsync("BackgroundColor"));
                var read = await workspace.ReadPreferencesAsync();
                Assert.Equal((72, "#FF1B2838"), (read.Opacity, read.BackgroundColor));

                await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => workspace.SaveAppearanceAsync(5, "#FF000000"));
                await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveAppearanceAsync(50, "tomato"));
                read = await workspace.ReadPreferencesAsync();
                Assert.Equal((72, "#FF1B2838"), (read.Opacity, read.BackgroundColor));

                // The full Settings save normalizes too, so Windows reads the same #AARRGGBB form.
                await workspace.SavePreferencesAsync(read with { BackgroundColor = "#332238", Opacity = 64 });
                Assert.Equal("#FF332238", await workspace.ReadSettingAsync("BackgroundColor"));
                Assert.Equal("64", await workspace.ReadSettingAsync("BackgroundOpacity"));
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }
}

public class AppearanceViewsTests
{
    private static Button Preset(AppearancePanel panel, string color) =>
        panel.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Tag, color));

    [AvaloniaFact]
    public void Panel_SliderReadout_ColorInputs_PresetsAndReset_RaiseValidChanges()
    {
        var panel = new AppearancePanel(95, "#2B2D30");
        var host = new Window { Content = panel, Width = 520, Height = 900 };
        host.Show();
        var changes = new List<(int Opacity, string Color)>();
        panel.Changed += (o, c) => changes.Add((o, c));
        var readout = panel.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "TransparencyReadout");
        Assert.Equal("95%", readout.Text);
        Assert.Equal("#FF2B2D30", panel.ColorInput.Text);
        Assert.Contains("selected", Preset(panel, MacAppearance.DefaultColor).Classes);

        panel.OpacitySlider.Value = 40;
        Assert.Equal("40%", readout.Text);
        Assert.Equal((40, "#FF2B2D30"), changes[^1]);

        panel.ColorInput.Text = "#12";
        Dispatcher.UIThread.RunJobs();
        Assert.False(panel.IsColorValid);
        var error = panel.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("error"));
        Assert.True(error.IsVisible);
        Assert.Single(changes);

        panel.ColorInput.Text = "1e3329";
        Dispatcher.UIThread.RunJobs();
        Assert.False(error.IsVisible);
        Assert.Equal((40, "#FF1E3329"), changes[^1]);
        Assert.Equal(Color.Parse("#1E3329"), panel.Picker.Color);
        Assert.Contains("selected", Preset(panel, "#FF1E3329").Classes);

        Preset(panel, "#FF332238").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("#FF332238", panel.ColorInput.Text);
        Assert.Equal((40, "#FF332238"), changes[^1]);
        Assert.DoesNotContain("selected", Preset(panel, MacAppearance.DefaultColor).Classes);

        panel.Picker.Color = Color.Parse("#204060");
        Assert.Equal("#FF204060", panel.ColorInput.Text);
        Assert.Equal((40, "#FF204060"), changes[^1]);

        panel.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ResetAppearance")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal((95, MacAppearance.DefaultColor), changes[^1]);
        Assert.Equal("95%", readout.Text);
        Assert.Equal(MacAppearance.DefaultColor, panel.ColorInput.Text);
        host.Close();

        var free = new AppearancePanel(40, "#000000", defaultOpacity: 80);
        free.Reset();
        Assert.Equal((80, MacAppearance.DefaultColor), (free.Opacity, free.Color));
    }

    [AvaloniaFact]
    public async Task Settings_LivePreviewsOpenWindows_AndPersistsDebouncedThroughSharedSettings()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-AppearanceLive-" + Guid.NewGuid().ToString("N"));
        var output = Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR");
        var windows = new List<Window>();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var preferences = await workspace.ReadPreferencesAsync();
            var other = new QuickNoteWindow(workspace);
            windows.Add(other);
            SettingsWindow? settings = null;
            settings = new SettingsWindow(workspace, preferences, _ => Task.CompletedTask,
                p => GlassWindow.ApplyAppearanceTo(windows, p), workspace.SaveAppearanceAsync, TimeSpan.FromMilliseconds(60))
                { Height = 1080 };
            windows.Add(settings);
            other.Show(); settings.Show();
            other.ApplyAppearance(preferences); settings.ApplyAppearance(preferences);

            settings.Appearance.OpacitySlider.Value = 70;
            settings.Appearance.SetColor("#332238", fromText: false);
            // Like Windows: Quick Notes (a widget) fades only its background; Settings fades as a whole.
            Assert.Equal(Color.FromArgb(178, 0x33, 0x22, 0x38), ((ISolidColorBrush)other.Background!).Color);
            Assert.Equal(1.0, other.Opacity);
            Assert.Equal(Color.Parse("#FF332238"), ((ISolidColorBrush)settings.Background!).Color);
            Assert.Equal(0.7, settings.Opacity, 3);
            Assert.Equal([WindowTransparencyLevel.Transparent], settings.TransparencyLevelHint);
            Assert.NotEqual("70", await workspace.ReadSettingAsync("BackgroundOpacity")); // debounced, not yet written

            await Task.Delay(500);
            Dispatcher.UIThread.RunJobs();
            var saved = await workspace.ReadPreferencesAsync();
            Assert.Equal((70, "#FF332238"), (saved.Opacity, saved.BackgroundColor));
            Assert.Equal("Appearance saved.", settings.Status.Text);
            if (output != null) Render(settings, Path.Combine(output, "settings-appearance-live-headless.png"));

            settings.Appearance.OpacitySlider.Value = 55; // closing flushes the pending save
            settings.Close();
            await Task.Delay(100);
            Assert.Equal("55", await workspace.ReadSettingAsync("BackgroundOpacity"));
        }
        finally
        {
            foreach (var window in windows) window.Close();
            await Task.Delay(30);
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    [AvaloniaFact]
    public async Task Settings_DefaultAppearanceTab_RendersFullHeight()
    {
        var output = Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR");
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-AppearanceRender-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var preferences = await workspace.ReadPreferencesAsync();
            var settings = new SettingsWindow(workspace, preferences, _ => Task.CompletedTask) { Height = 1080 };
            settings.Show();
            settings.SelectSection("Appearance");
            settings.ApplyAppearance(preferences);
            settings.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.NotNull(settings.GetVisualDescendants().OfType<Slider>().Single(s => s.Name == "TransparencySlider"));
            Assert.Equal(MacAppearance.Presets.Count, settings.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("swatch")));
            if (output != null) Render(settings, Path.Combine(output, "settings-appearance-headless.png"));
            settings.Close();
        }
        finally
        {
            await Task.Delay(30);
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch { }
        }
    }

    private static void Render(Window window, string path)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        using var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        frame!.Save(path);
    }
}
