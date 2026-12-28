using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.PeerSync;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.PeerSync;

public sealed class PeerPairingCodeTests
{
    private static readonly string Pin = new('A', 64);

    [Fact]
    public void Code_SameInputsGiveSameSixDigits_AnyChangeGivesAnother()
    {
        string join = PeerPairingCode.NewNonce(), host = PeerPairingCode.NewNonce();
        var code = PeerPairingCode.Compute(Pin, join, host);
        Assert.Matches("^[0-9]{6}$", code);
        Assert.Equal(code, PeerPairingCode.Compute(Pin.ToLowerInvariant(), join.ToLowerInvariant(), host));
        // Another certificate (someone in the middle) changes the code. Two misses in a row: one in 10^12.
        Assert.True(code != PeerPairingCode.Compute(new('B', 64), join, host) || code != PeerPairingCode.Compute(new('C', 64), join, host));
    }

    [Fact]
    public void Commitment_OnlyMatchesItsOwnNonce()
    {
        var nonce = PeerPairingCode.NewNonce();
        Assert.True(PeerPairingCode.Matches(PeerPairingCode.Commit(nonce), nonce));
        Assert.False(PeerPairingCode.Matches(PeerPairingCode.Commit(nonce), PeerPairingCode.NewNonce()));
        Assert.False(PeerPairingCode.Matches("short", nonce));
        Assert.False(PeerPairingCode.Matches(PeerPairingCode.Commit(nonce), "not hex"));
        Assert.False(PeerPairingCode.IsNonce(null));
    }

    [Theory]
    [InlineData("123456", "123 456")]
    [InlineData("12", "12")]
    public void Display_GroupsDigits(string code, string shown) => Assert.Equal(shown, PeerPairingCode.Display(code));
}

public sealed class PeerPairingDeskTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private readonly Clock _clock = new();
    private readonly PeerPairingDesk _desk;
    private readonly string _nonce = PeerPairingCode.NewNonce();
    private static readonly string Pin = new('A', 64);
    public PeerPairingDeskTests() => _desk = new(_clock);
    private (string Id, string HostNonce)? Start(string address = "192.168.1.9") =>
        _desk.Start("device", "My Mac", "osx-arm64", PeerPairingCode.Commit(_nonce), address);

    [Fact]
    public void Request_ShowsOnlyAfterReveal_WithTheSameCodeAsTheOtherDevice()
    {
        var (id, hostNonce) = Start()!.Value;
        Assert.Null(_desk.Current);
        Assert.True(_desk.Reveal(id, _nonce, Pin));
        Assert.Equal(PeerPairingCode.Compute(Pin, _nonce, hostNonce), _desk.Current!.Code);
        Assert.Equal("My Mac", _desk.Current.DeviceName);
        Assert.False(_desk.Reveal(id, _nonce, Pin)); // Once only.
        Assert.Equal((PeerPairingState.Waiting, null), _desk.Poll(id));
    }

    [Fact]
    public void Approve_HandsTheKeyOutOnce()
    {
        var id = Start()!.Value.Id; _desk.Reveal(id, _nonce, Pin);
        Assert.True(_desk.Approve(id, "key"));
        Assert.Null(_desk.Current);
        Assert.False(_desk.Deny(id));
        Assert.Equal((PeerPairingState.Approved, "key"), _desk.Poll(id));
        Assert.Equal((PeerPairingState.Unknown, null), _desk.Poll(id));
    }

    [Fact]
    public void Approve_BeforeTheCodeIsKnown_IsRefused()
    {
        var id = Start()!.Value.Id;
        Assert.False(_desk.Approve(id, "key"));
        Assert.Equal(PeerPairingState.Waiting, _desk.Poll(id).State);
    }

    [Fact]
    public void WrongNonce_DropsTheRequest()
    {
        var id = Start()!.Value.Id;
        Assert.False(_desk.Reveal(id, PeerPairingCode.NewNonce(), Pin));
        Assert.False(_desk.Reveal(id, _nonce, Pin));
    }

    [Fact]
    public void Deny_MakesThatDeviceWaitBeforeAskingAgain()
    {
        var id = Start()!.Value.Id; _desk.Reveal(id, _nonce, Pin);
        Assert.True(_desk.Deny(id));
        Assert.Equal(PeerPairingState.Denied, _desk.Poll(id).State);
        Assert.Null(Start());
        Assert.NotNull(Start("192.168.1.10"));
        _desk.Clear();
        _clock.Now += PeerPairingDesk.RefusedPause;
        Assert.NotNull(Start());
    }

    [Fact]
    public void SecondDevice_WaitsUntilTheFirstIsAnsweredOrExpires()
    {
        var id = Start()!.Value.Id; _desk.Reveal(id, _nonce, Pin);
        Assert.Null(Start("192.168.1.10"));
        Assert.NotNull(Start()); // The same device may start over.
        _clock.Now += PeerPairingDesk.RevealTimeout;
        Assert.NotNull(Start("192.168.1.10"));
    }

    [Fact]
    public void Unanswered_Expires_AndCancelRemoves()
    {
        var id = Start()!.Value.Id; _desk.Reveal(id, _nonce, Pin);
        _clock.Now += PeerPairingDesk.AnswerTimeout;
        Assert.Null(_desk.Current);
        Assert.False(_desk.Approve(id, "key"));
        id = Start()!.Value.Id; _desk.Reveal(id, _nonce, Pin);
        var changed = 0; _desk.Changed += () => changed++;
        _desk.Cancel("someone else"); Assert.NotNull(_desk.Current);
        _desk.Cancel(id); Assert.Null(_desk.Current); Assert.Equal(1, changed);
    }

    [Fact]
    public void Start_RejectsMalformedInput()
    {
        Assert.Throws<ArgumentException>(() => _desk.Start("", "n", "p", PeerPairingCode.NewNonce(), "a"));
        Assert.Throws<ArgumentException>(() => _desk.Start("d", "line\nbreak", "p", PeerPairingCode.NewNonce(), "a"));
        Assert.Throws<ArgumentException>(() => _desk.Start("d", "n", "p", "short", "a"));
    }
}

/// <summary>Two complete installs on loopback: test, pair by code, sync on demand, unpair.</summary>
public sealed class PeerCodePairingIntegrationTests
{
    [Fact]
    public async Task PairByCode_BothSharing_JoinsStopsSharingAndMergesBothLibraries()
    {
        await using var pc = await Device.Create("PC"); await using var mac = await Device.Create("Mac");
        await pc.Add(new Link { Name = "from pc", Url = "https://pc.example" });
        await mac.Add(new Link { Name = "from mac", Url = "https://mac.example" });
        await pc.Share(); await mac.Share(); // The situation that used to leave the pair button switched off.

        var test = await mac.Client.FinishTestAsync(new(await pc.Peer(), ""), await mac.Manager.GetInfoAsync(), default);
        Assert.True(test.Ok); Assert.Contains("Next: pair", test.Message);
        await Pair(mac, pc);
        Assert.True(mac.Client.IsPaired);
        Assert.False((await mac.Manager.GetInfoAsync()).Running);
        Assert.Equal("PC", mac.Client.PairedName);
        Assert.Equal("Mac", Assert.Single(await pc.Manager.GetDevicesAsync()).Name);

        var received = 0; pc.Manager.ChangesReceived += () => received++;
        var result = await mac.Client.SyncNowAsync();
        Assert.True(result.Success, string.Join("\n", result.Errors)); Assert.Equal(0, result.ConflictCount);
        Assert.Equal(["from mac", "from pc"], await pc.Names()); Assert.Equal(["from mac", "from pc"], await mac.Names());
        Assert.True(received > 0); Assert.NotNull(mac.Client.LastSync); Assert.StartsWith("Up to date", mac.Client.Status);
        Assert.Equal("Up to date: nothing new to copy", PeerSyncClient.Describe(await mac.Client.SyncNowAsync()));
        Assert.True((await mac.Client.FinishTestAsync(new(await pc.Peer(), ""), await mac.Manager.GetInfoAsync(), default)).Ok);

        // A restart keeps the pairing and the last sync time.
        await mac.Client.LoadAsync(); Assert.Equal("PC", mac.Client.PairedName); Assert.NotNull(mac.Client.LastSync);
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(pc.Folder, "Backups"))); Assert.NotEmpty(Directory.GetFiles(Path.Combine(mac.Folder, "Backups")));
    }

    [Fact]
    public async Task Pair_LeftoversOfAnOldServerAndUntrackedItems_StillMerge()
    {
        await using var host = await Device.Create("Host"); await using var pc = await Device.Create("PC");
        await host.Share();
        var old = await pc.Add(new Link { Name = "synced with old server" });
        var untracked = await pc.Add(new Link { Name = "older than tracking" });
        await pc.Db(async db =>
        {
            var entry = await db.SyncTrackingEntries.SingleAsync(e => e.EntityType == "link" && e.LocalId == old);
            entry.ServerId = 999; entry.ServerSyncVersion = 7; entry.Status = SyncStatus.Synced;
            db.Remove(await db.SyncTrackingEntries.SingleAsync(e => e.EntityType == "link" && e.LocalId == untracked));
            await db.SaveChangesAsync();
        });
        await Pair(pc, host);
        var result = await pc.Client.SyncNowAsync();
        Assert.True(result.Success, string.Join("\n", result.Errors));
        Assert.Equal(["older than tracking", "synced with old server"], await host.Names());
    }

    [Fact]
    public async Task Sync_ManyItemsWithChildrenBeforeTheirFolder_AllArriveInSeveralBatches()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Share();
        await mac.Db(async db =>
        {
            var children = Enumerable.Range(0, 450).Select(i => new Link { Name = $"child {i:D3}" }).ToList();
            db.Links.AddRange(children); await db.SaveChangesAsync();
            var folder = new Link { Name = "folder", Type = LinkType.Folder }; db.Links.Add(folder); await db.SaveChangesAsync();
            foreach (var child in children) child.ParentId = folder.Id; // Moved in later: every child has a lower id.
            await db.SaveChangesAsync();
        });
        await Pair(mac, host);
        var result = await mac.Client.SyncNowAsync();
        Assert.True(result.Success, result.Error);
        await host.Db(async db =>
        {
            var folder = await db.Links.SingleAsync(l => l.Name == "folder");
            Assert.Equal(450, await db.Links.CountAsync(l => l.ParentId == folder.Id));
        });
    }

    [Fact]
    public async Task Sync_SettingsStayOnEachDevice_AndSharedTagNamesAreNotConflicts()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Share();
        await host.Setting("Theme", "Dark"); await mac.Setting("Theme", "Light"); await mac.Setting("Terminal.CmdPath", "/bin/zsh");
        await host.Db(async db => { db.Tags.Add(new Tag { Name = "Work", Color = "#111111" }); await db.SaveChangesAsync(); });
        await mac.Db(async db => { db.Tags.Add(new Tag { Name = "Work", Color = "#222222" }); await db.SaveChangesAsync(); });
        await Pair(mac, host);
        var result = await mac.Client.SyncNowAsync();
        Assert.True(result.Success, result.Error); Assert.Equal(0, result.ConflictCount);
        Assert.Equal("Dark", await host.Setting("Theme")); Assert.Equal("Light", await mac.Setting("Theme"));
        await host.Db(async db => { Assert.Single(await db.Tags.Where(t => t.Name == "Work").ToListAsync()); Assert.False(await db.AppSettings.AnyAsync(s => s.Value == "/bin/zsh")); });
    }

    [Fact]
    public async Task FirstSync_SameFoldersAndBookmarksAreLinked_NotDoubled()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Share();
        foreach (var device in new[] { mac, host })
        {
            var folder = await device.Add(new Link { Name = "Bookmarks", Type = LinkType.Folder });
            await device.Add(new Link { Name = "News", Url = "https://news.example", ParentId = folder });
            await device.Add(new Link { Name = "Plan", Type = LinkType.Notes, Notes = "same title, text from " + (device == mac ? "mac" : "pc") });
        }
        await mac.Add(new Link { Name = "News", Url = "https://news.example" }); // Same bookmark, another place: kept.
        await mac.Add(new Link { Name = "Twice" }); await mac.Add(new Link { Name = "Twice" }); await host.Add(new Link { Name = "Twice" });
        await Pair(mac, host);
        var result = await mac.Client.SyncNowAsync();
        Assert.True(result.Success, result.Error); Assert.Equal(0, result.ConflictCount);
        string[] expected = ["Bookmarks", "News", "News", "Plan", "Plan", "Twice", "Twice"];
        Assert.Equal(expected, await host.Names()); Assert.Equal(expected, await mac.Names());
        // After the first sync a deliberate copy stays a copy.
        await mac.Add(new Link { Name = "Bookmarks", Type = LinkType.Folder });
        Assert.True((await mac.Client.SyncNowAsync()).Success);
        Assert.Equal(2, (await host.Names()).Count(n => n == "Bookmarks"));
    }

    [Theory] [InlineData(true)] [InlineData(false)]
    public async Task Flow_NeedsBothAllowAndMatchingCodes_InEitherOrder(bool allowFirst)
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Share();
        var match = new TaskCompletionSource(); string? code = null; var said = new List<string>();
        var asked = new TaskCompletionSource(); host.Manager.Pairing.Changed += () => { if (host.Manager.Pairing.Current != null) asked.TrySetResult(); };
        var flow = PeerPairingFlow.RunAsync(mac.Manager, mac.Client, await host.Peer(), c => code = c, s => { lock (said) said.Add(s); }, match.Task, default);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));
        if (!allowFirst) { match.SetResult(); await Task.Delay(1500); }
        else { Assert.True(await host.Manager.AllowAsync(host.Manager.Pairing.Current!)); await Task.Delay(1500); }
        Assert.False(mac.Client.IsPaired); // One side alone is never enough.
        if (allowFirst) match.SetResult(); else Assert.True(await host.Manager.AllowAsync(host.Manager.Pairing.Current!));
        await flow.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(mac.Client.IsPaired); Assert.Matches("^[0-9]{3} [0-9]{3}$", code!);
        Assert.Contains(said, s => s.Contains(allowFirst ? "allowed it" : "Waiting for Allow"));
    }

    [Fact]
    public async Task Page_TestPairSync_ThenRemovedByTheHost()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Add(new Link { Name = "From host", Type = LinkType.WebUrl, Url = "https://a.example" }); await mac.Add(new Link { Name = "From mac", Type = LinkType.WebUrl, Url = "https://b.example" });
        using var there = new LanSyncModel(host.Manager, host.Client); using var here = new LanSyncModel(mac.Manager, mac.Client);
        await there.LoadAsync(); await here.LoadAsync();
        Assert.Equal("Not set up yet", here.Headline); Assert.False(here.CanPair); Assert.False(here.CanSync); Assert.Equal(LanSyncText.PairFirst, here.SyncText);
        await there.SetSharingAsync(true, "99", "Host"); Assert.StartsWith("Not changed: Choose a port", there.ShareStatus); Assert.False(there.Info.Enabled);
        await there.SetSharingAsync(true, "x", "Host"); Assert.StartsWith("Not changed", there.ShareStatus);
        await host.Share(); await there.RefreshAsync(); Assert.StartsWith("This device is ready", there.PairHint);
        Assert.True(there.Healthy); Assert.Equal(LanSyncText.HostSync, there.SyncText); Assert.False(there.CanSync);

        await here.TestAsync("not an address"); Assert.False(here.TestOk); Assert.False(here.CanPair);
        var url = (await host.Peer()).BaseUrl; Reach(here, mac, host);
        await here.TestAsync(url); Assert.True(here.TestOk, here.TestStatus); Assert.True(here.CanPair);
        Assert.Equal("Pair with Host", here.PairLabel); Assert.Contains("Allow on Host", here.PairHint);
        here.ForgetTest(); Assert.False(here.CanPair); Assert.Equal("", here.TestStatus);
        await here.PairAsync(); Assert.False(here.IsPaired); // Nothing tested: nothing happens.
        await here.TestAsync(url);

        host.Manager.Pairing.Changed += async () => { if (host.Manager.Pairing.Current is { } ask) await host.Manager.AllowAsync(ask); };
        here.Changed += () => { if (here.CanConfirmCode) here.ConfirmCode(); };
        await here.PairAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.True(here.IsPaired, here.PairStatus); Assert.Null(here.Code); Assert.True(here.Idle); Assert.False(here.CanShare); Assert.Equal("", here.PairHint);
        Assert.Equal("Paired with Host", here.Headline); Assert.Equal("Not synced yet", here.LastSyncText); Assert.False(here.CanPair);
        await there.RefreshAsync(); Assert.Equal("Mac", Assert.Single(there.Devices).Name); Assert.Contains("Nothing to do here", there.PairHint); Assert.EndsWith("not synced yet", LanSyncModel.Describe(there.Devices[0]));

        await here.SyncAsync();
        Assert.StartsWith("Up to date", here.SyncText); Assert.StartsWith("Last sync", here.LastSyncText); Assert.Equal(2, here.Counts!.Items); Assert.False(here.CanReview);
        for (var i = 0; i < 100 && there.Devices[0].LastSyncUtc == null; i++) await Task.Delay(50); // The host notes it by itself.
        Assert.Equal("Mac (Windows PC) · last sync just now", LanSyncModel.Describe(there.Devices[0] with { Platform = "win-x64" }));
        Assert.Contains("just now", here.LastSyncText);
        var now = DateTime.UtcNow;
        Assert.Null(await mac.Client.TakeReminderAsync(now));
        Assert.Contains("Last sync with Host was 4 days ago", await mac.Client.TakeReminderAsync(now.AddDays(4).AddMinutes(1)));
        Assert.Null(await mac.Client.TakeReminderAsync(now.AddDays(4).AddHours(1))); // Once a day.
        Assert.NotNull(await mac.Client.TakeReminderAsync(now.AddDays(5).AddHours(1)));
        Assert.Null(await host.Client.TakeReminderAsync(now.AddDays(9)));
        await there.RemoveDeviceAsync(there.Devices[0]); Assert.Empty(there.Devices); Assert.Contains("no longer sync", there.PairStatus);
        await here.SyncAsync(); Assert.StartsWith("Sync failed", here.SyncText);
        await here.TestAsync(url); Assert.False(here.TestOk); Assert.Contains("no longer knows this device", here.TestStatus);
        await here.UnpairAsync(); Assert.False(here.IsPaired); Assert.True(here.CanShare); Assert.Equal(["From host", "From mac"], await mac.Names());
    }

    private static void Reach(LanSyncModel page, Device from, Device to) => page.Tester = async (_, ct) =>
        await from.Client.FinishTestAsync(new PeerAddressCheck(await to.Peer(), "found"), await from.Manager.GetInfoAsync(), ct);

    [Fact]
    public async Task Page_BothSharing_SaysThisOneStops_AndLeavingCancelsPairing()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Share(); await mac.Share();
        var here = new LanSyncModel(mac.Manager, mac.Client); await here.LoadAsync(); Reach(here, mac, host);
        await here.TestAsync((await host.Peer()).BaseUrl);
        Assert.Contains("stops sharing", here.PairHint); Assert.True(here.CanPair);
        var pairing = here.PairAsync();
        for (var i = 0; i < 100 && here.Code == null; i++) await Task.Delay(50);
        Assert.NotNull(here.Code); Assert.True(here.CanCancel);
        here.Dispose(); await pairing.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Null(host.Manager.Pairing.Current); Assert.False(mac.Client.IsPaired); Assert.True((await mac.Manager.GetInfoAsync()).Running);
        await here.TestAsync("192.168.1.2"); Assert.Equal(LanSyncJob.None, here.Job); // Closed pages do nothing.
    }

    [Fact]
    public async Task Flow_Cancelled_RemovesTheQuestionAndPairsNothing()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Share(); using var stop = new CancellationTokenSource();
        var peer = await host.Peer();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PeerPairingFlow.RunAsync(mac.Manager, mac.Client, peer,
            _ => stop.Cancel(), _ => { }, new TaskCompletionSource().Task, stop.Token));
        Assert.Null(host.Manager.Pairing.Current); Assert.False(mac.Client.IsPaired);
        Assert.Contains("Nothing was changed", PeerPairingFlow.Explain(error, peer));
        Assert.Equal("disk full", PeerPairingFlow.Explain(new IOException("disk full"), peer));
    }

    [Theory]
    [InlineData(0.5, "just now")] [InlineData(1, "1 minute ago")] [InlineData(59, "59 minutes ago")] [InlineData(60, "1 hour ago")]
    [InlineData(1439, "23 hours ago")] [InlineData(1440, "1 day ago")] [InlineData(4400, "3 days ago")] [InlineData(-5, "just now")]
    public void Text_Ago(double minutes, string expected) =>
        Assert.Equal(expected, LanSyncText.Ago(DateTime.UnixEpoch, DateTime.UnixEpoch.AddMinutes(minutes)));

    [Fact]
    public void Text_HeadlineAndHints()
    {
        PeerHostInfo Info(bool on, bool running, string? error = null) => new(on, running, 1, "PC", "id", "", error);
        Assert.Equal("Paired with Mac", LanSyncText.Headline(true, "Mac", Info(false, false), 0));
        Assert.Equal("Paired with another device", LanSyncText.Headline(true, null, Info(false, false), 0));
        Assert.Contains("No device", LanSyncText.Headline(false, null, Info(true, true), 0));
        Assert.Contains("1 paired device", LanSyncText.Headline(false, null, Info(true, true), 1));
        Assert.Contains("2 paired devices", LanSyncText.Headline(false, null, Info(true, true), 2));
        Assert.EndsWith("port in use", LanSyncText.Headline(false, null, Info(true, false, "port in use"), 0));
        Assert.EndsWith("could not start", LanSyncText.Headline(false, null, Info(true, false), 0));
        Assert.Equal("Not set up yet", LanSyncText.Headline(false, null, Info(false, false), 0));
        Assert.Equal("Pair", LanSyncText.PairButton(null)); Assert.Equal("Pair with Mac", LanSyncText.PairButton("Mac"));
        Assert.Equal("", LanSyncText.PairHint(true, true, "Mac")); Assert.Contains("Allow on Mac", LanSyncText.PairHint(false, true, "Mac"));
        Assert.Contains("test the connection", LanSyncText.PairHint(false, false, null));
    }

    [Fact]
    public async Task Refused_NothingIsPaired()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Share();
        using var attempt = await mac.Manager.AskToPairAsync(await host.Peer());
        Assert.True(host.Manager.Refuse(host.Manager.Pairing.Current!));
        var error = await Assert.ThrowsAsync<PeerPairingStoppedException>(() => attempt.WaitForApprovalAsync());
        Assert.Contains("didn't allow", error.Message);
        Assert.False(mac.Client.IsPaired); Assert.Empty(await host.Manager.GetDevicesAsync());
        error = await Assert.ThrowsAsync<PeerPairingStoppedException>(async () => await mac.Manager.AskToPairAsync(await host.Peer()));
        Assert.Contains("Wait 30 seconds", error.Message);
    }

    [Fact]
    public async Task Cancelled_TakesTheQuestionAway_AndALateAllowTrustsNobody()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Share();
        using var attempt = await mac.Manager.AskToPairAsync(await host.Peer());
        var question = host.Manager.Pairing.Current!;
        await attempt.CancelAsync();
        Assert.Null(host.Manager.Pairing.Current);
        Assert.False(await host.Manager.AllowAsync(question));
        Assert.Empty(await host.Manager.GetDevicesAsync());
    }

    [Fact]
    public async Task RemovedDevice_CannotSync_OthersStillCan_AndPairingAgainKeepsHistory()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac"); await using var laptop = await Device.Create("Laptop");
        await host.Share();
        await Pair(mac, host); await Pair(laptop, host);
        await mac.Add(new Link { Name = "note" });
        Assert.True((await mac.Client.SyncNowAsync()).Success);
        await host.Manager.RemoveDeviceAsync((await host.Manager.GetDevicesAsync()).Single(d => d.Name == "Mac").Id);
        Assert.False((await mac.Client.SyncNowAsync()).Success);
        Assert.Contains("no longer knows", (await mac.Client.FinishTestAsync(new(await host.Peer(), ""), await mac.Manager.GetInfoAsync(), default)).Message);
        Assert.True((await laptop.Client.SyncNowAsync()).Success); Assert.Equal(["note"], await laptop.Names());
        await mac.Client.UnpairAsync();
        Assert.False(mac.Client.IsPaired); Assert.Equal(StorageMode.LocalOnly, mac.Config.CurrentMode);
        await Pair(mac, host);
        Assert.True((await mac.Client.SyncNowAsync()).Success);
        Assert.Equal(["note"], await host.Names()); Assert.Equal(["note"], await mac.Names()); // Not doubled.
    }

    [Fact]
    public async Task OtherDeviceGone_SyncSaysSo_AndPairingItselfIsRefused()
    {
        await using var host = await Device.Create("Host"); await using var mac = await Device.Create("Mac");
        await host.Share(); await Pair(mac, host);
        await Assert.ThrowsAsync<PeerPairingStoppedException>(async () => await mac.Manager.AskToPairAsync(await host.Peer()));
        await mac.Client.UnpairAsync();
        Assert.False((await mac.Client.FinishTestAsync(new(await mac.Peer("https://127.0.0.1:1"), ""), await mac.Manager.GetInfoAsync(), default)).Ok);
        var notPaired = await mac.Client.SyncNowAsync();
        Assert.False(notPaired.Success); Assert.Contains("Pair with a device first", mac.Client.Status);
    }

    [Fact]
    public async Task PairingRoutes_RejectBadInput_AndNeverGiveAKeyWithoutApproval()
    {
        await using var host = await Device.Create("Host");
        await host.Share();
        var peer = await host.Peer();
        using var http = new HttpClient(PeerCertificatePin.CreateHandler(peer.Hello.CertFingerprint)) { BaseAddress = new Uri(peer.BaseUrl) };
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("api/peer/pair/start", new { device_id = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync("api/peer/pair/start", new StringContent("nonsense"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync("api/peer/pair/start", new StringContent("\"" + new string('a', 9000) + "\""))).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await http.PostAsJsonAsync("api/peer/pair/reveal", new PeerPairStep("none", PeerPairingCode.NewNonce()))).StatusCode);
        var answer = await (await http.PostAsJsonAsync("api/peer/pair/result", new PeerPairStep("none"))).Content.ReadFromJsonAsync<PeerPairAnswer>();
        Assert.Equal("unknown", answer!.State); Assert.Null(answer.ApiKey);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsJsonAsync("api/peer/pairing", new { })).StatusCode);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, true, "Up to date: nothing new to copy")]
    [InlineData(2, 3, 0, 0, true, "Up to date: sent 2, received 3")]
    [InlineData(1, 0, 2, 0, true, "2 conflict(s) to review; sent 1, received 0")]
    [InlineData(1, 0, 0, 1, false, "Sync finished with problems: sent 1, received 0; 1 item(s) could not be copied: broken")]
    [InlineData(0, 0, 0, 0, false, "Sync failed: broken")]
    public void Describe_SaysWhatHappened(int sent, int received, int conflicts, int errors, bool ok, string text) =>
        Assert.Equal(text, PeerSyncClient.Describe(new() { Success = ok, PushedCount = sent, PulledCount = received,
            ConflictCount = conflicts, ErrorCount = errors, Error = ok ? null : "broken" }));

    [Theory]
    [InlineData("win-x64", "Windows PC")] [InlineData("osx-arm64", "Mac")] [InlineData("linux-x64", "linux-x64")]
    public void Platform_IsReadable(string rid, string text) => Assert.Equal(text, PeerSyncClient.Platform(rid));

    internal static async Task Pair(Device join, Device host)
    {
        using var attempt = await join.Manager.AskToPairAsync(await host.Peer());
        var question = host.Manager.Pairing.Current!;
        Assert.Equal(attempt.Code, question.Code); // What the two people compare.
        Assert.True(await host.Manager.AllowAsync(question));
        await join.Client.CompletePairingAsync(attempt, await attempt.WaitForApprovalAsync());
    }

    internal sealed class Device : IAsyncDisposable
    {
        private static int _nextPort = 48210;
        private readonly int _port = Interlocked.Increment(ref _nextPort);
        private readonly string _name;
        private ServiceProvider _services = null!;
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "workops-code-" + Guid.NewGuid().ToString("N"));
        public PeerSyncManager Manager => _services.GetRequiredService<PeerSyncManager>();
        public PeerSyncClient Client => _services.GetRequiredService<PeerSyncClient>();
        public MemoryConfig Config => (MemoryConfig)_services.GetRequiredService<IStorageConfiguration>();
        private Device(string name) => _name = name;

        /// <param name="create">How the app makes its database there; the default is a library without the seeded items.</param>
        public static async Task<Device> Create(string name, Func<WinWorkDbContext, Task>? create = null)
        {
            var device = new Device(name); Directory.CreateDirectory(device.Folder);
            var services = new ServiceCollection();
            services.AddDbContext<WinWorkDbContext>(o => o.UseSqlite("Data Source=" + Path.Combine(device.Folder, "library.db")));
            services.AddScoped<ISettingsRepository, SettingsRepository>();
            services.AddScoped<ISettingsService, SettingsService>();
            services.AddSingleton<IStorageConfiguration, MemoryConfig>();
            services.AddSingleton<ISecretStorage, MemorySecrets>();
            services.AddSingleton<PeerSyncStore>(); services.AddSingleton<PeerSyncHost>();
            services.AddSingleton<PeerSyncManager>(); services.AddSingleton<PeerDiscoveryService>(); services.AddSingleton<PeerSyncClient>();
            device._services = services.BuildServiceProvider();
            await device.Db(create ?? (async db =>
            {
                await db.Database.EnsureCreatedAsync();
                db.Tags.RemoveRange(db.Tags); db.HotNavs.RemoveRange(db.HotNavs); db.Links.RemoveRange(db.Links); await db.SaveChangesAsync(); // Seeded rows are not under test.
                await PeerSyncSchema.EnsureAsync(db);
            }));
            await device.Setting("PeerSync.InstanceName", name);
            return device;
        }
        public async Task Share() => await Manager.SetEnabledAsync(true, _port, _name);
        public async Task<DiscoveredPeer> Peer(string? url = null)
        {
            var info = await Manager.GetInfoAsync();
            return new(url ?? $"https://127.0.0.1:{_port}", new(info.InstanceName, info.InstanceId, "test", "win-x64", info.Fingerprint));
        }
        public async Task Db(Func<WinWorkDbContext, Task> action)
        { using var scope = _services.CreateScope(); await action(scope.ServiceProvider.GetRequiredService<WinWorkDbContext>()); }
        public async Task<int> Add(Link link) { await Db(async db => { db.Links.Add(link); await db.SaveChangesAsync(); }); return link.Id; }
        public async Task<string[]> Names() { string[] names = []; await Db(async db => names = await db.Links.Select(l => l.Name).OrderBy(n => n).ToArrayAsync()); return names; }
        public async Task<string?> Setting(string key, string? value = null)
        {
            using var scope = _services.CreateScope(); var settings = scope.ServiceProvider.GetRequiredService<ISettingsService>();
            if (value != null) await settings.SetSettingAsync(key, value);
            return await settings.GetSettingAsync(key);
        }
        public async ValueTask DisposeAsync()
        {
            await Manager.StopAsync(); await _services.DisposeAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(Folder, true); } catch (IOException) { }
        }
    }

    internal sealed class MemorySecrets : ISecretStorage
    {
        private readonly Dictionary<string, string> _values = [];
        public Task StoreAsync(string key, string secret) { _values[key] = secret; return Task.CompletedTask; }
        public Task<string?> RetrieveAsync(string key) => Task.FromResult(_values.GetValueOrDefault(key));
        public Task DeleteAsync(string key) { _values.Remove(key); return Task.CompletedTask; }
        public Task<bool> ExistsAsync(string key) => Task.FromResult(_values.ContainsKey(key));
        public Task<IReadOnlyList<CredentialMetadata>> ListAsync(string prefix) => throw new NotSupportedException();
    }

    internal sealed class MemoryConfig : IStorageConfiguration
    {
        public bool UsePeerSync { get; private set; }
        public string? PeerFingerprint { get; private set; }
        public string? PeerInstanceId { get; private set; }
        public StorageMode CurrentMode { get; private set; } = StorageMode.LocalOnly;
        public string? ApiBaseUrl { get; private set; }
        public string? ApiUsername => null; public string? ApiPassword => null;
        public string? ClientId { get; } = Guid.NewGuid().ToString("N");
        public bool AutoSyncEnabled => false; public int AutoSyncIntervalSeconds => 300;
        public Task SetPeerConfigAsync(string baseUrl, string fingerprint, string instanceId)
        { UsePeerSync = true; ApiBaseUrl = baseUrl; PeerFingerprint = fingerprint; PeerInstanceId = instanceId; CurrentMode = StorageMode.LocalWithSync; return Task.CompletedTask; }
        public Task ClearPeerConfigAsync() { UsePeerSync = false; ApiBaseUrl = PeerFingerprint = PeerInstanceId = null; CurrentMode = StorageMode.LocalOnly; return Task.CompletedTask; }
        public Task SetModeAsync(StorageMode mode) => Task.CompletedTask;
        public Task SetApiConfigAsync(string baseUrl, string username, string password) => Task.CompletedTask;
        public Task SetAutoSyncAsync(bool enabled, int intervalSeconds = 300) => Task.CompletedTask;
    }
}
