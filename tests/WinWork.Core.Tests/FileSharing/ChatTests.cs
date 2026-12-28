using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using WinWork.Core.FileSharing;
using static WinWork.Core.Tests.FileSharing.FileShareRig;

namespace WinWork.Core.Tests.FileSharing;

/// <summary>The chat between computers, over real HTTPS between separate engines and databases.</summary>
public sealed class ChatTests
{
    private static ChatState StateOf(FileShareRig.Computer computer, string conversation, int message = 0) => computer.With(conversation)[message].To[0].State;
    private static ChatAround Around(FileShareRig rig, FileShareRig.Computer mac) => new(mac.Link?.Snapshot is { } s ? [s.Host, .. s.Others] : [rig.Office.Peer with { Online = false }], "Office PC", rig.Office.Id, mac.Chat.GivenNames(), mac.Chat.IsBlocked);

    private static async Task<(FileShareRig Rig, FileShareRig.Computer Mac)> StartAsync(bool officeChat = true, bool macChat = true)
    {
        var rig = new FileShareRig(officeChat); await rig.StartAsync();
        var mac = rig.Pair("Mac", chat: macChat);
        await Until(() => mac.Link!.State == FileLinkState.Online, "the Mac to connect");
        return (rig, mac);
    }

    private static async Task<(FileShareRig Rig, FileShareRig.Computer Mac, FileShareRig.Computer Laptop)> ThreeAsync(bool laptopOn = true)
    {
        var (rig, mac) = await StartAsync(); var laptop = rig.Pair("Laptop", connect: laptopOn);
        await Until(() => mac.Link!.Snapshot?.Others.Count == 1 && (!laptopOn || laptop.Link!.State == FileLinkState.Online), "everyone to know each other");
        return (rig, mac, laptop);
    }

    [Fact]
    public async Task Text_GoesBothWays_AndIsMarkedDelivered()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        ChatArrival? told = null; rig.Office.Chat.Arrived += a => told = a;
        mac.Chat.SendText(rig.Office.Id, "git pull\r\n\tdotnet build\r\n", [rig.Office.Peer]);
        await Until(() => rig.Office.Texts(mac.Id).Length == 1, "the text to arrive");
        rig.Office.Chat.SendText(mac.Id, "Done ✅", [mac.Peer]);
        await Until(() => mac.Texts(rig.Office.Id).Length == 2, "the answer");
        await Until(() => StateOf(mac, rig.Office.Id) == ChatState.Delivered && StateOf(rig.Office, mac.Id, 1) == ChatState.Delivered, "both to be marked delivered");
        Assert.Equal(["git pull\n\tdotnet build", "Done ✅"], rig.Office.Texts(mac.Id));
        Assert.Equal(["git pull\n\tdotnet build", "Done ✅"], mac.Texts(rig.Office.Id));
        Assert.Equal((mac.Id, "Mac"), (told!.Conversation, told.FromName));
        Assert.Equal(1, mac.Chat.Unread());
        mac.Chat.MarkRead(rig.Office.Id);
        Assert.Equal(0, mac.Chat.Unread());
    }

    [Fact]
    public async Task Texts_WrittenWhileTheSharingComputerIsOff_ArriveOnceAndInOrder_AlsoAfterARestart()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        await rig.StopAsync();
        for (var i = 0; i < 30; i++) mac.Chat.SendText(rig.Office.Id, $"line {i}", [rig.Office.Peer]);
        await mac.RestartAsync();
        Assert.All(mac.With(rig.Office.Id), m => Assert.Equal(ChatState.Waiting, m.To[0].State));
        rig.Connect(mac); await rig.StartAsync();
        await Until(() => rig.Office.Texts(mac.Id).Length >= 30 && mac.With(rig.Office.Id).All(m => m.To[0].State == ChatState.Delivered), "all to arrive");
        Assert.Equal(Enumerable.Range(0, 30).Select(i => $"line {i}"), rig.Office.Texts(mac.Id));
    }

    [Fact]
    public async Task Texts_WrittenOnTheSharingComputerWhileTheOtherIsOff_ArriveOnceAndInOrder_AlsoAfterARestart()
    {
        await using var rig = new FileShareRig(); await rig.StartAsync();
        var mac = rig.Pair("Mac", connect: false);
        for (var i = 0; i < 250; i++) rig.Office.Chat.SendText(mac.Id, $"line {i}", [mac.Peer]); // More than one poll carries.
        await rig.RestartOfficeAsync();
        rig.Connect(mac);
        await Until(() => mac.Chat.Count(rig.Office.Id) >= 250 && rig.Office.Chat.Messages(mac.Id, 500).All(m => m.To[0].State == ChatState.Delivered), "all to arrive");
        Assert.Equal(Enumerable.Range(0, 250).Select(i => $"line {i}"), mac.Chat.Messages(rig.Office.Id, 500).Select(m => m.Text));
    }

    [Fact]
    public async Task Text_AnswerGetsLost_IsStoredOnce()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var lost = 0;
        rig.LoseAnswer = ctx => ctx.Request.Path.Value!.Contains("/chat/") && Interlocked.Increment(ref lost) <= 4;
        mac.Chat.SendText(rig.Office.Id, "from the Mac", [rig.Office.Peer]);
        rig.Office.Chat.SendText(mac.Id, "from the office", [mac.Peer]);
        await Until(() => lost > 4 && StateOf(mac, rig.Office.Id, mac.With(rig.Office.Id).ToList().FindIndex(m => !m.Incoming)) == ChatState.Delivered
            && rig.Office.With(mac.Id).Single(m => !m.Incoming).To[0].State == ChatState.Delivered, "both to get through", 60);
        await Task.Delay(300);
        Assert.Equal(["from the Mac", "from the office"], rig.Office.Texts(mac.Id).Order());
        Assert.Equal(["from the Mac", "from the office"], mac.Texts(rig.Office.Id).Order());
    }

    [Fact]
    public async Task Text_BetweenTwoPairedComputers_IsPassedOn_AndOnlyMarkedDeliveredWhenItIs()
    {
        var (rig, mac, laptop) = await ThreeAsync(laptopOn: false); await using var _ = rig;
        mac.Chat.SendText(laptop.Id, "hello laptop", [laptop.Peer]);
        await Until(() => StateOf(mac, laptop.Id) == ChatState.PassedOn, "the office PC to take it");
        Assert.Contains("waiting for Laptop", mac.Chat.Lines(laptop.Id, Around(rig, mac))[0].Detail);
        await rig.RestartOfficeAsync(); // What waits there survives this.
        rig.Connect(laptop);
        await Until(() => laptop.Texts(mac.Id).Length == 1, "the laptop to get it");
        await Until(() => StateOf(mac, laptop.Id) == ChatState.Delivered, "the Mac to hear about it");
        Assert.Equal("Mac", laptop.With(mac.Id)[0].FromName);
        Assert.Empty(rig.Office.Chat.Contacts([]));
        // Nothing of it stays on the computer in between.
        await rig.RestartOfficeAsync(); await rig.StopAsync(); rig.Office.Chat.Dispose();
        Assert.DoesNotContain("hello laptop", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(rig.Office.Disk, "data", "chat.db"))));
    }

    [Fact]
    public async Task Everyone_GetsItInTheSharedConversation_AndTheSenderSeesHowMany()
    {
        var (rig, mac, laptop) = await ThreeAsync(); await using var _ = rig;
        mac.Chat.SendText(ChatEngine.Everyone, "lunch?", [rig.Office.Peer, laptop.Peer]);
        await Until(() => mac.With(ChatEngine.Everyone)[0].To.All(d => d.State == ChatState.Delivered), "both to have it");
        Assert.Equal(["lunch?"], rig.Office.Texts(ChatEngine.Everyone)); Assert.Equal(["lunch?"], laptop.Texts(ChatEngine.Everyone));
        Assert.Equal("Delivered to all 2", mac.Chat.Lines(ChatEngine.Everyone, Around(rig, mac))[0].Detail);
        Assert.Equal(1, laptop.Chat.Contacts([]).Single(c => c.IsEveryone).Unread);
    }

    [Fact]
    public async Task Files_ShowInTheChatOnBothSides_WithWhereTheyAre()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var big = RandomNumberGenerator.GetBytes(20 * 1024 * 1024 + 3);
        mac.Write("Trip/a.jpg", "a"); mac.Write("Trip/day 2/b.jpg", "b");
        await mac.Chat.SendFilesAsync(rig.Office.Id, [mac.Write("film.bin", big), Path.Combine(mac.Disk, "Trip")], [rig.Office.Peer]);
        await Until(() => mac.With(rig.Office.Id).All(m => m.To[0].State == ChatState.Delivered) && rig.Office.With(mac.Id).Count == 2 && rig.Office.With(mac.Id).All(m => m.State == ChatState.Delivered), "both to be there");
        var (film, trip) = (rig.Office.With(mac.Id)[0], rig.Office.With(mac.Id)[1]);
        Assert.Equal(big, File.ReadAllBytes(film.Path!));
        Assert.Equal(("Trip", 2, true, Path.Combine(rig.Office.Receive, "Trip")), (trip.FileName, trip.Count, trip.IsFolder, trip.Path));
        // Clearing the list of transfers doesn't change what the chat says.
        mac.Engine.ClearFinished(); rig.Office.Engine.ClearFinished(); await rig.RestartOfficeAsync();
        Assert.All(rig.Office.With(mac.Id), m => Assert.Equal(ChatState.Delivered, m.State));
    }

    [Fact]
    public async Task Files_ManyLooseOnes_AreOneMessage()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var count = await mac.Chat.SendFilesAsync(rig.Office.Id, Enumerable.Range(0, 25).Select(i => mac.Write($"p{i}.jpg", $"{i}")).ToArray(), [rig.Office.Peer]);
        await Until(() => rig.Office.With(mac.Id) is [{ State: ChatState.Delivered }], "the photos");
        Assert.Equal((25, "25 files"), (count, rig.Office.Texts(mac.Id)[0]));
        Assert.Equal(25, Directory.GetFiles(rig.Office.Receive).Length);
    }

    [Fact]
    public async Task File_BetweenTwoPairedComputers_IsDeliveredOnlyWhenTheOtherOneHasIt()
    {
        var (rig, mac, laptop) = await ThreeAsync(laptopOn: false); await using var _ = rig;
        await mac.Chat.SendFilesAsync(laptop.Id, [mac.Write("a.txt", "hello")], [laptop.Peer]);
        await Until(() => StateOf(mac, laptop.Id) == ChatState.PassedOn, "the office PC to take it");
        rig.Connect(laptop);
        await Until(() => StateOf(mac, laptop.Id) == ChatState.Delivered && laptop.With(mac.Id)[0].State == ChatState.Delivered, "the laptop to have it");
        Assert.Equal("hello", File.ReadAllText(laptop.With(mac.Id)[0].Path!));
    }

    [Fact]
    public async Task File_ThatDisappeared_Fails_AndCanBeSentAgain()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        await rig.StopAsync(); await Until(() => mac.Link!.State == FileLinkState.Unreachable, "the Mac to notice");
        var file = mac.Write("a.txt", "one");
        await mac.Chat.SendFilesAsync(rig.Office.Id, [file], [rig.Office.Peer]);
        await Until(() => mac.Engine.Jobs()[0].State == FileJobState.Waiting, "it to be ready");
        File.Delete(file); await rig.StartAsync();
        await Until(() => StateOf(mac, rig.Office.Id) == ChatState.Failed, "it to fail");
        await Until(() => rig.Office.With(mac.Id) is [{ State: ChatState.Stopped }], "the office PC to stop expecting it");
        var line = mac.Chat.Lines(rig.Office.Id, Around(rig, mac))[0];
        Assert.True(line.CanRetry); Assert.Contains("isn't there any more", line.Detail);
        mac.Write("a.txt", "two");
        await mac.Chat.RetryAsync(line.Id);
        await Until(() => StateOf(mac, rig.Office.Id) == ChatState.Delivered && rig.Office.Has("Received/a.txt"), "it to arrive after all");
        Assert.Single(mac.With(rig.Office.Id));
        Assert.Equal("two", rig.Office.Read("Received/a.txt"));
        await Until(() => rig.Office.With(mac.Id).Any(m => m.State == ChatState.Delivered), "the chat there to say so");
    }

    [Fact]
    public async Task Shelf_StaysOutOfTheChat()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        await rig.Office.Engine.ShelveAsync([rig.Office.Write("a.txt", "a")]);
        await Until(() => mac.Link!.Snapshot?.Shelf.Count == 1, "the shelf to show");
        await mac.Link!.TakeAsync(mac.Link.Snapshot!.Shelf[0].Id);
        await Until(() => mac.Has("Received/a.txt"), "the file");
        Assert.Empty(mac.Chat.Contacts([])); Assert.Empty(rig.Office.Chat.Contacts([]));
    }

    // ---- Blocking -------------------------------------------------------------------------------------

    [Fact]
    public async Task Block_OnTheSharingComputer_RefusesTextsAndFiles_UntilUnblocked()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        rig.Office.Chat.Block(mac.Id);
        mac.Chat.SendText(rig.Office.Id, "hello?", [rig.Office.Peer]);
        await mac.Chat.SendFilesAsync(rig.Office.Id, [mac.Write("a.txt", "a")], [rig.Office.Peer]);
        await Until(() => mac.With(rig.Office.Id).All(m => m.To[0].State == ChatState.Failed), "both to be refused");
        Assert.All(mac.With(rig.Office.Id), m => Assert.Contains("blocked", m.To[0].Error));
        Assert.Empty(rig.Office.With(mac.Id)); Assert.False(rig.Office.Has("Received/a.txt"));
        Assert.Throws<InvalidOperationException>(() => rig.Office.Chat.SendText(mac.Id, "x", [mac.Peer]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Office.Chat.SendFilesAsync(mac.Id, ["/x"], [mac.Peer]));

        rig.Office.Chat.Unblock(mac.Id);
        await Task.Delay(300); Assert.Empty(rig.Office.With(mac.Id)); // Doesn't come by itself.
        foreach (var message in mac.With(rig.Office.Id)) await mac.Chat.RetryAsync(message.Id);
        await Until(() => mac.With(rig.Office.Id).All(m => m.To[0].State == ChatState.Delivered) && rig.Office.With(mac.Id).Count == 2, "both to arrive now");
        Assert.Contains("hello?", rig.Office.Texts(mac.Id));
    }

    [Fact]
    public async Task Block_OnAPairedComputer_RefusesTheOneButNotTheOthers_AndSurvivesARestart()
    {
        var (rig, mac, laptop) = await ThreeAsync(); await using var _ = rig;
        laptop.Chat.Block(mac.Id); await laptop.RestartAsync(); rig.Connect(laptop);
        await Until(() => laptop.Link!.State == FileLinkState.Online, "the laptop to be back");
        mac.Chat.SendText(ChatEngine.Everyone, "to all", [rig.Office.Peer, laptop.Peer]);
        await mac.Chat.SendFilesAsync(laptop.Id, [mac.Write("a.txt", "a")], [laptop.Peer]);
        rig.Office.Chat.SendText(laptop.Id, "from the office", [laptop.Peer]);
        await Until(() => laptop.Texts(rig.Office.Id).Length == 1, "the office PC to get through");
        await Until(() => mac.With(ChatEngine.Everyone)[0].To.All(d => d.State is ChatState.Delivered or ChatState.Failed) && StateOf(mac, laptop.Id) == ChatState.Failed, "the Mac to hear about it");
        Assert.Equal(ChatState.Delivered, mac.With(ChatEngine.Everyone)[0].To.Single(d => d.PeerId == rig.Office.Id).State);
        Assert.Contains("blocked", mac.With(laptop.Id)[0].To[0].Error);
        Assert.Empty(laptop.With(ChatEngine.Everyone)); Assert.False(laptop.Has("Received/a.txt"));
    }

    [Fact]
    public async Task Block_StopsWhatWasStillWaiting()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        await rig.StopAsync(); await Until(() => mac.Link!.State == FileLinkState.Unreachable, "the Mac to notice");
        mac.Chat.SendText(rig.Office.Id, "never mind", [rig.Office.Peer]);
        await mac.Chat.SendFilesAsync(rig.Office.Id, [mac.Write("a.txt", "a")], [rig.Office.Peer]);
        mac.Chat.Block(rig.Office.Id);
        Assert.All(mac.With(rig.Office.Id), m => Assert.Equal(ChatState.Stopped, m.To[0].State));
        await rig.StartAsync(); await Until(() => mac.Link!.State == FileLinkState.Online, "the Mac to be back");
        await Task.Delay(500);
        Assert.Empty(rig.Office.With(mac.Id)); Assert.False(rig.Office.Has("Received/a.txt"));
        var contact = mac.Chat.Contacts([rig.Office.Peer]).Single();
        Assert.True(contact.Blocked); Assert.False(contact.CanSend); Assert.Equal(ChatText.BlockedHint, ChatText.Status(contact, Around(rig, mac)));
    }

    // ---- Other WorkOps versions -------------------------------------------------------------------------

    [Fact]
    public async Task OlderWorkOpsOnTheSharingComputer_GetsFiles_AndTextsWaitWithTheReason()
    {
        var (rig, mac) = await StartAsync(officeChat: false); await using var _ = rig;
        mac.Chat.SendText(rig.Office.Id, "hello", [rig.Office.Peer]);
        await mac.Chat.SendFilesAsync(rig.Office.Id, [mac.Write("a.txt", "a")], [rig.Office.Peer]);
        await Until(() => rig.Office.Has("Received/a.txt") && StateOf(mac, rig.Office.Id, 1) == ChatState.Delivered, "the file");
        Assert.Equal(ChatState.Waiting, StateOf(mac, rig.Office.Id));
        var around = Around(rig, mac) with { Peers = [mac.Link!.Snapshot!.Host with { Chat = false }] }; // As the service reports it.
        Assert.Contains("updated on Office PC", mac.Chat.Lines(rig.Office.Id, around)[0].Detail);
        Assert.Contains("older WorkOps", ChatText.Status(mac.Chat.Contacts(around.Peers).Single(), around));
    }

    [Fact]
    public async Task OlderWorkOpsOnThePairedComputer_GetsFiles_AndTextsOnceItIsUpdated()
    {
        var (rig, mac) = await StartAsync(macChat: false); await using var _ = rig;
        rig.Office.Chat.SendText(mac.Id, "hello", [mac.Peer]);
        await rig.Office.Chat.SendFilesAsync(mac.Id, [rig.Office.Write("a.txt", "a")], [mac.Peer]);
        await Until(() => mac.Has("Received/a.txt") && StateOf(rig.Office, mac.Id, 1) == ChatState.Delivered, "the file");
        Assert.False(rig.Hub.Peers()[0].Chat);
        Assert.Equal(ChatState.Waiting, StateOf(rig.Office, mac.Id));
        // The update: the same disk, now with a chat.
        await mac.RestartAsync(); using var chat = new ChatEngine(mac.Engine);
        await using var link = rig.LinkFor(mac, chat); link.Start();
        await Until(() => chat.Messages(rig.Office.Id).Count == 2, "what waited to arrive");
        Assert.Equal(["hello", "a.txt"], chat.Messages(rig.Office.Id).Select(m => m.Text ?? m.FileName));
        Assert.Equal(ChatState.Delivered, chat.Messages(rig.Office.Id)[1].State); // It arrived before the update.
    }

    [Fact]
    public async Task PollWithoutChat_AsAnOlderWorkOpsWritesIt_IsAnsweredWithoutChat()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var old = rig.Pair("Old", connect: false); using var http = rig.Http(old);
        rig.Office.Chat.SendText(old.Id, "secret", [old.Peer]);
        using var answer = await http.PostAsync("poll", JsonContent.Create(new { since = 0, waitSeconds = 0, shelf = Array.Empty<object>() }));
        var text = await answer.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode); Assert.DoesNotContain("secret", text);
        // What an older WorkOps sends back, read by this one.
        Assert.Null(JsonSerializer.Deserialize<FileSnapshot>("""{"revision":1,"you":"a","host":{"id":"b","name":"c","platform":"d","online":true},"others":[],"offers":[],"shelf":[],"wanted":[],"folder":null}""", FileRoutes.Json)!.Chat);
    }

    // ---- Who may do what --------------------------------------------------------------------------------

    [Fact]
    public async Task ChatRoutes_GoByTheKey_NotByWhatIsWritten()
    {
        var (rig, mac, laptop) = await ThreeAsync(laptopOn: false); await using var _ = rig;
        mac.Chat.SendText(laptop.Id, "for the laptop", [laptop.Peer]);
        await Until(() => StateOf(mac, laptop.Id) == ChatState.PassedOn, "the office PC to have it");
        var id = mac.With(laptop.Id)[0].To[0].PostId; using var asMac = rig.Http(mac);
        // The Mac can't take the laptop's message off the list, or write in the laptop's name.
        (await asMac.PostAsJsonAsync("chat/taken", new { posts = new[] { id }, receipts = Array.Empty<object>() })).EnsureSuccessStatusCode();
        (await asMac.PostAsJsonAsync("chat/send", new { id = PartialFiles.NewId(), toId = rig.Office.Id, kind = "text", sentUtc = DateTime.UtcNow, text = "hi", fromId = laptop.Id, fromName = "Laptop" })).EnsureSuccessStatusCode();
        Assert.Equal("Mac", rig.Office.With(mac.Id)[0].FromName); Assert.Empty(rig.Office.With(laptop.Id));
        rig.Connect(laptop);
        await Until(() => laptop.Texts(mac.Id).Length == 1, "the laptop to still get it");
        using var stranger = rig.Http(new FileShareRig.Computer("Stranger", Path.Combine(rig.Office.Disk, "s")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.PostAsJsonAsync("chat/send", new { })).StatusCode);
    }

    [Theory]
    [InlineData("""{"id":"x","toId":"OFFICE","kind":"text","text":"a"}""")]
    [InlineData("""{"id":"ID","toId":"OFFICE","kind":"text","text":"  "}""")]
    [InlineData("""{"id":"ID","toId":"OFFICE","kind":"file","key":"../x","name":"a"}""")]
    [InlineData("""{"id":"ID","toId":"OFFICE","kind":"file","key":"ID","name":"a","count":0}""")]
    [InlineData("""{"id":"ID","toId":"OFFICE","kind":"stopped"}""")]
    [InlineData("""{"id":"ID","kind":"text","text":"a"}""")]
    [InlineData("""{"id":"ID","toId":"OFFICE","text":"a"}""")]
    [InlineData("null")]
    public async Task Send_Nonsense_IsRefused(string body)
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig; using var http = rig.Http(mac);
        using var answer = await http.PostAsync("chat/send", new StringContent(body.Replace("ID", PartialFiles.NewId()).Replace("OFFICE", rig.Office.Id), System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Empty(rig.Office.Chat.Contacts([]));
    }

    [Fact]
    public void Check_CleansWhatArrives()
    {
        ChatPost Post(string kind, string? text = null, string? name = null, string? key = null, DateTime? sent = null) =>
            ChatEngine.Check(new(PartialFiles.NewId(), "to", kind, sent ?? DateTime.UtcNow, Text: text, Name: name, Key: key, FromId: "from"));
        Assert.Equal("rm x\n\ty", Post("text", "\n\u001b\u0007rm\0 x\r\n\ty\n\n").Text);
        Assert.Equal("_.._a.exe", Post("file", name: "/../a.exe", key: PartialFiles.NewId()).Name);
        Assert.Equal(ChatText.TooNew, Post("hologram").Text);
        Assert.True(Post("text", "a", sent: DateTime.UtcNow.AddYears(3)).SentUtc < DateTime.UtcNow.AddMinutes(1));
        Assert.Throws<ArgumentException>(() => Post("text", new string('a', ChatEngine.MaxText + 1)));
    }

    // ---- Only on this computer ---------------------------------------------------------------------------

    [Fact]
    public async Task DeleteConversation_IsOnlyHere_AndLeavesNoText()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        mac.Chat.SendText(rig.Office.Id, "swordfish", [rig.Office.Peer]);
        await Until(() => StateOf(mac, rig.Office.Id) == ChatState.Delivered, "it to arrive");
        await rig.StopAsync();
        mac.Chat.SendText(rig.Office.Id, "pineapple", [rig.Office.Peer]); // Waits, and then never goes.
        await mac.Chat.SendFilesAsync(rig.Office.Id, [mac.Write("a.txt", "a")], [rig.Office.Peer]);
        mac.Chat.DeleteConversation(rig.Office.Id);
        Assert.Empty(mac.Chat.Contacts([]));
        await rig.StartAsync(); await Until(() => mac.Link!.State == FileLinkState.Online, "the Mac to be back"); await Task.Delay(500);
        Assert.Equal(["swordfish"], rig.Office.Texts(mac.Id)); Assert.False(rig.Office.Has("Received/a.txt"));
        foreach (var file in Directory.GetFiles(Path.Combine(mac.Disk, "data"), "chat.db*"))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var copy = new MemoryStream(); stream.CopyTo(copy);
            var text = System.Text.Encoding.UTF8.GetString(copy.ToArray());
            Assert.DoesNotContain("swordfish", text); Assert.DoesNotContain("pineapple", text);
        }
    }

    [Fact]
    public async Task Stop_AWaitingText_IsNotSent()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        await rig.StopAsync();
        var sent = mac.Chat.SendText(rig.Office.Id, "oops", [rig.Office.Peer]);
        mac.Chat.Stop(sent.Id);
        Assert.Equal(ChatState.Stopped, StateOf(mac, rig.Office.Id));
        await rig.StartAsync(); await Until(() => mac.Link!.State == FileLinkState.Online, "the Mac to be back"); await Task.Delay(300);
        Assert.Empty(rig.Office.With(mac.Id));
    }

    [Fact]
    public async Task RemovedComputer_MessagesFail_AndTheHistoryStays()
    {
        var (rig, mac, laptop) = await ThreeAsync(laptopOn: false); await using var _ = rig;
        mac.Chat.SendText(laptop.Id, "anyone?", [laptop.Peer]);
        await Until(() => StateOf(mac, laptop.Id) == ChatState.PassedOn, "the office PC to have it");
        rig.Remove(laptop);
        await Until(() => StateOf(mac, laptop.Id) == ChatState.Failed, "the Mac to hear it won't arrive");
        var contact = mac.Chat.Contacts([rig.Office.Peer]).Single(c => c.Id == laptop.Id);
        Assert.Equal(("Laptop", false), (contact.Name, contact.CanSend));
        rig.Office.Chat.SendText("gone", "x", [new("gone", "Old PC", "", false)]); rig.Office.Chat.ForgetPeers(_ => false);
        Assert.Contains("no longer paired", rig.Office.With("gone")[0].To[0].Error);
    }

    [Fact]
    public void Rename_IsUsedEverywhere_AndCanBeUndone()
    {
        var folder = Path.Combine(Path.GetTempPath(), "workops-chat-" + Guid.NewGuid().ToString("N"));
        using var files = new FileEngine(new(folder, Path.Combine(folder, "in"), Path.Combine(folder, "shared"))); using var chat = new ChatEngine(files);
        FilePeer pc = new("pc", "DESKTOP-8F3K2", "win-x64", true);
        chat.Rename("pc", " Office\n"); Assert.Equal("Office", chat.Contacts([pc]).Single().Name);
        chat.Receive(new(PartialFiles.NewId(), "me", "text", DateTime.UtcNow, Text: "hi", FromId: "pc", FromName: "DESKTOP-8F3K2"));
        Assert.Equal("Office", chat.Lines("pc", new([pc], null, null, chat.GivenNames(), chat.IsBlocked))[0].Who);
        chat.Rename("pc", ""); Assert.Equal("DESKTOP-8F3K2", chat.Contacts([pc]).Single().Name);
        Assert.Throws<ArgumentException>(() => chat.Rename("pc", new string('a', 81)));
    }

    [Fact]
    public void DamagedHistory_IsPutAside_AndTheChatStarts()
    {
        var folder = Path.Combine(Path.GetTempPath(), "workops-chat-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "chat.db"), new string('x', 9000));
        using var files = new FileEngine(new(folder, Path.Combine(folder, "in"), Path.Combine(folder, "shared"))); using var chat = new ChatEngine(files);
        Assert.Empty(chat.Contacts([])); Assert.Single(Directory.GetFiles(folder, "chat.db.damaged-*"));
    }

    [Theory]
    [InlineData("a.pdf", true)] [InlineData("A.PNG", true)] [InlineData("a.exe", false)] [InlineData("a.pdf.lnk", false)] [InlineData("a.command", false)]
    [InlineData("a.html", false)] [InlineData("a.docm", false)] [InlineData("a", false)] [InlineData(null, false)]
    public void CanOpen_OnlyFilesThatCannotRun(string? name, bool can) => Assert.Equal(can, ChatText.CanOpen(name));
}
