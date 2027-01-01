using WinWork.Core.FileSharing;
using static WinWork.Core.Tests.FileSharing.FileShareRig;

namespace WinWork.Core.Tests.FileSharing;

/// <summary>When the chat shows a notification or plays a sound, and when it stays quiet.</summary>
public sealed class ChatAlertsTests : IDisposable
{
    /// <summary>A clock that only moves when told to.</summary>
    private sealed class Clock : TimeProvider
    {
        private readonly List<Timer> _timers = []; private DateTimeOffset _now = DateTimeOffset.UtcNow;
        private sealed class Timer(Clock clock, Action fire) : ITimer
        {
            public DateTimeOffset? Due; public Action Fire => fire;
            public bool Change(TimeSpan due, TimeSpan period) { Due = due < TimeSpan.Zero ? null : clock._now + due; return true; }
            public void Dispose() => Due = null; public ValueTask DisposeAsync() { Dispose(); return default; }
        }
        public override DateTimeOffset GetUtcNow() => _now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period) { var timer = new Timer(this, () => callback(state)); timer.Change(due, period); _timers.Add(timer); return timer; }
        public void Pass(double seconds = 0) { _now += TimeSpan.FromSeconds(seconds); foreach (var timer in _timers.Where(t => t.Due <= _now)) { timer.Due = null; timer.Fire(); } }
    }

    private sealed class Heard : IChatAlertOutput
    {
        public List<string> All { get; } = [];
        public void Show(ChatNotice notice) => All.Add($"{notice.Title}: {notice.Text}{(notice.Sound ? " ♪" : "")}");
        public void Clear(string conversation) => All.Add("read " + conversation);
        public void Play(ChatSound sound) => All.Add("♪ " + sound);
        public void ShowFiles(string title, string text) => All.Add($"{title}: {text}");
        public List<string> Opened { get; } = []; public List<int> Waits { get; } = [];
        public void Open(string conversation) => Opened.Add(conversation);
        public void Waiting(int count) => Waits.Add(count);
        public int[] TakeWaits() { var all = Waits.ToArray(); Waits.Clear(); return all; }
        public string[] Take() { var all = All.ToArray(); All.Clear(); return all; }
    }

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "workops-chat-" + Guid.NewGuid().ToString("N"));
    private readonly FileEngine _files; private readonly ChatEngine _chat; private readonly ChatAlerts _alerts; private readonly Clock _clock = new(); private readonly Heard _heard = new();
    public ChatAlertsTests()
    {
        _files = new(new(_folder, Path.Combine(_folder, "in"), Path.Combine(_folder, "shared"))); _chat = new(_files);
        _alerts = new(_files, _chat, _clock) { Output = _heard };
    }
    public void Dispose() { _alerts.Dispose(); _chat.Dispose(); _files.Dispose(); try { Directory.Delete(_folder, true); } catch (IOException) { } }

    private void Write(string who, string text, ChatGroupInfo? group = null) =>
        _chat.Receive(new(PartialFiles.NewId(), "me", ChatPost.TextKind, DateTime.UtcNow, Text: text, FromId: who, FromName: who.ToUpperInvariant(), Group: group));

    [Fact]
    public void Message_IsToldAtOnce_WithTheNameGivenHere()
    {
        _chat.Rename("pc", "Tower"); Write("pc", "Build is\ngreen"); _clock.Pass();
        Assert.Equal(["Tower: Build is green ♪"], _heard.Take());
        ChatGroupInfo group = new(PartialFiles.NewId(), "Servers", [new("me", "Me")], 1, PartialFiles.NewId());
        _clock.Pass(10); Write("pc", "hello all", group); _clock.Pass(); Assert.Equal(["Tower in Servers: hello all ♪"], _heard.Take());
    }

    [Fact]
    public void ManyMessages_RingOnceMore_NotForEach()
    {
        for (var i = 0; i < 100; i++) { Write("pc", $"line {i}"); if (i % 10 == 0) _clock.Pass(); }
        Write("mini", "me too"); _clock.Pass(1);
        Assert.Equal(["PC: line 0 ♪"], _heard.Take());
        _clock.Pass(4); Assert.Equal(["PC: 99 new messages. line 99 ♪", "MINI: me too"], _heard.Take()); // One sound for both.
        _clock.Pass(60); Assert.Empty(_heard.Take());
        Write("pc", "later"); _clock.Pass(); Assert.Equal(["PC: later ♪"], _heard.Take());
    }

    [Fact]
    public void ReadInTheMeantime_IsNotToldAnyMore()
    {
        Write("pc", "one"); _clock.Pass(); Write("pc", "two"); _heard.Take();
        _chat.MarkRead("pc"); Assert.Equal(["read pc"], _heard.Take()); _clock.Pass(5); Assert.Empty(_heard.Take());
        _chat.MarkRead("pc"); Assert.Empty(_heard.Take()); // Nothing was unread.
    }

    [Fact]
    public void ChatInFront_MakesSoundsOnly()
    {
        _alerts.InSight = "pc"; Write("pc", "one"); Write("pc", "two"); Assert.Equal(["♪ InChat"], _heard.Take()); // Two at once are one sound.
        _clock.Pass(1); Write("pc", "three"); Assert.Equal(["♪ InChat"], _heard.Take());
        Write("mini", "four"); Write("mini", "five"); Assert.Equal(["♪ Message"], _heard.Take()); // Another conversation: its row shows the count.
        _clock.Pass(10); Assert.Empty(_heard.Take());
        _alerts.InSight = null; Write("pc", "six"); _clock.Pass(); Assert.Equal(["PC: six ♪"], _heard.Take());
    }

    [Fact]
    public void Mute_SilencesOneConversation_AlsoAfterARestart()
    {
        _chat.Mute("pc", true); _alerts.WasSent("pc"); Write("pc", "psst"); Write("mini", "hey"); _clock.Pass();
        Assert.Equal(["MINI: hey ♪"], _heard.Take()); Assert.Equal(2, _chat.Unread()); // It still counts as unread.
        _alerts.InSight = "pc"; Write("pc", "psst"); Assert.Empty(_heard.Take()); _alerts.InSight = null;
        Assert.True(_chat.Contacts([new("pc", "PC", "", true)]).Single(c => c.Id == "pc").Muted);
        _chat.Dispose(); using var again = new ChatEngine(_files); Assert.True(again.IsMuted("pc")); again.Mute("pc", false); Assert.False(again.IsMuted("pc"));
    }

    [Fact]
    public void Mute_WhileANotificationWaits_StopsIt()
    {
        Write("pc", "one"); _clock.Pass(); Write("pc", "two"); _chat.Mute("pc", true); _heard.Take(); _clock.Pass(5); Assert.Empty(_heard.Take());
    }

    [Fact]
    public void SoundsAndNotifications_CanBeTurnedOff()
    {
        _alerts.Sounds = false; Write("pc", "one"); _clock.Pass(); Assert.Equal(["PC: one"], _heard.Take());
        _alerts.WasSent("pc"); _alerts.InSight = "pc"; Write("pc", "two"); Assert.Empty(_heard.Take()); _alerts.InSight = null;
        _clock.Pass(10); _alerts.Sounds = true; _alerts.Notifications = false; Write("pc", "three"); Write("mini", "four"); _clock.Pass(); Assert.Equal(["♪ Message"], _heard.Take());
        _alerts.WasSent("pc"); Assert.Equal(["♪ Sent"], _heard.Take());
        _clock.Pass(10); _alerts.Sounds = false; Write("pc", "five"); _clock.Pass(10); Assert.Empty(_heard.Take());
        _alerts.Output = null; _alerts.Sounds = true; Write("pc", "six"); _alerts.WasSent("pc"); _clock.Pass(10); // Before the app is ready.
    }

    [Fact]
    public void ClosedChat_OpensWithTheFirstMessage_UnlessTurnedOff()
    {
        Write("pc", "one"); Write("mini", "two"); _clock.Pass(); Assert.Equal(["pc"], _heard.Opened); // One window, so one conversation.
        _alerts.InSight = "pc"; Write("pc", "three"); _clock.Pass(10); Assert.Single(_heard.Opened); _alerts.InSight = null;
        _chat.Mute("pc", true); Write("pc", "four"); _clock.Pass(10); Assert.Single(_heard.Opened);
        _alerts.Opens = false; Write("mini", "five"); _clock.Pass(10); Assert.Single(_heard.Opened);
        _alerts.Opens = true; _alerts.Notifications = false; Write("mini", "six"); _clock.Pass(10); Assert.Single(_heard.Opened); // Off means nothing comes up by itself.
        _alerts.Notifications = true; Write("mini", "seven"); _clock.Pass(10); Assert.Equal(["pc", "mini"], _heard.Opened);
    }

    [Fact]
    public void Waiting_LastsUntilEverythingIsOpened()
    {
        _clock.Pass(1); Assert.Empty(_heard.TakeWaits()); // Nothing waits at the start.
        Write("pc", "one"); Write("pc", "two"); Write("mini", "three"); Assert.Empty(_heard.Waits); _clock.Pass(1); Assert.Equal([3], _heard.TakeWaits());
        _clock.Pass(3600); Assert.Empty(_heard.TakeWaits()); // Still waiting, so nothing new to say.
        _chat.MarkRead("pc"); _clock.Pass(1); Assert.Equal([1], _heard.TakeWaits());
        _chat.MarkRead("mini"); _clock.Pass(1); Assert.Equal([0], _heard.TakeWaits());
    }

    [Fact]
    public void Waiting_LeavesOutMutedBlockedAndDeleted_AndFollowsTheSwitch()
    {
        void Now(params int[] expected) { _clock.Pass(1); Assert.Equal(expected, _heard.TakeWaits()); }
        Write("pc", "one"); Write("mini", "two"); Write("nas", "three"); Now(3);
        _chat.Mute("pc", true); Now(2); _chat.Block("mini"); Now(1); _chat.Mute("pc", false); Now(2);
        _alerts.Notifications = false; Now(0); _alerts.Notifications = true; Now(2);
        _chat.DeleteConversation("nas"); Now(1);
        // What was left unread before WorkOps ended still waits after it starts again.
        var later = new Heard(); _alerts.Output = later; _clock.Pass(1); Assert.Equal([1], later.Waits);
    }

    [Fact]
    public void Blocked_IsNeverHeard()
    {
        _chat.Block("pc"); Assert.Throws<PeerBlockedException>(() => Write("pc", "hey")); _clock.Pass(10); Assert.Empty(_heard.Take());
    }

    [Fact]
    public async Task Files_AreToldOnceTheyAreThere_InTheirConversation()
    {
        await using var rig = new FileShareRig(); await rig.StartAsync(); var mac = rig.Pair("Mac"); await Until(() => mac.Link!.State == FileLinkState.Online, "the Mac");
        var heard = new Heard(); using var alerts = new ChatAlerts(rig.Office.Engine, rig.Office.Chat) { Output = heard };
        await mac.Chat.SendFilesAsync(rig.Office.Id, [mac.Write("a.txt", "a")], [rig.Office.Peer]); await Until(() => heard.All.Count > 0, "the file to be told");
        Assert.Equal(["Mac: Sent a.txt. It is in your Received folder. ♪"], heard.Take());
        rig.Office.Chat.Mute(mac.Id, true); await mac.Chat.SendFilesAsync(rig.Office.Id, [mac.Write("b.txt", "b")], [rig.Office.Peer]);
        await mac.Engine.SendAsync([mac.Write("c.txt", "c")], rig.Office.Peer); // Not from the chat, like something from a shelf.
        await Until(() => heard.All.Count > 0, "the other file"); await Task.Delay(300);
        Assert.Equal(["Share files: c.txt from Mac is in your Received folder."], heard.Take());
        Assert.Equal("Sent 3 files. They are in your in folder.", FileShareText.ArrivalInChat(["a", "b", "c"], Path.Combine(_folder, "in")));
    }

    [Fact]
    public void WithoutAChat_FilesAreStillTold()
    {
        using var alerts = new ChatAlerts(_files, null) { Output = new Heard() }; alerts.WasSent("pc"); Assert.Empty(((Heard)alerts.Output).All);
    }

    [Theory]
    [InlineData(ChatSound.Message)] [InlineData(ChatSound.InChat)] [InlineData(ChatSound.Sent)]
    public void Sounds_AreShortWavFiles(ChatSound sound)
    {
        using var stream = ChatAlerts.Open(sound); using var reader = new BinaryReader(stream);
        Assert.Equal("RIFF", new string(reader.ReadChars(4))); stream.Position = 22; Assert.Equal((1, 44100), (reader.ReadInt16(), reader.ReadInt32()));
        Assert.InRange((stream.Length - 44) / 2 / 44100.0, 0.1, 1.0);
    }
}
