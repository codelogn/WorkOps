using System.Buffers.Binary;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WinWork.Core.FileSharing;
using static WinWork.Core.Tests.FileSharing.FileShareRig;

namespace WinWork.Core.Tests.FileSharing;

/// <summary>Groups, replies, pins, search and picture previews of the chat between computers.</summary>
public sealed class ChatGroupTests
{
    private static async Task<(FileShareRig Rig, FileShareRig.Computer Mac, FileShareRig.Computer Laptop)> ThreeAsync(bool laptopOn = true)
    {
        var rig = new FileShareRig(); await rig.StartAsync();
        var mac = rig.Pair("Mac"); var laptop = rig.Pair("Laptop", connect: laptopOn);
        await Until(() => mac.Link!.Snapshot?.Others.Count == 1 && (!laptopOn || laptop.Link!.State == FileLinkState.Online), "everyone to know each other");
        return (rig, mac, laptop);
    }
    private static FilePeer[] Others(FileShareRig rig, FileShareRig.Computer me) => new[] { rig.Office }.Concat(rig.Paired).Where(c => c != me).Select(c => c.Peer).ToArray();
    private static ChatAround Around(IReadOnlyList<FilePeer> peers, ChatEngine chat, string? host = null) => new(peers, host == null ? null : "Office PC", host, chat.GivenNames(), chat.IsBlocked);
    private static ChatGroup? TheGroup(FileShareRig.Computer computer) => computer.Chat.Contacts([]).Select(c => c.Group).SingleOrDefault(g => g != null);
    private static string[] Names(ChatGroup group) => group.Members.Select(m => m.Name).Order().ToArray();

    private static ChatEngine Alone(out string folder)
    {
        folder = Path.Combine(Path.GetTempPath(), "workops-chat-" + Guid.NewGuid().ToString("N")); return At(folder);
    }
    private static ChatEngine At(string folder) => new(new FileEngine(new(folder, Path.Combine(folder, "in"), Path.Combine(folder, "shared"))));
    private static ChatPost From(string who, string? text, ChatGroupInfo? group = null, ChatQuote? quote = null, string? message = null, bool toAll = false) =>
        new(PartialFiles.NewId(), "me", ChatPost.TextKind, DateTime.UtcNow, toAll, text, FromId: who, FromName: who.ToUpperInvariant(), Group: group, Message: message, Quote: quote);
    private static readonly FilePeer Pc = new("pc", "PC", "win-x64", true, true, 2), Mini = new("mini", "Mini", "osx-arm64", true, true, 2), Nuc = new("nuc", "NUC", "win-x64", false, true, 2);

    // ---- Groups ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Group_ShowsUpEverywhere_AndMessagesGoToAllOfIt()
    {
        var (rig, mac, laptop) = await ThreeAsync(); await using var _ = rig; var tablet = rig.Pair("Tablet");
        var peers = Others(rig, mac);
        var group = mac.Chat.CreateGroup(" Servers\n", [rig.Office.Id, laptop.Id], peers);
        await Until(() => TheGroup(rig.Office) != null && TheGroup(laptop) != null, "the group to show up");
        Assert.Equal("Servers", TheGroup(laptop)!.Name);
        Assert.Equal(["Laptop", "Office PC"], Names(TheGroup(mac)!)); Assert.Equal(["Laptop", "Mac"], Names(TheGroup(rig.Office)!)); Assert.Equal(["Mac", "Office PC"], Names(TheGroup(laptop)!));

        ChatArrival? told = null; rig.Office.Chat.Arrived += a => told = a;
        mac.Chat.SendText(group.Conversation, "from the Mac", mac.Chat.Reached(TheGroup(mac)!, peers));
        await Until(() => laptop.Texts(group.Conversation).Length == 1 && rig.Office.Texts(group.Conversation).Length == 1, "the text on both");
        laptop.Chat.SendText(group.Conversation, "from the laptop", laptop.Chat.Reached(TheGroup(laptop)!, Others(rig, laptop)));
        await rig.Office.Chat.SendFilesAsync(group.Conversation, [rig.Office.Write("log.txt", "all good")], rig.Office.Chat.Reached(TheGroup(rig.Office)!, Others(rig, rig.Office)));
        await Until(() => new[] { mac, laptop, rig.Office }.All(c => c.Chat.Count(group.Conversation) == 3) && mac.Has("Received/log.txt") && laptop.Has("Received/log.txt"), "all three messages everywhere");
        await Until(() => mac.With(group.Conversation).Single(m => !m.Incoming).To.All(d => d.State == ChatState.Delivered), "the Mac to hear about both");
        Assert.EndsWith(" in Servers", told!.FromName);
        // Nowhere else, and not on the computer that isn't in it.
        Assert.All(new[] { mac, laptop, rig.Office }, c => Assert.Equal([group.Conversation], c.Chat.Contacts([]).Select(x => x.Id)));
        Assert.Empty(tablet.Chat.Contacts([]));
    }

    [Fact]
    public async Task Group_NameAndComputersCanBeChangedByAnyOfThem_AndEveryoneHears()
    {
        var (rig, mac, laptop) = await ThreeAsync(); await using var _ = rig;
        var id = mac.Chat.CreateGroup("Servers", [rig.Office.Id, laptop.Id], Others(rig, mac)).Conversation;
        await Until(() => TheGroup(rig.Office) != null && TheGroup(laptop) != null, "the group to show up");
        mac.Chat.SendText(id, "before", Others(rig, mac)); await Until(() => rig.Office.Texts(id).Length == 1 && laptop.Texts(id).Length == 1, "the text");
        // Another computer than the one that made it adds one and takes one out.
        var tablet = rig.Pair("Tablet"); await Until(() => tablet.Link!.State == FileLinkState.Online, "the tablet");
        rig.Office.Chat.ChangeGroup(id, "Home servers", [mac.Id, tablet.Id], Others(rig, rig.Office));
        await Until(() => TheGroup(tablet) != null && TheGroup(mac)!.Name == "Home servers" && TheGroup(laptop)!.Left, "everyone to hear");
        Assert.Equal(["Office PC", "Tablet"], Names(TheGroup(mac)!)); Assert.Equal(["Mac", "Office PC"], Names(TheGroup(tablet)!)); Assert.False(TheGroup(mac)!.Left);
        mac.Chat.SendText(id, "after", mac.Chat.Reached(TheGroup(mac)!, Others(rig, mac)));
        await Until(() => tablet.Texts(id).Length == 1, "the text on the tablet");
        Assert.Equal(["after"], tablet.Texts(id)); // What was said before isn't sent again.
        Assert.Equal(["before"], laptop.Texts(id)); // Still there to read, but nothing new, and nothing can be written.
        Assert.Empty(laptop.Chat.Reached(TheGroup(laptop)!, Others(rig, laptop)));
        Assert.Throws<InvalidOperationException>(() => laptop.Chat.ChangeGroup(id, "x", [mac.Id], Others(rig, laptop)));
        laptop.Chat.DeleteConversation(id); Assert.Null(TheGroup(laptop));

        tablet.Chat.LeaveGroup(id, Others(rig, tablet));
        await Until(() => Names(TheGroup(mac)!) is ["Office PC"] && Names(TheGroup(rig.Office)!) is ["Mac"], "the others to hear that it left");
        Assert.True(TheGroup(tablet)!.Left);
        mac.Chat.ChangeGroup(id, "Home servers", [rig.Office.Id, tablet.Id], Others(rig, mac));
        await Until(() => !TheGroup(tablet)!.Left, "it to be back");
        Assert.Equal(["Mac", "Office PC"], Names(TheGroup(tablet)!));
    }

    [Fact]
    public async Task Group_ComputerThatIsOff_GetsItAllLater_AlsoAfterRestarts()
    {
        var (rig, mac, laptop) = await ThreeAsync(laptopOn: false); await using var _ = rig;
        var id = mac.Chat.CreateGroup("Servers", [rig.Office.Id, laptop.Id], Others(rig, mac)).Conversation;
        mac.Chat.SendText(id, "one", Others(rig, mac)); mac.Chat.ChangeGroup(id, "Machines", [rig.Office.Id, laptop.Id], Others(rig, mac));
        await Until(() => TheGroup(rig.Office)?.Name == "Machines" && mac.With(id)[0].To.Single(d => d.PeerId == laptop.Id).State == ChatState.PassedOn, "the office PC to have it");
        await rig.RestartOfficeAsync(); await laptop.RestartAsync(); rig.Connect(laptop);
        await Until(() => TheGroup(laptop)?.Name == "Machines" && laptop.Texts(id) is ["one"], "the laptop to catch up");
        await mac.RestartAsync(); Assert.Equal("Machines", TheGroup(mac)!.Name);
    }

    [Fact]
    public async Task Group_BlockedComputer_IsLeftOut_AndItsMessagesAreRefusedHereOnly()
    {
        var (rig, mac, laptop) = await ThreeAsync(); await using var _ = rig;
        var id = mac.Chat.CreateGroup("Servers", [rig.Office.Id, laptop.Id], Others(rig, mac)).Conversation;
        await Until(() => TheGroup(rig.Office) != null && TheGroup(laptop) != null, "the group to show up");
        mac.Chat.Block(laptop.Id);
        Assert.Equal([rig.Office.Id], mac.Chat.Reached(TheGroup(mac)!, Others(rig, mac)).Select(p => p.Id));
        Assert.Contains("Laptop (blocked)", ChatText.Status(mac.Chat.Contacts(Others(rig, mac)).Single(c => c.Id == id), Around(Others(rig, mac), mac.Chat)));
        laptop.Chat.SendText(id, "hello all", Others(rig, laptop));
        await Until(() => laptop.With(id)[0].To.All(d => d.State is ChatState.Failed or ChatState.Delivered), "the laptop to hear");
        Assert.Equal(["hello all"], rig.Office.Texts(id)); Assert.Empty(mac.Texts(id));
    }

    [Fact]
    public async Task Group_ComputerThatMissedAChange_IsToldWithItsNextMessage()
    {
        var (rig, mac, laptop) = await ThreeAsync(); await using var _ = rig;
        var id = mac.Chat.CreateGroup("Servers", [rig.Office.Id, laptop.Id], Others(rig, mac)).Conversation;
        await Until(() => TheGroup(rig.Office) != null && TheGroup(laptop) != null, "the group to show up");
        mac.Chat.Block(laptop.Id); mac.Chat.ChangeGroup(id, "Servers", [rig.Office.Id], Others(rig, mac)); // Nothing goes to a blocked one, so it can't hear that it is out.
        await Until(() => TheGroup(rig.Office)!.Members.Count == 1, "the office PC to hear"); Assert.False(TheGroup(laptop)!.Left);
        laptop.Chat.SendText(id, "anyone?", Others(rig, laptop));
        await Until(() => TheGroup(laptop)!.Left, "the laptop to hear from the office PC");
        Assert.Equal(["Mac"], Names(TheGroup(rig.Office)!));
    }

    [Fact]
    public void Group_TwoChangesAtOnce_EndTheSameEverywhere_AndAnOlderWordChangesNothing()
    {
        using var first = Alone(out var _); using var second = Alone(out var _); var id = PartialFiles.NewId();
        ChatGroupInfo Said(string name, int version, string stamp, params string[] members) => new(id, name, members.Select(m => new ChatMember(m, m)).ToArray(), version, stamp);
        var a = From("pc", null, Said("A", 2, new('a', 32), "me", "mini")) with { Kind = ChatPost.StoppedKind, Key = PartialFiles.NewId() }; var b = From("mini", "hi", Said("B", 2, new('b', 32), "me", "pc"));
        first.Receive(a); first.Receive(b); second.Receive(b); second.Receive(a);
        foreach (var chat in new[] { first, second })
        {
            chat.Receive(From("pc", "I missed that", Said("Old", 1, new('f', 32), "me")));
            var contact = chat.Contacts([Pc, Mini]).Single(c => c.Group != null);
            Assert.Equal(("B", "PC,MINI"), (contact.Name, string.Join(",", contact.Group!.Members.OrderByDescending(m => m.Id).Select(m => m.Name.ToUpperInvariant()))));
            Assert.Equal(["hi", "I missed that"], chat.Messages("g" + id).Select(m => m.Text)); // Also from one that hasn't heard yet.
            Assert.Equal("PC: I missed that", ChatText.Preview(contact));
        }
    }

    [Fact]
    public void Group_LeftAndDeleted_DoesNotComeBackWithALateMessage()
    {
        using var chat = Alone(out var _); var id = PartialFiles.NewId(); ChatGroupInfo group = new(id, "Servers", [new("me", "Me"), new("mini", "Mini")], 1, PartialFiles.NewId());
        chat.Receive(From("pc", "hi", group)); chat.LeaveGroup("g" + id, [Pc, Mini]); chat.DeleteConversation("g" + id);
        Assert.Equal(["all", "pc", "mini"], chat.Contacts([Pc, Mini]).Select(c => c.Id));
        chat.Receive(From("mini", "still there?", group with { Members = [new("me", "Me"), new("pc", "PC")] }));
        Assert.True(chat.Contacts([Pc, Mini]).Single(c => c.Group != null).Group!.Left); // The words show, but nothing joins again,
        Assert.True(chat.OutboxFor("mini", 10)[^1].Group!.Left); // and the other one is told.
    }

    [Fact]
    public void Group_NeedsANameAndEnoughComputers()
    {
        using var chat = Alone(out var _);
        Assert.Equal(ChatText.PickTwo, Assert.Throws<ArgumentException>(() => chat.CreateGroup("x", ["pc"], [Pc, Mini])).Message);
        Assert.Equal(ChatText.PickTwo, Assert.Throws<ArgumentException>(() => chat.CreateGroup("x", ["pc", "stranger"], [Pc, Mini])).Message);
        Assert.Throws<ArgumentException>(() => chat.CreateGroup(" \n", ["pc", "mini"], [Pc, Mini]));
        Assert.Throws<ArgumentException>(() => chat.CreateGroup(new('a', 81), ["pc", "mini"], [Pc, Mini]));
        Assert.Empty(chat.Contacts([]));
        var group = chat.CreateGroup("x", ["pc", "mini"], [Pc, Mini]);
        Assert.Equal(ChatText.PickOne, Assert.Throws<ArgumentException>(() => chat.ChangeGroup(group.Conversation, "x", [], [Pc, Mini])).Message);
        chat.ChangeGroup(group.Conversation, "x", ["pc", "mini"], [Pc, Mini]); Assert.Equal(1, chat.Group(group.Conversation)!.Version); // Nothing changed, so nobody is told.
        chat.LeaveGroup(group.Conversation, [Pc, Mini]); chat.LeaveGroup(group.Conversation, [Pc, Mini]); Assert.Equal(2, chat.Group(group.Conversation)!.Version);
        Assert.Null(chat.Group("pc")); Assert.Null(chat.Group("g" + PartialFiles.NewId()));
    }

    [Fact]
    public void Group_WhatAnotherComputerSays_IsCleanedOrIgnored()
    {
        using var chat = Alone(out var _); var id = PartialFiles.NewId(); var stamp = PartialFiles.NewId(); ChatMember me = new("me", "Me");
        foreach (var bad in new ChatGroupInfo[] { new("nope", "x", [me], 1, stamp), new(id, "x", [me], 1, "?"), new(id, "x", [me], 0, stamp), new(id, "x", [me], int.MaxValue, stamp), new(id, "x", null!, 1, stamp) })
            chat.Receive(From("pc", "hi", bad));
        Assert.Equal(["pc"], chat.Contacts([]).Select(c => c.Id)); Assert.Equal(5, chat.Count("pc")); // The text still counts.
        chat.Receive(From("pc", "hi", new(id, "a\nb\u0007", [me, null!, new("", "x"), new("mini", "Mini\n1"), new("mini", "again"), new(new('x', 129), "long")], 1, stamp)));
        var group = chat.Group("g" + id)!;
        Assert.Equal("a b", group.Name); Assert.Equal(["PC", "Mini 1"], group.Members.Select(m => m.Name)); Assert.False(group.Left);
        chat.Receive(From("pc", "hi", new(id, "\n", Enumerable.Range(0, 300).Select(i => new ChatMember("m" + i, "")).Append(me).ToArray(), 2, stamp)));
        Assert.Equal(("Group", true), (chat.Group("g" + id)!.Name, chat.Group("g" + id)!.Members.Count <= ChatEngine.MaxMembers + 1));
    }

    [Fact]
    public void Status_SaysWhoIsInAGroup_AndWhoCannotShowOne()
    {
        using var chat = Alone(out var _); var id = chat.CreateGroup("Servers", ["pc", "mini", "nuc"], [Pc, Mini, Nuc]).Conversation;
        string Status(string? host, params FilePeer[] peers) => ChatText.Status(chat.Contacts(peers).Single(c => c.Id == id), Around(peers, chat, host));
        Assert.Equal("With PC, Mini, NUC.", Status(null, Pc, Mini, Nuc with { Online = true }));
        Assert.Equal("With PC, Mini, NUC. 2 of 3 connected; the others get messages when they are back.", Status(null, Pc, Mini, Nuc));
        Assert.StartsWith("With PC, Mini (no longer paired), NUC (no longer paired).", Status(null, Pc));
        Assert.EndsWith("Nobody in it can get messages from this computer now.", Status(null));
        Assert.EndsWith("Mini runs an older WorkOps: there, these messages show up in the chat with this computer.", Status(null, Pc, Mini with { ChatVersion = 1 }));
        Assert.EndsWith("PC and Mini run an older WorkOps: there, these messages show up in the chat with this computer.", Status(null, Pc with { ChatVersion = 0 }, Mini with { ChatVersion = 1 }));
        Assert.EndsWith("Office PC passes them on and runs an older WorkOps, so they show up as single messages until it is updated.", Status("pc", Pc with { ChatVersion = 0 }, Mini));
        chat.Rename("pc", "Tower"); Assert.StartsWith("With Tower, Mini", Status(null, Pc, Mini));
        chat.SendText(id, "bye", [Pc]); chat.LeaveGroup(id, [Pc, Mini]); Assert.StartsWith("This computer isn't in this group", Status(null, Pc, Mini));
        Assert.False(chat.Contacts([Pc, Mini]).Single(c => c.Id == id).CanSend);
    }

    // ---- With a WorkOps from before groups ----------------------------------------------------------------

    /// <summary>The fields the first version of the chat knew. It ignored any others.</summary>
    private sealed record FirstPost(string Id, string ToId, string Kind, DateTime SentUtc, bool ToAll = false, string? Text = null, string? Key = null, string? Name = null, long Size = 0, int Count = 1, bool IsFolder = false, string FromId = "", string FromName = "");
    private static ChatPost AsTheFirstVersionPassesItOn(ChatPost post) => JsonSerializer.Deserialize<ChatPost>(JsonSerializer.Serialize(JsonSerializer.Deserialize<FirstPost>(JsonSerializer.Serialize(post))))!;

    [Fact]
    public void Group_ThroughAnOlderWorkOps_BecomesAnOrdinaryMessage_AndChangesSayNothing()
    {
        using var mine = Alone(out var _); using var theirs = Alone(out var _);
        var id = mine.CreateGroup("Servers", ["pc", "mini"], [Pc, Mini]).Conversation;
        var answer = mine.SendText(id, "hello", [Pc, Mini], mine.QuoteOf(mine.SendText(id, "first", [Pc]).Id));
        foreach (var post in mine.OutboxFor("pc", 10)) theirs.Receive(AsTheFirstVersionPassesItOn(post with { FromId = "mac", FromName = "Mac" }));
        Assert.Equal(["mac"], theirs.Contacts([]).Select(c => c.Id)); Assert.Equal(["first", "hello"], theirs.Messages("mac").Select(m => m.Text));
        Assert.NotNull(answer.Quote); Assert.All(theirs.Messages("mac"), m => Assert.Null(m.Quote));
    }

    [Fact]
    public async Task OlderWorkOps_IsKnownByItsPoll()
    {
        await using var rig = new FileShareRig(); await rig.StartAsync(); var old = rig.Pair("Old", connect: false); using var http = rig.Http(old);
        Assert.Null(rig.Hub.Peers()[0].Chat);
        using (var answer = await http.PostAsJsonAsync("poll", new { Since = 0, WaitSeconds = 0, Shelf = Array.Empty<object>(), Chat = 1 })) answer.EnsureSuccessStatusCode();
        Assert.True(rig.Hub.Peers()[0].HasOldChat);
        rig.Connect(old); await Until(() => old.Link!.State == FileLinkState.Online, "the update");
        Assert.False(rig.Hub.Peers()[0].HasOldChat); Assert.False(old.Link!.Snapshot!.Host.HasOldChat);
        Assert.True(new FilePeer("x", "x", "", true, true).HasOldChat); // What an older sharing computer says about itself.
    }

    [Fact]
    public void HistoryOfTheFirstVersion_IsStillThere_AndGetsTheNewThings()
    {
        var folder = Path.Combine(Path.GetTempPath(), "workops-chat-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        using (var db = new SqliteConnection($"Data Source={Path.Combine(folder, "chat.db")};Pooling=False"))
        {
            db.Open(); using var make = db.CreateCommand();
            make.CommandText = """
                CREATE TABLE messages(seq INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE, conversation TEXT NOT NULL, unread INTEGER NOT NULL, body TEXT NOT NULL);
                CREATE TABLE links(key TEXT PRIMARY KEY, message TEXT NOT NULL) WITHOUT ROWID;
                CREATE TABLE names(peer TEXT PRIMARY KEY, name TEXT NOT NULL, given INTEGER NOT NULL) WITHOUT ROWID;
                INSERT INTO names VALUES('pc','Tower',1);
                INSERT INTO messages(id, conversation, unread, body) VALUES
                ('11111111111111111111111111111111','pc',1,'{"Id":"11111111111111111111111111111111","Conversation":"pc","Incoming":true,"FromId":"pc","FromName":"PC","SentUtc":"2026-12-28T10:00:00Z","Text":"git pull","Count":1,"IsFolder":false,"Sources":[],"To":[],"State":2}'),
                ('22222222222222222222222222222222','all',0,'{"Id":"22222222222222222222222222222222","Conversation":"all","Incoming":false,"FromId":"","FromName":"","SentUtc":"2026-12-28T10:01:00Z","Text":"to all","Count":1,"IsFolder":false,"Sources":[],"To":[{"PostId":"33333333333333333333333333333333","PeerId":"pc","PeerName":"PC","State":2,"Arrived":0,"Refused":0}],"State":0}');
                """;
            make.ExecuteNonQuery();
        }
        using var chat = At(folder); var around = Around([Pc], chat);
        Assert.Equal(["all", "pc"], chat.Contacts([Pc]).Select(c => c.Id)); Assert.Equal(1, chat.Unread());
        var line = chat.Lines("pc", around).Single(); Assert.Equal(("git pull", "Tower", false, null), (line.Text, line.Who, line.Pinned, line.Quote));
        chat.Pin(line.Id, true); Assert.True(chat.Lines("pc", around).Single().Pinned); Assert.Single(chat.Find("PULL", 10));
        var quote = chat.QuoteOf(line.Id)!; chat.SendText("pc", "done", [Pc], quote); Assert.Equal(line.Id, chat.Quoted(quote, "pc"));
        chat.CreateGroup("Servers", ["pc", "mini"], [Pc, Mini]); Assert.Equal(["all", "g", "pc", "mini"], chat.Contacts([Pc, Mini]).Select(c => c.Group == null ? c.Id : "g"));
    }

    // ---- Replies ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reply_InAGroup_LeadsToTheMessageOnEveryComputer()
    {
        var (rig, mac, laptop) = await ThreeAsync(); await using var _ = rig;
        var id = mac.Chat.CreateGroup("Servers", [rig.Office.Id, laptop.Id], Others(rig, mac)).Conversation;
        mac.Chat.SendText(id, "Which port?\nThe web one.", Others(rig, mac));
        await Until(() => laptop.Texts(id).Length == 1 && rig.Office.Texts(id).Length == 1, "the question");
        laptop.Chat.SendText(id, "8443", laptop.Chat.Reached(TheGroup(laptop)!, Others(rig, laptop)), laptop.Chat.QuoteOf(laptop.With(id)[0].Id));
        await Until(() => mac.Texts(id).Length == 2 && rig.Office.Texts(id).Length == 2, "the answer");
        // Each computer sees who wrote the question from where it stands, and finds it.
        foreach (var (computer, who) in new[] { (mac, "You"), (laptop, "Mac"), (rig.Office, "Mac") })
        {
            Assert.Equal((who, "Which port? The web one."), computer.Chat.Lines(id, Around([], computer.Chat))[1].Quote);
            Assert.Equal(computer.With(id)[0].Id, computer.Chat.Quoted(computer.With(id)[1].Quote!, id));
            Assert.Null(computer.Chat.Quoted(computer.With(id)[1].Quote!, "elsewhere"));
        }
        // An answer to one's own message, with a file, and after the message is gone.
        await mac.Chat.SendFilesAsync(id, [mac.Write("ports.txt", "8443")], Others(rig, mac), mac.Chat.QuoteOf(mac.With(id)[0].Id));
        await Until(() => rig.Office.Texts(id).Length == 3, "the file");
        Assert.Equal("Mac", rig.Office.Chat.Lines(id, Around([], rig.Office.Chat))[2].Quote!.Value.Who); Assert.Equal("You", mac.Chat.Lines(id, Around([], mac.Chat))[2].Quote!.Value.Who);
        rig.Office.Chat.DeleteMessage(rig.Office.With(id)[0].Id);
        Assert.Null(rig.Office.Chat.Quoted(rig.Office.With(id)[0].Quote!, id)); Assert.NotNull(rig.Office.With(id)[0].Quote);
    }

    [Fact]
    public void Quote_IsShortAndClean()
    {
        using var chat = Alone(out var _);
        chat.Receive(From("pc", new('a', 500), message: PartialFiles.NewId())); var quote = chat.QuoteOf(chat.Messages("pc")[0].Id)!;
        Assert.Equal(new string('a', 200) + "…", quote.Text); Assert.Equal(chat.Messages("pc")[0].Origin, quote.Message); Assert.Null(chat.QuoteOf("nothing"));
        chat.Receive(From("pc", "hi", quote: new("not an id", true, "", "", "x"))); Assert.Null(chat.Messages("pc")[1].Quote);
        chat.Receive(From("pc", "hi", quote: new(quote.Message, false, null!, "a\nb", "one\ntwo\u0007" + new string('x', 500)))); var kept = chat.Messages("pc")[2].Quote!;
        Assert.Equal(("", "a b", ChatEngine.MaxQuote + 2, false), (kept.FromId, kept.FromName, kept.Text.Length, kept.Mine)); Assert.StartsWith("one two", kept.Text);
        chat.Receive(From("pc", new string('a', 199) + "😀 and more")); Assert.Equal(new string('a', 199) + "…", chat.QuoteOf(chat.Messages("pc")[3].Id)!.Text); // Never half a character.
    }

    // ---- Pins, search, and going to a message ----------------------------------------------------------------

    [Fact]
    public void Pins_StayPerConversation_NewestFirst_UntilUnpinnedOrDeleted()
    {
        var chat = Alone(out var folder);
        var one = chat.SendText("pc", "docker compose up -d", [Pc]); var two = chat.SendText("pc", "line 1\nline 2 " + new string('x', 300), [Pc]); var other = chat.SendText("mini", "elsewhere", [Mini]);
        foreach (var message in new[] { one, two, other, one }) chat.Pin(message.Id, true);
        chat.Pin("nothing", true); chat.Dispose();
        using var again = At(folder); var around = Around([Pc], again);
        Assert.Equal([two.Id, one.Id], again.Pinned("pc").Select(m => m.Id));
        var shown = ChatText.Pinned(again.Pinned("pc")[0], around); Assert.StartsWith("line 1 line 2", shown.Short); Assert.Equal((201, two.Text, "You"), (shown.Short.Length, shown.Text, shown.Who));
        again.Pin(two.Id, false); again.DeleteMessage(one.Id); Assert.Empty(again.Pinned("pc")); Assert.Single(again.Pinned("mini"));
    }

    [Fact]
    public async Task Find_LooksInTextsAndFileNames_WhateverTheCase()
    {
        using var chat = Alone(out var folder); var around = Around([Pc], chat); var now = DateTime.Now;
        chat.SendText("pc", "sudo systemctl restart nginx", [Pc]); chat.Receive(From("mini", "Das Café schließt um ÄRGER")); chat.SendText("pc", "100% of 'it'; DROP_TABLE\\", [Pc]);
        File.WriteAllText(Path.Combine(folder, "Restart plan.txt"), "x"); await chat.SendFilesAsync("pc", [Path.Combine(folder, "Restart plan.txt")], [Pc]);
        string[] Texts(string words) => chat.Find(words, 10).Select(m => m.Text ?? m.FileName!).ToArray();
        Assert.Equal(["Restart plan.txt", "sudo systemctl restart nginx"], Texts("RESTART")); Assert.Equal(["sudo systemctl restart nginx"], Texts("  nginx\trestart "));
        Assert.Single(Texts("cafe")); Assert.Single(Texts("ärger")); Assert.Single(Texts("100% 'it'")); Assert.Single(Texts("drop_t"));
        Assert.Empty(Texts("Conversation")); Assert.Empty(Texts("nginx apache")); Assert.Empty(Texts(" ")); Assert.Single(chat.Find("restart", 1));

        var hit = ChatText.Hit(chat.Find("RESTART", 10)[1], "RESTART", "PC", around, now);
        Assert.Equal(("PC · You", "sudo systemctl ", "restart", " nginx"), (hit.Where, hit.Before, hit.Match, hit.After));
        chat.Receive(From("mini", new string('a', 500) + "\nneedle\n" + new string('b', 500))); hit = ChatText.Hit(chat.Find("needle", 1)[0], "needle", "MINI", around, now);
        Assert.Equal(("MINI", "…" + new string('a', 29) + " ", "needle"), (hit.Where, hit.Before, hit.Match)); Assert.EndsWith("…", hit.After); Assert.DoesNotContain("\n", hit.After);
        hit = ChatText.Hit(chat.Find("restart plan", 1)[0], "restart plan", "PC", around, now); Assert.Equal(("", "Restart"), (hit.Before, hit.Match));
    }

    [Fact]
    public void Around_ShowsAnOldMessageWithWhatStandsNextToIt()
    {
        using var chat = Alone(out var _); var all = Enumerable.Range(0, 30).Select(i => chat.SendText(i % 2 == 0 ? "pc" : "mini", $"{i}", [i % 2 == 0 ? Pc : Mini])).ToArray();
        var place = chat.Place(all[10].Id)!.Value; Assert.Equal(9, place.Newer); Assert.Null(chat.Place("nothing"));
        var (lines, earlier, later) = chat.LinesAround("pc", Around([Pc], chat), place.Seq, 2, 3);
        Assert.Equal(["6", "8", "10", "12", "14", "16"], lines.Select(l => l.Text)); Assert.True(earlier); Assert.True(later);
        (lines, earlier, later) = chat.LinesAround("pc", Around([Pc], chat), place.Seq, 5, 9);
        Assert.Equal(15, lines.Count); Assert.False(earlier); Assert.False(later);
    }

    // ---- Pictures --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("a.png", true)] [InlineData("A.JPEG", true)] [InlineData("a.webp", true)] [InlineData("a.svg", false)] [InlineData("a.png.exe", false)] [InlineData("a", false)] [InlineData(null, false)]
    public void IsPicture_OnlyKindsBothAppsCanDraw(string? name, bool picture) => Assert.Equal(picture, ChatText.IsPicture(name));

    [Fact]
    public async Task Picture_ShowsOnceItIsAllHere_AndNeverForAFolderOrALink()
    {
        var (rig, mac, laptop) = await ThreeAsync(laptopOn: false); await using var _ = rig;
        var path = mac.Write("photo.png", Png(10, 10)); Directory.CreateDirectory(Path.Combine(mac.Disk, "trip")); mac.Write("trip/a.png", Png(10, 10));
        await mac.Chat.SendFilesAsync(rig.Office.Id, [path, Path.Combine(mac.Disk, "trip")], [rig.Office.Peer]);
        mac.Chat.SendText(rig.Office.Id, "https://example.com/a.png", [rig.Office.Peer]);
        await Until(() => rig.Office.With(mac.Id) is { Count: 3 } all && all.All(m => !m.IsFile || m.State == ChatState.Delivered), "the files");
        var here = rig.Office.Chat.Lines(mac.Id, Around([], rig.Office.Chat)); var there = mac.Chat.Lines(rig.Office.Id, Around([], mac.Chat));
        Assert.Equal([Path.Combine(rig.Office.Receive, "photo.png")], here.Select(l => l.Picture).OfType<string>()); Assert.Equal([path], there.Select(l => l.Picture).OfType<string>());
        await mac.Chat.SendFilesAsync(laptop.Id, [path], [laptop.Peer]); Assert.Equal(path, mac.Chat.Lines(laptop.Id, Around([], mac.Chat))[0].Picture); // One's own, also while it waits.
        var waiting = new ChatMessage { Id = "x", Conversation = "pc", Incoming = true, FileName = "a.png", Key = PartialFiles.NewId(), State = ChatState.Waiting, Path = path };
        Assert.Null(ChatText.Line(waiting, mac.Engine, Around([], mac.Chat), DateTime.Now).Picture);
    }

    private static byte[] Png(int width, int height) { byte[] head = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, 0, 0, 0, 0, 0, 0, 0, 0, 8, 2]; BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(16), width); BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(20), height); return head; }
    private static byte[] Bmp(int width, int height) { byte[] head = [.. "BM"u8, .. new byte[24]]; BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(18), width); BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(22), height); return head; }
    private static byte[] Webp(string kind, params byte[] rest) => [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBPVP8"u8, (byte)kind[0], 0, 0, 0, 0, .. rest];
    private static byte[] Jpeg(params byte[][] parts) => [0xFF, 0xD8, .. parts.SelectMany(p => p), .. (byte[])[0xFF, 0xC2, 0, 11, 8, 0x02, 0x00, 0x03, 0x00, 3, 0, 0, 0], .. new byte[30]]; // 768 wide, 512 high.
    private static byte[] Exif(bool little, ushort turn, uint start = 8, ushort tag = 0x0112)
    {
        byte[] Short(ushort v) => little ? [(byte)v, (byte)(v >> 8)] : [(byte)(v >> 8), (byte)v]; byte[] Long(uint v) => little ? [.. Short((ushort)v), .. Short((ushort)(v >> 16))] : [.. Short((ushort)(v >> 16)), .. Short((ushort)v)];
        byte[] body = [.. "Exif\0\0"u8, .. little ? "II"u8 : "MM"u8, .. Short(42), .. Long(start), .. Short(2), .. Short(0x010F), .. new byte[10], .. Short(tag), .. Short(3), .. Long(1), .. Short(turn), 0, 0];
        return [0xFF, 0xE1, (byte)((body.Length + 2) >> 8), (byte)(body.Length + 2), .. body];
    }
    private static ChatPicture? Look(byte[] file) { using var stream = new MemoryStream(file); var found = ChatPicture.Look(stream); Assert.Equal(0, stream.Position); return found; }

    [Fact]
    public void Look_ReadsTheSizeOfEveryKind()
    {
        Assert.Equal(new(4000, 3000), Look(Png(4000, 3000)));
        Assert.Equal(new(300, 200), Look([.. "GIF89a"u8, 0x2C, 1, 200, 0, .. new byte[20]]));
        Assert.Equal(new(640, 480), Look(Bmp(640, 480))); Assert.Equal(new(640, 480), Look(Bmp(640, -480)));
        Assert.Equal(new(258, 3), Look(Webp("X", 0, 0, 0, 0, 1, 1, 0, 2, 0, 0)));
        Assert.Equal(new(5, 9), Look(Webp("L", 0x2F, 4, 0, 2, 0, 0, 0, 0, 0, 0))); // 14 bits each, one less than the size.
        Assert.Equal(new(320, 200), Look(Webp(" ", 0, 0, 0, 0x9D, 1, 0x2A, 0x40, 0x41, 200, 0x40)));
        Assert.Equal(new(768, 512), Look(Jpeg())); Assert.Equal(new(768, 512), Look(Jpeg([0xFF, 0xDB, 0, 4, 1, 2], [0xFF, 0xC4, 0, 2])));
        Assert.Equal(new(768, 512, 6), Look(Jpeg(Exif(true, 6)))); Assert.Equal(new(768, 512, 3), Look(Jpeg(Exif(false, 3))));
    }

    [Fact]
    public void Look_RefusesWhatIsNoPicture_OrTooLarge()
    {
        foreach (var bad in new byte[][] { [], new byte[40], [.. "RIFF"u8, .. new byte[40]], Webp("?", new byte[10]), Webp("X", 1), Png(0, 5), Png(-1, 5), Png(20_000, 20_000), Bmp(5, int.MinValue), [0xFF, 0xD8, .. new byte[40]], [0xFF, 0xD8, 0xFF, 0xDB, 0, 1, .. new byte[40]], [0xFF, 0xD8, 0xFF, 0xDB, 0xFF, 0xFF, .. new byte[40]],
            [0xFF, 0xD8, .. Enumerable.Repeat<byte[]>([0xFF, 0xDB, 0, 2], 600).SelectMany(p => p)] }) Assert.Null(Look(bad));
        foreach (var plain in new[] { Exif(true, 9), Exif(true, 0), Exif(true, 6, start: 5000), Exif(true, 6, start: uint.MaxValue), Exif(true, 6, tag: 0x0113), [0xFF, 0xE1, 0, 6, 1, 2, 3, 4], [0xFF, 0xE1, 0, 20, .. new byte[18]] }) Assert.Equal(1, Look(Jpeg(plain))!.Turn);
        using var large = new Large(); Assert.Null(ChatPicture.Look(large));
    }
    private sealed class Large : MemoryStream { public override long Length => ChatPicture.MaxBytes + 1; }

    [Fact]
    public void Picture_FitsInsideThePreview_TurnedAsThePhoneWasHeld()
    {
        Assert.Equal((320, 240), new ChatPicture(4000, 3000).Shown); Assert.Equal(640, new ChatPicture(4000, 3000).DecodeWidth);
        Assert.Equal((180, 240), new ChatPicture(4000, 3000, 6).Shown); Assert.Equal(480, new ChatPicture(4000, 3000, 6).DecodeWidth);
        Assert.Equal((16, 16), new ChatPicture(16, 16).Shown); Assert.Equal(16, new ChatPicture(16, 16).DecodeWidth);
        Assert.Equal((320, 1), new ChatPicture(100_000, 10).Shown); Assert.Equal(1, new ChatPicture(10, 100_000).DecodeWidth);
        Assert.Equal([(0, false), (0, true), (180, false), (180, true), (270, true), (90, false), (90, true), (270, false)], Enumerable.Range(1, 8).Select(t => new ChatPicture(1, 1, t)).Select(p => (p.Degrees, p.Mirrored)));
    }
}
