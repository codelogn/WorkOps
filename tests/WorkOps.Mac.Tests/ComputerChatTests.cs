using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using WinWork.Core.FileSharing;
using WorkOps.Mac.Views;

namespace WorkOps.Mac.Tests;

/// <summary>The chat between two whole workspaces: real databases, real pairing, real HTTPS, and the Mac window.</summary>
[Collection("Mac LAN listener")]
public sealed class ComputerChatTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "WorkOps-Chat-" + Guid.NewGuid().ToString("N"));
    private readonly MacWorkspace _office, _mac;
    private readonly FakeProcess _process = new();
    public ComputerChatTests()
    {
        Directory.CreateDirectory(_directory);
        _office = new(Folder("office.db"), new FakeProcess()); _mac = new(Folder("mac.db"), _process);
    }
    public void Dispose() { _mac.Dispose(); _office.Dispose(); SqliteConnection.ClearAllPools(); try { Directory.Delete(_directory, true); } catch (IOException) { } }

    private string Folder(string name) => Path.Combine(_directory, name);
    private string Write(string path, string text) { path = Folder(path); File.WriteAllText(path, text); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5)); return path; }
    private static async Task Until(Func<bool> done, string what)
    {
        for (var end = DateTime.UtcNow.AddSeconds(30); DateTime.UtcNow < end; await Task.Delay(50)) if (done()) return;
        Assert.Fail("Timed out waiting: " + what);
    }

    private async Task PairAsync(bool on = true)
    {
        foreach (var (workspace, name) in new[] { (_office, "office"), (_mac, "mac") })
        {
            await workspace.InitializeAsync(); await workspace.PeerSync.RestoreAsync(); await workspace.Files.StartAsync();
            await workspace.Files.SetReceiveFolderAsync(Folder(name + "-received"));
        }
        await MacPairing.ShareAsync(_office); await MacPairing.PairAsync(_office, _mac, _process);
        if (!on) return;
        await _office.Files.SetEnabledAsync(true); await _mac.Files.SetEnabledAsync(true);
        await Until(() => _mac.Files.Peers().Any(p => p.Online) && _office.Files.Peers().Any(p => p.Online), "both to connect");
    }

    private static Button Button(Control window, string label) => window.GetLogicalDescendants().OfType<Button>().First(b => Label(b) == label && b.IsEffectivelyVisible);
    /// <summary>What a screen reader says: the name of a button that shows only a symbol, or its text.</summary>
    private static string? Label(Button button) => AutomationProperties.GetName(button) ?? button.Content as string;
    private static string[] Words(Control window) => window.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToArray();
    private static void Settle(ComputerChatWindow window) { window.Draw(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
    private static void Save(Window window, string name)
    {
        using var frame = window.CaptureRenderedFrame(); Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR") is { Length: > 0 } output) { Directory.CreateDirectory(output); frame.Save(Path.Combine(output, name)); }
    }

    [AvaloniaFact]
    public async Task Window_SendsShowsAndBlocks()
    {
        await PairAsync();
        string? revealed = null, opened = null;
        var window = new ComputerChatWindow(_mac.Files, p => { revealed = p; return Task.CompletedTask; }, p => { opened = p; return Task.CompletedTask; });
        window.ApplyAppearance(await _mac.ReadPreferencesAsync()); window.Show();
        try
        {
            var office = _mac.Files.Peers()[0]; var mac = _office.Files.Peers()[0];
            // Typed, and sent with Return; Shift+Return is a new line.
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "ChatInput");
            input.Focus(); window.KeyTextInput("cd ~/code/workops"); window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Shift); window.KeyTextInput("git pull && dotnet build");
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); Dispatcher.UIThread.RunJobs();
            Assert.Equal("", input.Text ?? "");
            await Until(() => _office.Files.Chat!.Count(mac.Id) == 1, "the text to arrive");
            Assert.Equal("cd ~/code/workops\ngit pull && dotnet build", _office.Files.Chat!.Messages(mac.Id)[0].Text);

            _office.Files.Chat!.SendText(mac.Id, "Build is green. Notes: https://example.com/notes?id=42", [mac]);
            await _office.Files.SendAsync([Write("Holiday plan.pdf", new string('x', 40_000))], mac); // Send to device shows here too.
            await _office.Files.SendAsync([Write("setup.command", "echo hi")], mac);
            await Until(() => _mac.Files.Chat!.Messages(office.Id) is { Count: 4 } all && all.All(m => !m.IsFile || m.State == ChatState.Delivered), "the answer and the files");
            Settle(window);
            var words = Words(window);
            foreach (var expected in new[] { "Host", "Connected", "Build is green. Notes: https://example.com/notes?id=42", "Holiday plan.pdf", "Delivered" }) Assert.Contains(expected, words);
            Button(window, "Open").RaiseEvent(new(Avalonia.Controls.Button.ClickEvent));
            Assert.Equal(Folder("mac-received/Holiday plan.pdf"), opened);
            Assert.Single(window.GetLogicalDescendants().OfType<Button>(), b => Label(b) == "Open"); // Not for the script.
            Button(window, "Show in Finder").RaiseEvent(new(Avalonia.Controls.Button.ClickEvent));
            Assert.Equal(opened, revealed);
            Button(window, "Copy").RaiseEvent(new(Avalonia.Controls.Button.ClickEvent)); Dispatcher.UIThread.RunJobs();
            Assert.Contains("Copied.", Words(window));
            Save(window, "computer-chat.png");
            // A symbol alone doesn't say what it does, so each has words for the mouse and for a screen reader.
            var symbols = window.GetLogicalDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content is Viewbox).ToArray();
            Assert.Superset(new HashSet<string?> { "Rename Host", "Block Host", ChatText.Delete, ChatText.SendFiles, ChatText.SendFolder, ChatText.SendButton, "Copy" }, symbols.Select(Label).ToHashSet());
            Assert.All(symbols, b => Assert.False(string.IsNullOrEmpty(Label(b)) || string.IsNullOrEmpty(ToolTip.GetTip(b) as string)));

            Button(window, "Block Host").RaiseEvent(new(Avalonia.Controls.Button.ClickEvent)); Settle(window);
            Assert.Contains(ChatText.BlockedHint, Words(window)); Assert.False(input.IsEffectivelyVisible);
            _office.Files.Chat!.SendText(mac.Id, "are you there?", [mac]);
            await Until(() => _office.Files.Chat!.Messages(mac.Id)[^1].To[0].State == ChatState.Failed, "the office PC to be told");
            Save(window, "computer-chat-blocked.png");
            Assert.Contains("Unblock", Words(window)); // In words, next to its symbol.
            Button(window, "Unblock Host").RaiseEvent(new(Avalonia.Controls.Button.ClickEvent)); Settle(window);
            Assert.True(input.IsEffectivelyVisible); Assert.Equal(4, _mac.Files.Chat!.Count(office.Id));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Icons_AreDrawnInsideTheirGrid()
    {
        Assert.All(ChatIcons.All, icon =>
        {
            var bounds = Avalonia.Media.Geometry.Parse(icon).Bounds; // The stroke adds 1 on each side.
            Assert.True(bounds.X >= 0.9 && bounds.Y >= 0.9 && bounds.Right <= 23.1 && bounds.Bottom <= 23.1 && bounds.Width > 12 && bounds.Height > 12, $"{bounds}: {icon}");
        });
        Assert.Equal(ChatIcons.All.Count, ChatIcons.All.Distinct().Count());
    }

    [AvaloniaFact]
    public async Task Window_WhileOff_OffersToTurnItOn()
    {
        await PairAsync(on: false);
        var window = new ComputerChatWindow(_mac.Files, _ => Task.CompletedTask, _ => Task.CompletedTask); window.Show();
        try
        {
            Settle(window);
            var on = window.GetLogicalDescendants().OfType<CheckBox>().Single(c => c.Name == "ChatOn");
            Assert.True(on.IsEffectivelyVisible);
            on.IsChecked = true;
            await Until(() => _mac.Files.Enabled, "it to turn on");
            Settle(window); Assert.False(on.IsEffectivelyVisible);
            Assert.Contains("Host", Words(window));
        }
        finally { window.Close(); }
    }

    [Fact]
    public async Task AfterARestart_WhileTheSharingComputerIsOff_TheOthersAreStillThereToWriteTo()
    {
        await PairAsync();
        var process = new FakeProcess(); using var laptop = new MacWorkspace(Folder("laptop.db"), process);
        await laptop.InitializeAsync(); await laptop.PeerSync.RestoreAsync(); await laptop.Files.StartAsync();
        await MacPairing.PairAsync(_office, laptop, process); await laptop.Files.SetEnabledAsync(true);
        await Until(() => _mac.Files.Peers().Count == 2 && File.Exists(Folder("mac.db.files/devices.json")) && File.ReadAllText(Folder("mac.db.files/devices.json")).Contains("Others\":[{"), "the Mac to hear about the laptop");
        var id = _mac.Files.Peers()[1].Id;
        await _office.Files.SetEnabledAsync(false); _mac.Files.Dispose();

        using var again = new MacWorkspace(Folder("mac.db"), _process);
        await again.InitializeAsync(); await again.PeerSync.RestoreAsync(); await again.Files.StartAsync();
        await Until(() => again.Files.Peers().Count == 2, "the restarted Mac to know both");
        var model = new ChatModel(again.Files); model.Select(id); model.Text = "read this later";
        Assert.True(model.Read(true).CanWrite); await model.SendAsync();
        Assert.Contains("go through Host", model.Read(true).Status); Assert.Contains("Waiting for Host", model.Read(true).Lines[0].Detail);
        await _office.Files.SetEnabledAsync(true);
        await Until(() => laptop.Files.Chat!.Unread() == 1, "the laptop to get it once the office PC is back");
    }

    [Fact]
    public async Task Model_KeepsWhatIsWrittenPerComputer_AndSendsItOnce()
    {
        await PairAsync(); var model = new ChatModel(_mac.Files); var office = _mac.Files.Peers()[0];
        Assert.Equal(office.Id, model.Read(true).Selected!.Id);
        model.Text = "for the office"; model.Stage([Write("a.txt", "a"), Write("b.txt", "b")]); model.Unstage(Folder("b.txt"));
        model.Select("someone else"); Assert.Equal("", model.Text); model.Select(office.Id);
        Assert.Equal("for the office", model.Text); Assert.Equal([Folder("a.txt")], model.Read(true).Staged);
        await Task.WhenAll(model.SendAsync(), Assert.ThrowsAsync<ArgumentException>(model.SendAsync)); // The second press finds nothing to send.
        await Until(() => _office.Files.Chat!.Count(_office.Files.Peers()[0].Id) == 2, "both to arrive");
        Assert.Empty(model.Read(true).Staged); Assert.Equal("", model.Text);

        // What can't be sent stays.
        model.Stage([Folder("not there.txt")]);
        await Assert.ThrowsAsync<IOException>(model.SendAsync);
        Assert.Equal([Folder("not there.txt")], model.Read(true).Staged);

        // Only what is in sight counts as read.
        _office.Files.Chat!.SendText(_office.Files.Peers()[0].Id, "new", [_office.Files.Peers()[0]]);
        await Until(() => _mac.Files.Chat!.Unread() == 1, "the text");
        Assert.Equal(1, model.Read(visible: false).Selected!.Unread); Assert.Equal(0, model.Read(visible: true).Selected!.Unread);
    }
}
