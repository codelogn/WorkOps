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
        window.CaptureRenderedFrame()?.Dispose(); // The first one can still show the state before.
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
            Assert.True(bounds.X >= 0.9 && bounds.Y >= 0.9 && bounds.Right <= 23.1 && bounds.Bottom <= 23.1 && bounds.Width >= 12 && bounds.Height >= 12, $"{bounds}: {icon}");
        });
        Assert.Equal(ChatIcons.All.Count, ChatIcons.All.Distinct().Count());
    }

    // ---- Groups, replies, pins, search and pictures --------------------------------------------------------

    /// <summary>40 by 20 dots, red and blue, with the note that the phone was held upright.</summary>
    private const string PhonePhoto = "/9j/4AAQSkZJRgABAQAAAQABAAD/4QAiRXhpZgAATU0AKgAAAAgAAQESAAMAAAABAAYAAAAAAAD/2wBDAA0JCgsKCA0LCgsODg0PEyAVExISEyccHhcgLikxMC4pLSwzOko+MzZGNywtQFdBRkxOUlNSMj5aYVpQYEpRUk//2wBDAQ4ODhMREyYVFSZPNS01T09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT0//wAARCAAUACgDASIAAhEBAxEB/8QAFwABAQEBAAAAAAAAAAAAAAAAAAQFBv/EABgQAQADAQAAAAAAAAAAAAAAAAAFQ4HB/8QAFQEBAQAAAAAAAAAAAAAAAAAABwX/xAAcEQABBAMBAAAAAAAAAAAAAAAAAQMFgTQ1sbL/2gAMAwEAAhEDEQA/AOfARhJIZOreIF8nVvEBJgNc3fpQ/m85yuIAFklG6AHRVIZOreIAJMBrm79KH83nOVxAAsko/9k=";
    private static void Press(Control window, string label) { Button(window, label).RaiseEvent(new(Avalonia.Controls.Button.ClickEvent)); Dispatcher.UIThread.RunJobs(); }

    private string Drawing(string name)
    {
        using var picture = new Avalonia.Media.Imaging.RenderTargetBitmap(new(800, 500));
        using (var draw = picture.CreateDrawingContext())
        {
            draw.FillRectangle(new Avalonia.Media.LinearGradientBrush { StartPoint = Avalonia.RelativePoint.TopLeft, EndPoint = new(0, 1, Avalonia.RelativeUnit.Relative), GradientStops = { new(Avalonia.Media.Colors.SandyBrown, 0), new(Avalonia.Media.Colors.SteelBlue, 1) } }, new(0, 0, 800, 500));
            draw.DrawEllipse(Avalonia.Media.Brushes.Moccasin, null, new(600, 150), 45, 45);
            foreach (var (color, shape) in new[] { ("#5B7396", "M0 500 V320 L180 200 L330 330 L470 230 L800 380 V500 Z"), ("#2B4560", "M0 500 V420 L260 330 L520 440 L700 370 L800 410 V500 Z") }) draw.DrawGeometry(Avalonia.Media.Brush.Parse(color), null, Avalonia.Media.Geometry.Parse(shape));
        }
        name = Folder(name); picture.Save(name); return name;
    }

    [AvaloniaFact]
    public async Task Window_GroupsRepliesPinsSearchAndPictures()
    {
        await PairAsync();
        var process = new FakeProcess(); using var laptop = new MacWorkspace(Folder("laptop.db"), process);
        await laptop.InitializeAsync(); await laptop.PeerSync.RestoreAsync(); await laptop.Files.StartAsync(); await laptop.Files.SetReceiveFolderAsync(Folder("laptop-received"));
        await MacPairing.PairAsync(_office, laptop, process); await laptop.Files.SetEnabledAsync(true);
        await Until(() => _mac.Files.Peers().Count(p => p is { Online: true, ChatVersion: 2 }) == 2, "the Mac to see both");
        var office = _mac.Files.Peers()[0]; var other = _mac.Files.Peers()[1]; string? opened = null;
        _mac.Files.Chat!.Rename(other.Id, "Laptop");
        var window = new ComputerChatWindow(_mac.Files, _ => Task.CompletedTask, p => { opened = p; return Task.CompletedTask; });
        window.ApplyAppearance(await _mac.ReadPreferencesAsync()); window.Show();
        try
        {
            // New group: too few at first, then two.
            Settle(window); Press(window, ChatText.NewGroup);
            var dialog = window.OwnedWindows.OfType<ChatGroupWindow>().Single(); dialog.UpdateLayout();
            Assert.Equal([office.Name, "Laptop"], dialog.Computers.Select(AutomationProperties.GetName));
            dialog.NameBox.Text = "Servers"; dialog.Computers[0].IsChecked = true; Press(dialog, "Create");
            Assert.Equal(ChatText.PickTwo, dialog.Status.Text); Assert.True(dialog.IsVisible);
            dialog.Computers[1].IsChecked = true; dialog.UpdateLayout(); Save(dialog, "computer-chat-group.png"); Press(dialog, "Create"); Assert.False(dialog.IsVisible);
            await Until(() => laptop.Files.Chat!.Contacts([]).Any(c => c.Group != null) && _office.Files.Chat!.Contacts([]).Any(c => c.Group != null), "the group to show up");
            var id = laptop.Files.Chat!.Contacts([]).Single(c => c.Group != null).Id; Settle(window);
            Assert.Contains("Servers", Words(window)); Assert.Contains("With Host, Laptop.", Words(window));
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && Label(b)?.StartsWith("Block ") == true);

            var input = window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "ChatInput");
            foreach (var text in new[] { "ssh admin@nas.local", "Which one still needs the update?" }) { input.Focus(); window.KeyTextInput(text); window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); Dispatcher.UIThread.RunJobs(); }
            await Until(() => laptop.Files.Chat!.Count(id) == 2, "the question");
            var there = new ChatModel(laptop.Files); there.Select(id); there.Reply(laptop.Files.Chat!.Messages(id)[1].Id); Assert.Equal("Which one still needs the update?", there.Read(true).ReplyTo!.Value.Text);
            there.Text = "Only the media server."; await there.SendAsync(); Assert.Null(there.Read(true).ReplyTo);
            File.WriteAllBytes(Folder("phone.jpg"), Convert.FromBase64String(PhonePhoto)); File.WriteAllText(Folder("broken.png"), "not a picture");
            foreach (var path in new[] { Folder("phone.jpg"), Folder("broken.png"), Drawing("View from the hut.png") }) File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
            there.Stage([Folder("broken.png")]); await there.SendAsync(); there.Stage([Folder("phone.jpg")]); await there.SendAsync(); there.Stage([Folder("View from the hut.png")]); await there.SendAsync();
            await Until(() => _mac.Files.Chat!.Messages(id) is { Count: 6 } all && all.All(m => !m.IsFile || m.State == ChatState.Delivered), "the answer and the pictures");
            Settle(window);
            Button? Picture(string name) => window.GetLogicalDescendants().OfType<Button>().SingleOrDefault(b => Label(b) == "Open " + name && b.IsEffectivelyVisible);
            for (var end = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < end && (Picture("View from the hut.png") == null || Picture("phone.jpg") == null); await Task.Delay(50)) Dispatcher.UIThread.RunJobs();
            window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.Null(Picture("broken.png")); // It stays a file with a name.
            Assert.Equal((320, 200), (Picture("View from the hut.png")!.Bounds.Width, Picture("View from the hut.png")!.Bounds.Height));
            Assert.Equal((20, 40), (Picture("phone.jpg")!.Bounds.Width, Picture("phone.jpg")!.Bounds.Height)); // Upright again.
            Picture("View from the hut.png")!.RaiseEvent(new(Avalonia.Controls.Button.ClickEvent)); Assert.Equal(Folder("mac-received/View from the hut.png"), opened);

            // A command stays at the top, and can be copied there.
            var command = _mac.Files.Chat!.Messages(id)[0].Id; Press(window, ChatText.Pin); Settle(window); // The first message's button.
            Assert.Equal([command], new ChatModel(_mac.Files) is var look && Select(look, id) ? look.Read(false).Pinned.Select(p => p.Id) : []);
            Assert.Contains(window.GetLogicalDescendants().OfType<Button>(), b => Label(b) == "Pinned, You: ssh admin@nas.local" && b.IsEffectivelyVisible);
            Save(window, "computer-chat-group-chat.png");
            // The quote leads to the question, which then stands out.
            Press(window, "In reply to You: Which one still needs the update?");
            Assert.Single(window.GetLogicalDescendants().OfType<Border>(), b => b.MaxWidth == 560 && b.BorderBrush == Ui.Accent && Words(b).Contains("Which one still needs the update?"));
            window.GetLogicalDescendants().OfType<Button>().Last(b => Label(b) == ChatText.Reply).RaiseEvent(new(Avalonia.Controls.Button.ClickEvent)); Settle(window);
            Assert.Contains("Reply to Laptop", Words(window)); Assert.Contains("View from the hut.png", Words(window));
            Save(window, "computer-chat-reply.png");
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Settle(window); Assert.DoesNotContain("Reply to Laptop", Words(window));

            // Search, in every conversation, and go there.
            _mac.Files.Chat!.SendText(office.Id, "sudo softwareupdate --all", [office]); Settle(window);
            window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.Meta); var search = window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "ChatSearch"); Assert.True(search.IsFocused);
            window.KeyTextInput("UPDATE"); await window.SearchAsync(); Settle(window);
            Assert.Contains("2 messages", Words(window)); Save(window, "computer-chat-search.png");
            window.GetLogicalDescendants().OfType<Button>().First(b => Label(b)?.EndsWith(": sudo softwareupdate --all") == true).RaiseEvent(new(Avalonia.Controls.Button.ClickEvent)); Settle(window);
            Assert.Contains("Connected", Words(window)); // The office PC's conversation is open now.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Settle(window); Assert.Equal("", search.Text); Assert.Contains("Laptop", Words(window));

            // Change it, and leave it.
            Press(window, window.GetLogicalDescendants().OfType<Button>().Select(Label).First(l => l?.StartsWith("Servers, group, connected") == true)!); Settle(window); Press(window, "Change the group Servers");
            dialog = window.OwnedWindows.OfType<ChatGroupWindow>().Single(); dialog.UpdateLayout(); Assert.All(dialog.Computers, c => Assert.True(c.IsChecked));
            dialog.NameBox.Text = "Machines"; Press(dialog, "Save"); Settle(window); Assert.Contains("Machines", Words(window));
            await Until(() => laptop.Files.Chat!.Group(id)!.Name == "Machines", "the laptop to hear");
            _mac.Files.Chat!.LeaveGroup(id, _mac.Files.Peers()); Settle(window); Assert.False(input.IsEffectivelyVisible); Assert.Contains(ChatText.Delete, window.GetLogicalDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(Label));
        }
        finally { window.Close(); }
    }
    [AvaloniaFact]
    public async Task Window_MutesOneChat_AndTurnsSoundsAndNotificationsOff()
    {
        await PairAsync(); var office = _mac.Files.Peers()[0]; var mac = _office.Files.Peers()[0]; var shown = new FakeProcess();
        using var notifications = new Platform.MacNotifications(shown); _mac.Files.Alerts.Output = new Platform.MacChatAlerts(notifications, shown, Folder("sounds"), Folder("Library/Sounds"));
        (string, string[])[] Told() { lock (shown.Calls) return shown.Calls.Select(c => (Path.GetFileName(c.Executable), c.Arguments)).ToArray(); }
        void Write(string text) => _office.Files.Chat!.SendText(mac.Id, text, [mac]);

        // No window: a notification, whose sound is in the folder where macOS looks for it.
        Write("Backup finished"); await Until(() => Told().Length == 1, "a notification");
        Assert.Equal("osascript", Told()[0].Item1); Assert.EndsWith("sound name (item 3 of argv)\nend run", Told()[0].Item2[1]);
        Assert.Equal(["Host", "Backup finished", "WorkOps Message"], Told()[0].Item2[2..]); Assert.True(File.Exists(Folder("Library/Sounds/WorkOps Message.wav")));

        var window = new ComputerChatWindow(_mac.Files, _ => Task.CompletedTask, _ => Task.CompletedTask); window.ApplyAppearance(await _mac.ReadPreferencesAsync()); window.Show(); window.Activate();
        try
        {
            Settle(window); Settle(window); Assert.Equal(office.Id, _mac.Files.Alerts.InSight); shown.Calls.Clear();
            Write("In sight"); await Until(() => Told().Length == 1, "a sound"); Assert.Equal(("afplay", Folder("sounds/InChat.wav")), (Told()[0].Item1, Told()[0].Item2[0]));
            shown.Calls.Clear(); var input = window.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "ChatInput"); input.Focus(); window.KeyTextInput("Thanks"); await window.SendAsync();
            Assert.EndsWith("Sent.wav", Told().Single().Item2[0]);

            shown.Calls.Clear(); Settle(window); Press(window, "Mute Host"); Settle(window); Assert.Contains(window.GetLogicalDescendants().OfType<Button>().Select(Label), l => l == "Host, connected, muted");
            Save(window, "computer-chat-muted.png");
            var before = _mac.Files.Chat!.Count(office.Id); Write("Nobody hears this"); await Until(() => _mac.Files.Chat!.Count(office.Id) > before, "the text"); Assert.Empty(Told());
            Press(window, "Unmute Host"); Settle(window); Assert.False(_mac.Files.Chat!.IsMuted(office.Id));

            Press(window, ChatText.SoundsOn); await Until(() => !_mac.Files.Alerts.Sounds, "sounds to be off"); Press(window, ChatText.NotificationsOn); await Until(() => !_mac.Files.Alerts.Notifications, "notifications to be off"); Settle(window);
            Assert.Empty(Told()); Press(window, ChatText.SoundsOff); await Until(() => Told().Length == 1, "a sample"); Assert.EndsWith("Message.wav", Told()[0].Item2[0]); // Turned on again, it can be heard.
            Settle(window); Press(window, ChatText.SoundsOn); await Until(() => !_mac.Files.Alerts.Sounds, "sounds to be off");
        }
        finally { window.Close(); }
        Assert.Null(_mac.Files.Alerts.InSight);
        // Kept for the next start.
        _mac.Files.Dispose(); using var again = new MacWorkspace(Folder("mac.db"), _process); await again.InitializeAsync(); await again.Files.StartAsync();
        Assert.False(again.Files.Alerts.Sounds); Assert.False(again.Files.Alerts.Notifications);
    }

    [Fact]
    public void Notification_WithoutItsSound_WhenTheFolderCannotBeWritten()
    {
        var process = new FakeProcess(); using var notifications = new Platform.MacNotifications(process); File.WriteAllText(Folder("taken"), "");
        var alerts = new Platform.MacChatAlerts(notifications, process, Folder("taken"), Folder("taken"));
        alerts.Show(new("pc", "PC", "it's \"done\"", true)); alerts.Play(ChatSound.Sent); alerts.ShowFiles("Share files", "a.txt");
        Assert.Equal(2, process.Calls.Count); Assert.Equal(["PC", "it's \"done\""], process.Calls[0].Arguments[2..]); Assert.DoesNotContain("sound", process.Calls[0].Arguments[1]);
    }

    /// <summary>The Dock, which only a real Mac has.</summary>
    private sealed class FakeDock : Platform.IMacDock
    {
        public bool IsActive { get; set; }
        public List<string> All { get; } = [];
        public void Jump() => All.Add("jump"); public void Rest() => All.Add("rest"); public void Badge(int count) => All.Add("badge " + count); public void Raise(Window window) => All.Add("raise");
        public string[] Take() { var all = All.ToArray(); All.Clear(); return all; }
    }

    [AvaloniaFact]
    public void Signal_MovesTheIcons_UntilNothingWaits()
    {
        using var notifications = new Platform.MacNotifications(new FakeProcess()); using var tray = new Platform.MacTrayService(new FakeProcess(), notifications); tray.Initialize("WorkOps");
        var own = tray.Icon!.Icon; var dock = new FakeDock(); using var signal = new Platform.MacChatSignal(tray, dock);
        signal.Show(0); Assert.Equal(["badge 0"], dock.Take());
        signal.Show(2); Assert.Equal(["badge 2", "jump"], dock.Take()); Assert.Equal("WorkOps - 2 new chat messages", tray.Icon.ToolTipText);
        var seen = new List<WindowIcon?> { tray.Icon.Icon }; for (var i = 0; i < 4; i++) { signal.Next(); seen.Add(tray.Icon.Icon); }
        Assert.Equal(4, seen.Distinct().Count()); Assert.Same(own, seen[3]); Assert.Same(seen[0], seen[4]); Assert.Empty(dock.Take()); // It jumps on by itself.
        tray.SetSyncStatus(Sync.SyncStatusDisplay.For(false, false, "", null, DateTime.UtcNow), false); signal.Show(1); Assert.Equal("WorkOps - 1 new chat message", tray.Icon.ToolTipText); dock.Take();
        // WorkOps in front ends the jumping, and leaving it again without opening the message starts it anew.
        dock.IsActive = true; signal.Next(); Assert.Empty(dock.Take()); dock.IsActive = false; signal.Next(); Assert.Equal(["jump"], dock.Take());
        signal.Show(0); Assert.Equal(["badge 0", "rest"], dock.Take()); Assert.Same(own, tray.Icon.Icon); Assert.DoesNotContain("chat", tray.Icon.ToolTipText);

        foreach (var dots in new[] { 1, 2, 3 })
        {
            using var picture = Platform.MacChatSignal.Picture(dots); Assert.Equal(36, picture.PixelSize.Width);
            if (Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR") is { Length: > 0 } output) { Directory.CreateDirectory(output); picture.Save(Path.Combine(output, $"bubble-{dots}.png")); }
        }
    }

    /// <summary>A name that AppKit doesn't know would end WorkOps, and only a Mac can tell. The checks on GitHub run there.</summary>
    [Theory]
    [InlineData("NSApplication", "isActive")] [InlineData("NSApplication", "requestUserAttention:")] [InlineData("NSApplication", "cancelUserAttentionRequest:")]
    [InlineData("NSApplication", "dockTile")] [InlineData("NSDockTile", "setBadgeLabel:")] [InlineData("NSWindow", "orderFrontRegardless")]
    public void Dock_AsksOnlyWhatAppKitKnows(string type, string method)
    {
        if (!OperatingSystem.IsMacOS()) return;
        System.Runtime.InteropServices.NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
        Assert.NotEqual(0, class_getInstanceMethod(objc_getClass(type), sel_registerName(method)));
    }
    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.A.dylib")] private static extern nint objc_getClass(string name);
    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.A.dylib")] private static extern nint sel_registerName(string name);
    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.A.dylib")] private static extern nint class_getInstanceMethod(nint type, nint method);

    [AvaloniaFact]
    public async Task ClosedChat_OpensByItself_AndWaitsToBePressed()
    {
        await PairAsync(); var office = _mac.Files.Peers()[0]; var mac = _office.Files.Peers()[0]; var dock = new FakeDock();
        using var session = new MacSession(new Avalonia.Controls.ApplicationLifetimes.ClassicDesktopStyleApplicationLifetime(), _mac, _process, dock: dock);
        ComputerChatWindow? Chat() => (ComputerChatWindow?)typeof(MacSession).GetField("_chat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(session);
        void Write(string text) => _office.Files.Chat!.SendText(mac.Id, text, [mac]);

        Write("Are you there?"); await Until(() => { Dispatcher.UIThread.RunJobs(); return Chat()?.IsVisible == true && dock.All.Contains("jump"); }, "the chat and the signal");
        var window = Chat()!; Assert.False(window.ShowActivated); Assert.Contains("raise", dock.All); Assert.Contains("badge 1", dock.All); Assert.DoesNotContain("rest", dock.All);
        Assert.Contains("Are you there?", Words(window));
        // Pressed: now it is opened, and everything rests.
        window.Activate(); await Until(() => { Settle(window); return dock.All[^1] == "rest"; }, "the message to be read"); Assert.Equal(0, _mac.Files.Chat!.Unread());

        // Off: it stays closed, and the icons still move.
        Press(window, ChatText.OpensOn); await Until(() => !_mac.Files.Alerts.Opens, "the switch"); Settle(window); Assert.Contains(ChatText.OpensOff, window.GetLogicalDescendants().OfType<Button>().Select(Label));
        Save(window, "computer-chat-opens.png"); window.Close(); Assert.Null(Chat()); dock.Take();
        Write("And now?"); await Until(() => { Dispatcher.UIThread.RunJobs(); return dock.All.Contains("jump"); }, "the signal"); Assert.Null(Chat());
    }

    private static bool Select(ChatModel model, string conversation) { model.Select(conversation); return true; }

    [Fact]
    public async Task Model_GoesToAnOldMessage_AndBackToTheNewest()
    {
        await PairAsync(); var model = new ChatModel(_mac.Files); var office = _mac.Files.Peers()[0]; var chat = _mac.Files.Chat!;
        var sent = Enumerable.Range(0, 1000).Select(i => chat.SendText(office.Id, $"line {i}", [office with { Id = "nobody" }]).Id).ToArray();
        var first = model.Read(true); Assert.Equal((200, true, false), (first.Lines.Count, first.HasEarlier, first.HasLater));
        model.GoTo(sent[400]); var view = model.Read(true);
        Assert.Equal((sent[400], 201, true, true), (view.Focus, view.Lines.Count, view.HasEarlier, view.HasLater)); Assert.Equal("line 300", view.Lines[0].Text);
        model.ShowEarlier(); Assert.Equal("line 100", model.Read(true).Lines[0].Text);
        model.GoTo(sent[700]); view = model.Read(true); Assert.False(view.HasLater); Assert.Contains(view.Lines, l => l.Id == sent[700]); // Near the end, the page only gets longer.
        model.GoTo(sent[5]); Assert.False(model.Read(true).HasEarlier); model.ShowNewest(); view = model.Read(true); Assert.Null(view.Focus); Assert.Equal("line 999", view.Lines[^1].Text);
        model.GoTo(sent[5]); model.Text = "and now?"; await model.SendAsync(); Assert.Equal("and now?", model.Read(true).Lines[^1].Text);
        chat.DeleteMessage(sent[5]); Assert.Equal(ChatText.MessageGone, Assert.Throws<InvalidOperationException>(() => model.GoTo(sent[5])).Message); Assert.Throws<InvalidOperationException>(() => model.GoToQuoted(sent[6]));

        // An answer to a deleted message is an ordinary one, and only the first of text and file carries the quote.
        model.Reply(sent[6]); chat.DeleteMessage(sent[6]); Assert.Null(model.Read(true).ReplyTo);
        model.Reply(sent[7]); model.Text = "see this"; model.Stage([Write("a.txt", "a")]); await model.SendAsync();
        Assert.Equal(["line 7", null], model.Read(true).Lines.TakeLast(2).Select(l => l.Quote?.Text));
        model.Reply(sent[8]); model.Stage([Folder("gone.txt")]); await Assert.ThrowsAsync<IOException>(model.SendAsync); Assert.NotNull(model.Read(true).ReplyTo); // Kept for the next try.

        var hits = await model.SearchAsync("LINE 998"); Assert.Equal(("Host · You", "", "line", " 998"), (hits.Single().Where, hits[0].Before, hits[0].Match, hits[0].After)); Assert.Empty(await model.SearchAsync(" "));
        Assert.Equal(100, (await model.SearchAsync("line")).Count); Assert.Equal("The newest 100 messages", ChatText.Found(100));
        Assert.Throws<ArgumentException>(() => model.CreateGroup("x", [office.Id])); Assert.Equal((office.Id, true, false), (model.GroupChoices(null).Single() is var c ? (c.Id, c.CanPick, c.In) : default));
        chat.Block(office.Id); Assert.Equal((false, "You blocked it"), (model.GroupChoices(null)[0].CanPick, model.GroupChoices(null)[0].Note));
        var old = new ChatGroup(new('a', 32), "Old", [new("gone", "Old PC")], 1, new('b', 32));
        Assert.Equal((true, true, "No longer paired"), (model.GroupChoices(old)[1].In, model.GroupChoices(old)[1].CanPick, model.GroupChoices(old)[1].Note));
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
