using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using WinWork.Core.FileSharing;
using static WinWork.Core.Tests.FileSharing.FileShareRig;

namespace WinWork.Core.Tests.FileSharing;

/// <summary>Sending to a device and the shelf, over real HTTPS between separate engines.</summary>
public sealed class FileTransferTests
{
    private static async Task<(FileShareRig Rig, FileShareRig.Computer Mac)> StartAsync()
    {
        var rig = new FileShareRig(); await rig.StartAsync();
        var mac = rig.Pair("Mac");
        await Until(() => mac.Link!.State == FileLinkState.Online, "the Mac to connect");
        return (rig, mac);
    }

    [Fact]
    public async Task Send_FromThePairedDevice_ArrivesWithItsNameTimeAndContent()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var content = RandomNumberGenerator.GetBytes(20 * 1024 * 1024 + 7); // More than two upload requests.
        var file = mac.Write("holiday plan.bin", content);
        await mac.Engine.SendAsync([file], rig.Office.Peer);
        await Until(() => mac.Engine.Jobs()[0].State == FileJobState.Done, "the send to finish");
        var arrived = Path.Combine(rig.Office.Receive, "holiday plan.bin");
        Assert.Equal(content, File.ReadAllBytes(arrived));
        Assert.Equal(File.GetLastWriteTimeUtc(file), File.GetLastWriteTimeUtc(arrived), TimeSpan.FromSeconds(1));
        Assert.Equal(FileJobState.Done, rig.Office.Engine.Jobs()[0].State);
        Assert.Equal(arrived, rig.Office.Engine.Jobs()[0].Path);
    }

    [Fact]
    public async Task Send_FromTheSharingDevice_ArrivesWithoutAnyoneAsking()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        FileArrival? told = null; mac.Engine.Arrived += a => told = a;
        await rig.Office.Engine.SendAsync([rig.Office.Write("a.txt", "from the office"), rig.Office.Write("empty.txt", "")], mac.Peer);
        await Until(() => rig.Office.Engine.Jobs().All(j => j.State == FileJobState.Done), "the send to finish");
        Assert.Equal("from the office", mac.Read("Received/a.txt"));
        Assert.Equal("", mac.Read("Received/empty.txt"));
        await Until(() => told != null, "one notification");
        Assert.Equal(("Office PC", 2), (told!.FromName, told.Paths.Count));
    }

    [Fact]
    public async Task Send_SameNameTwice_NeverOverwrites()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        rig.Office.Write("Received/a.txt", "was here first");
        await mac.Engine.SendAsync([mac.Write("a.txt", "new")], rig.Office.Peer);
        await Until(() => mac.Engine.Jobs()[0].State == FileJobState.Done, "the send to finish");
        Assert.Equal("was here first", rig.Office.Read("Received/a.txt"));
        Assert.Equal("new", rig.Office.Read("Received/a (2).txt"));
    }

    [Fact]
    public async Task Send_Folder_ArrivesAsOneFolderAndSkipsJunk()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        mac.Write("Trip/day 1/a.txt", "a"); mac.Write("Trip/b.txt", "b"); mac.Write("Trip/.DS_Store", "x");
        rig.Office.Write("Received/Trip/old.txt", "old");
        await mac.Engine.SendAsync([Path.Combine(mac.Disk, "Trip")], rig.Office.Peer);
        await Until(() => mac.Engine.Jobs().Count == 2 && mac.Engine.Jobs().All(j => j.State == FileJobState.Done), "the folder to arrive");
        Assert.Equal("a", rig.Office.Read("Received/Trip (2)/day 1/a.txt"));
        Assert.Equal("b", rig.Office.Read("Received/Trip (2)/b.txt"));
        Assert.False(rig.Office.Has("Received/Trip (2)/.DS_Store"));
        Assert.Single(Directory.GetFileSystemEntries(Path.Combine(rig.Office.Receive, "Trip")));
    }

    [Fact]
    public async Task Send_ToAnotherPairedDevice_IsPassedOnAndNotKept()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var laptop = rig.Pair("Laptop", connect: false); // Off for now.
        await Until(() => mac.Link!.Snapshot?.Others.Count == 1, "the Mac to hear about the laptop");
        await mac.Engine.SendAsync([mac.Write("a.txt", "hello laptop")], laptop.Peer);
        await Until(() => mac.Engine.Jobs()[0].State == FileJobState.Done, "the office PC to take it");
        Assert.False(Directory.Exists(rig.Office.Receive) && Directory.GetFiles(rig.Office.Receive).Length > 0);
        rig.Connect(laptop);
        await Until(() => laptop.Has("Received/a.txt"), "the laptop to get it");
        await Until(() => Directory.GetFiles(Path.Combine(rig.Office.Disk, "data", "passing-on"), "*.file").Length == 0, "the copy in between to go");
        Assert.Equal("Mac", laptop.Engine.Jobs()[0].PeerName);
    }

    [Fact]
    public async Task Send_ConnectionBreaksHalfway_ContinuesInsteadOfStartingOver()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var content = RandomNumberGenerator.GetBytes(30 * 1024 * 1024);
        var offsets = new List<string>(); var broke = false;
        rig.Broken = ctx =>
        {
            if (ctx.Request.Path != "/api/files/data") return false;
            lock (offsets) offsets.Add(ctx.Request.Query["offset"].ToString());
            if (offsets.Count != 3) return false;
            broke = true; return true;
        };
        await mac.Engine.SendAsync([mac.Write("big.bin", content)], rig.Office.Peer);
        await Until(() => mac.Engine.Jobs()[0].State == FileJobState.Done, "the send to finish after the break");
        Assert.True(broke);
        Assert.Equal(1, offsets.Count(o => o == "0"));
        Assert.Equal(content, File.ReadAllBytes(Path.Combine(rig.Office.Receive, "big.bin")));
    }

    [Fact]
    public async Task Send_OtherDeviceIsOff_WaitsAndGoesWhenItIsBack()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        await rig.StopAsync();
        await Until(() => mac.Link!.State == FileLinkState.Unreachable, "the Mac to notice");
        await mac.Engine.SendAsync([mac.Write("a.txt", "later")], rig.Office.Peer);
        await Task.Delay(300);
        Assert.Contains(mac.Engine.Jobs()[0].State, new[] { FileJobState.Waiting, FileJobState.Preparing });
        await rig.StartAsync();
        await Until(() => mac.Engine.Jobs()[0].State == FileJobState.Done, "it to go by itself");
        Assert.Equal("later", rig.Office.Read("Received/a.txt"));
    }

    [Fact]
    public async Task Receive_BreaksHalfwayAndWorkOpsRestarts_Continues()
    {
        await using var rig = new FileShareRig(); await rig.StartAsync();
        var mac = rig.Pair("Mac", connect: false);
        var content = RandomNumberGenerator.GetBytes(3 * 1024 * 1024);
        await rig.Office.Engine.SendAsync([rig.Office.Write("film.bin", content)], mac.Peer);
        await Until(() => rig.Office.Engine.Jobs()[0].State == FileJobState.Waiting, "it to be ready");
        // What an earlier run left: the first megabyte.
        var job = rig.Office.Engine.Jobs()[0];
        await mac.Engine.Partials.BeginAsync(job.Id, job.Size, job.Sha256!);
        await mac.Engine.Partials.AppendAsync(job.Id, 0, new MemoryStream(content, 0, 1024 * 1024));
        string? asked = null;
        rig.Broken = ctx => { if (ctx.Request.Path == "/api/files/content") asked ??= ctx.Request.Query["offset"].ToString(); return false; };
        rig.Connect(mac);
        await Until(() => mac.Has("Received/film.bin"), "the rest to arrive");
        Assert.Equal((1024 * 1024).ToString(), asked);
        Assert.Equal(content, File.ReadAllBytes(Path.Combine(mac.Receive, "film.bin")));
    }

    [Fact]
    public async Task Send_FileChangesBeforeItGoes_IsNotSentHalfOldHalfNew()
    {
        await using var rig = new FileShareRig(); await rig.StartAsync();
        var mac = rig.Pair("Mac", connect: false);
        var file = rig.Office.Write("a.txt", "one");
        await rig.Office.Engine.SendAsync([file], mac.Peer);
        await Until(() => rig.Office.Engine.Jobs()[0].State == FileJobState.Waiting, "it to be ready");
        File.WriteAllText(file, "two!");
        rig.Connect(mac);
        await Until(() => rig.Office.Engine.Jobs()[0].State == FileJobState.Failed, "it to fail");
        Assert.Contains("changed after you sent it", rig.Office.Engine.Jobs()[0].Error);
        Assert.False(mac.Has("Received/a.txt"));
        rig.Office.Engine.Retry(rig.Office.Engine.Jobs()[0].Id);
        await Until(() => mac.Has("Received/a.txt"), "the retry to arrive");
        Assert.Equal("two!", mac.Read("Received/a.txt"));
    }

    [Fact]
    public async Task Stop_BeforeItGoes_NeverArrives()
    {
        await using var rig = new FileShareRig(); await rig.StartAsync();
        var mac = rig.Pair("Mac", connect: false);
        await rig.Office.Engine.SendAsync([rig.Office.Write("a.txt", "no"), rig.Office.Write("b.txt", "yes")], mac.Peer);
        await Until(() => rig.Office.Engine.Jobs().All(j => j.State == FileJobState.Waiting), "both to be ready");
        rig.Office.Engine.Stop(rig.Office.Engine.Jobs().Single(j => j.Name == "a.txt").Id);
        rig.Connect(mac);
        await Until(() => mac.Has("Received/b.txt"), "the other one");
        Assert.False(mac.Has("Received/a.txt"));
    }

    [Fact]
    public async Task Stop_OnTheReceivingSide_TellsTheSender()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var started = new TaskCompletionSource();
        rig.Broken = ctx =>
        {
            if (ctx.Request.Path != "/api/files/data" || ctx.Request.Query["offset"] == "0") return false;
            started.TrySetResult(); Thread.Sleep(300); return false;
        };
        await mac.Engine.SendAsync([mac.Write("big.bin", RandomNumberGenerator.GetBytes(40 * 1024 * 1024))], rig.Office.Peer);
        await started.Task;
        rig.Office.Engine.Stop(rig.Office.Engine.Jobs()[0].Id);
        await Until(() => mac.Engine.Jobs()[0].State == FileJobState.Failed, "the Mac to hear about it");
        Assert.False(rig.Office.Has("Received/big.bin"));
        Assert.Empty(Directory.GetFiles(Path.Combine(rig.Office.Receive, ".workops", "arriving"), "*.half"));
    }

    [Fact]
    public async Task Receive_NoSpace_FailsOnTheSenderWithTheReason()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        mac.Engine.Partials.FreeSpace = __ => 0;
        await rig.Office.Engine.SendAsync([rig.Office.Write("a.txt", "x")], mac.Peer);
        await Until(() => rig.Office.Engine.Jobs()[0].State == FileJobState.Failed, "the office PC to hear about it");
        Assert.Equal("Mac couldn't save it: There isn't enough free disk space for this file.", rig.Office.Engine.Jobs()[0].Error);
    }

    [Fact]
    public async Task Upload_HostileName_StaysInTheReceiveFolder()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        using var http = rig.Http(mac);
        var bytes = "evil"u8.ToArray(); var hash = Convert.ToHexString(SHA256.HashData(bytes));
        foreach (var (name, saved) in new[] { ("../../../escaped.txt", "escaped.txt"), ("/etc/cron.d/x", "etc/cron.d/x"), ("..\\..\\run.bat", ".._.._run.bat") })
        {
            var id = PartialFiles.NewId();
            (await http.PostAsJsonAsync("begin", new FileOffer(id, name, 4, hash, DateTime.UtcNow, PartialFiles.NewId(), rig.Office.Id))).EnsureSuccessStatusCode();
            (await http.PostAsync($"data?id={id}&offset=0", new ByteArrayContent(bytes))).EnsureSuccessStatusCode();
            (await http.PostAsJsonAsync("finish", new FileId(id))).EnsureSuccessStatusCode();
            Assert.True(rig.Office.Has("Received/" + saved), saved);
        }
    }

    [Fact]
    public async Task Requests_AboutAnotherDevicesFile_AreRefused()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var laptop = rig.Pair("Laptop", connect: false);
        await rig.Office.Engine.SendAsync([rig.Office.Write("private.txt", "for the laptop only")], laptop.Peer);
        await Until(() => rig.Office.Engine.Jobs()[0].State == FileJobState.Waiting, "it to be ready");
        var id = rig.Office.Engine.Jobs()[0].Id;
        using var http = rig.Http(mac);
        Assert.Equal(HttpStatusCode.Gone, (await http.GetAsync($"content?id={id}&offset=0")).StatusCode);
        await http.PostAsJsonAsync($"received?id={id}", new FileOutcome(true));
        Assert.Equal(FileJobState.Waiting, rig.Office.Engine.Jobs()[0].State);
        var guess = await http.PostAsJsonAsync("begin", new FileOffer(id, "x", 1, new string('A', 64), DateTime.UtcNow, null, rig.Office.Id));
        Assert.Equal(HttpStatusCode.BadRequest, guess.StatusCode);
    }

    [Fact]
    public async Task Link_SwitchedOffOrUnknown_SaysWhy()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        rig.Hub.Enabled = false;
        await Until(() => mac.Link!.State == FileLinkState.OffThere, "the Mac to say it is off there");
        var stranger = new FileShareRig.Computer("Stranger", Path.Combine(mac.Disk, "stranger"));
        await using (stranger) { rig.Connect(stranger); await Until(() => stranger.Link!.State == FileLinkState.PairAgain, "a stranger to be refused"); }
    }

    [Fact]
    public async Task Remove_Device_StopsWhatWaitedForIt()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var laptop = rig.Pair("Laptop", connect: false);
        await Until(() => mac.Link!.Snapshot?.Others.Count == 1, "the Mac to hear about the laptop");
        await mac.Engine.SendAsync([mac.Write("a.txt", "x")], laptop.Peer);
        await Until(() => mac.Engine.Jobs()[0].State == FileJobState.Done, "the office PC to take it");
        rig.Remove(laptop);
        Assert.Empty(Directory.GetFiles(Path.Combine(rig.Office.Disk, "data", "passing-on"), "*.file"));
        await Until(() => mac.Link!.Snapshot?.Others.Count == 0, "the laptop to go");
    }

    [Fact]
    public async Task Shelf_BothWays_ShowsNamesAndSendsOnlyWhatIsTaken()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        await mac.Engine.ShelveAsync([mac.Write("mac.txt", "on the mac")]);
        await rig.Office.Engine.ShelveAsync([rig.Office.Write("office.txt", "in the office"), rig.Office.Write("other.txt", "stays")]);
        await Until(() => rig.Hub.OthersShelves().Count == 1 && mac.Link!.Snapshot?.Shelf.Count == 2, "both shelves to show");
        Assert.Equal(("mac.txt", "Mac"), (rig.Hub.OthersShelves()[0].Name, rig.Hub.OthersShelves()[0].OwnerName));

        await mac.Link!.TakeAsync(mac.Link.Snapshot!.Shelf.Single(s => s.Name == "office.txt").Id);
        rig.Hub.Take(rig.Hub.OthersShelves()[0]);
        await Until(() => mac.Has("Received/office.txt") && rig.Office.Has("Received/mac.txt"), "both files");
        Assert.False(mac.Has("Received/other.txt"));

        mac.Engine.Unshelve(mac.Engine.Shelf()[0].Id);
        await Until(() => rig.Hub.OthersShelves().Count == 0, "it to leave the shelf");
        await Assert.ThrowsAsync<FileRefusedException>(() => mac.Link.TakeAsync(PartialFiles.NewId()));
    }

    [Fact]
    public async Task Shelf_BetweenTwoPairedDevices_GoesThroughTheSharingOne()
    {
        var (rig, mac) = await StartAsync(); await using var _ = rig;
        var laptop = rig.Pair("Laptop");
        await laptop.Engine.ShelveAsync([laptop.Write("Photos/a.txt", "a")[..^"/a.txt".Length]]);
        await Until(() => mac.Link!.Snapshot?.Shelf.Count == 1, "the Mac to see it");
        Assert.True(mac.Link!.Snapshot!.Shelf[0].IsFolder);
        await mac.Link.TakeAsync(mac.Link.Snapshot.Shelf[0].Id);
        await Until(() => mac.Has("Received/Photos/a.txt"), "the folder");
        Assert.Single(laptop.Engine.Jobs());
    }

    [Fact]
    public async Task Engine_Restart_KeepsWhatWaitsAndTheShelf()
    {
        var folder = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "workops-engine-" + Guid.NewGuid().ToString("N"));
        var paths = new FileSharePaths(Path.Combine(folder, "data"), Path.Combine(folder, "Received"), "");
        Directory.CreateDirectory(folder); var file = Path.Combine(folder, "a.txt"); File.WriteAllText(file, "a");
        using (var first = new FileEngine(paths))
        {
            await first.SendAsync([file], new("x", "Mac", "", false)); await first.ShelveAsync([file]);
            await Until(() => first.Jobs()[0].State == FileJobState.Waiting, "it to be ready");
        }
        using (var second = new FileEngine(paths))
        {
            Assert.Equal(("a.txt", FileJobState.Waiting), (second.Jobs()[0].Name, second.Jobs()[0].State));
            Assert.Equal(file, Assert.Single(second.Shelf()).Path);
            Assert.Throws<ArgumentException>(() => second.ReceiveFolder = Path.GetPathRoot(folder)!);
            await Assert.ThrowsAsync<IOException>(() => second.SendAsync([Path.Combine(folder, "missing")], new("x", "Mac", "", false)));
        }
        Directory.Delete(folder, recursive: true);
    }
}
