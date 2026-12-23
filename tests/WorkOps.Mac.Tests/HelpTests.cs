using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using WorkOps.Mac.Views;

namespace WorkOps.Mac.Tests;

public sealed class HelpTests
{
    [Fact]
    public void Parse_ReadsTheMarkdownThatTheTopicsUse()
    {
        var blocks = HelpTopics.Parse("# Title\r\n\r\nPlain **bold & more** and `code`.\r\n## Heading\r\n1. First\r\n2. Second\r\n- Bullet\r\n- [LAN](winwork:topic/sync-lan)\r\n- [Other](winwork:topic/settings)\r\n");
        Assert.Equal([HelpBlockKind.Title, HelpBlockKind.Paragraph, HelpBlockKind.Heading, HelpBlockKind.Number, HelpBlockKind.Number,
            HelpBlockKind.Bullet, HelpBlockKind.Bullet, HelpBlockKind.Bullet], blocks.Select(b => b.Kind));
        Assert.Equal([new HelpRun("Plain "), new HelpRun("bold & more", Bold: true), new HelpRun(" and "), new HelpRun("code", Code: true), new HelpRun(".")], blocks[1].Runs);
        Assert.Equal(2, blocks[4].Number);
        Assert.Equal("sync-lan", Assert.Single(blocks[6].Runs).Topic);
        Assert.Null(Assert.Single(blocks[7].Runs).Topic); // Only the Windows app has that topic.
    }

    [Theory]
    [InlineData(HelpTopics.LanSync)]
    [InlineData(HelpTopics.RemoteSync)]
    public void Topics_AreEmbeddedAndLeaveNoMarkdownBehind(string id)
    {
        var blocks = HelpTopics.Load(id);
        Assert.Equal(HelpBlockKind.Title, blocks[0].Kind);
        Assert.Contains(blocks, b => b.Kind == HelpBlockKind.Number);
        Assert.Contains(blocks, b => b.Text.StartsWith("Do I need a key?", StringComparison.Ordinal));
        Assert.All(blocks, b => { Assert.DoesNotContain("**", b.Text); Assert.DoesNotContain("`", b.Text); Assert.DoesNotContain("](", b.Text); });
    }

    [Fact]
    public void UnknownTopic_SaysSo() => Assert.Throws<InvalidOperationException>(() => HelpTopics.Load("nope"));

    [AvaloniaFact]
    public void HelpWindow_ShowsATopicAndSwitches()
    {
        var window = new HelpWindow(HelpTopics.LanSync);
        window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
        if (Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR") is { } output) Render(window, Path.Combine(output, "help-lan-sync-headless.png"));
        Assert.Equal(HelpTopics.LanSync, window.Topic);
        var link = window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == "Set up a remote server");
        link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(HelpTopics.RemoteSync, window.Topic);
        window.Close();
    }

    [AvaloniaFact]
    public async Task LanSyncPanel_OffersTheStepsAndHidesCopyKeyWithoutAKey()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Help-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var settings = new SettingsWindow(workspace, await workspace.ReadPreferencesAsync(), _ => Task.CompletedTask);
            settings.Height = 1500;
            settings.Show(); settings.SelectSection("LAN sync");
            settings.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var buttons = settings.GetLogicalDescendants().OfType<Button>().ToArray();
            Assert.Contains(buttons, b => b.Name == "SyncHelp" && b.Content as string == "How to set up LAN sync");
            Assert.False(buttons.Single(b => b.Name == "CopyHostKey").IsVisible);
            Assert.Contains(settings.GetLogicalDescendants().OfType<TextBlock>(), t => (t.Text ?? "").StartsWith("Step 1.", StringComparison.Ordinal));
            if (Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR") is { } output) Render(settings, Path.Combine(output, "settings-lan-sync-headless.png"));
            settings.Close();
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(directory, true);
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
