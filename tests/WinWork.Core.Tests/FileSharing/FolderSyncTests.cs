using WinWork.Core.FileSharing;
using static WinWork.Core.Tests.FileSharing.FileShareRig;

namespace WinWork.Core.Tests.FileSharing;

/// <summary>The shared folder, between two real folders over real HTTPS.</summary>
public sealed class FolderSyncTests
{
    private static async Task<(FileShareRig Rig, FileShareRig.Computer Mac)> StartAsync(Action<FileShareRig.Computer, FileShareRig.Computer>? before = null)
    {
        var rig = new FileShareRig(); await rig.StartAsync();
        var mac = rig.Pair("Mac");
        before?.Invoke(rig.Office, mac);
        rig.Hub.Folder = rig.Office.ShareFolder(); mac.Link!.SetFolder(mac.ShareFolder());
        await rig.Office.Shared!.ScanAsync(); mac.Link.WakeFolder();
        return (rig, mac);
    }
    private static async Task Same(FileShareRig rig, FileShareRig.Computer mac, params string[] files) =>
        await Until(() => rig.Office.SharedFiles().SequenceEqual(files.Order()) && mac.SharedFiles().SequenceEqual(files.Order()),
            $"both folders to hold {string.Join(", ", files)}");

    [Fact]
    public async Task Sync_FirstTime_MergesBothFolders()
    {
        var (rig, mac) = await StartAsync((office, m) => { office.Write("Shared/office.txt", "o"); office.Write("Shared/both.txt", "same"); m.Write("Shared/Deep/er/mac.txt", "m"); m.Write("Shared/both.txt", "same"); });
        await using var _ = rig;
        await Same(rig, mac, "office.txt", "both.txt", "Deep/er/mac.txt");
        Assert.Equal("m", rig.Office.Read("Shared/Deep/er/mac.txt"));
    }

    [Fact]
    public async Task Sync_ChangesOnEitherSide_AppearOnTheOtherByThemselves()
    {
        var (rig, mac) = await StartAsync((office, _) => office.Write("Shared/a.txt", "one")); await using var __ = rig;
        await Same(rig, mac, "a.txt");
        mac.Write("Shared/a.txt", "changed on the mac");
        await Until(() => rig.Office.Read("Shared/a.txt") == "changed on the mac", "the Mac's change");
        rig.Office.Write("Shared/a.txt", "changed in the office"); rig.Office.Write("Shared/new.txt", "new");
        await Until(() => mac.Read("Shared/a.txt") == "changed in the office", "the office's change");
        await Same(rig, mac, "a.txt", "new.txt");
        Assert.NotEmpty(Directory.GetFiles(mac.Shared!.TrashFolder, "a*", SearchOption.AllDirectories)); // The replaced version is kept.
    }

    [Fact]
    public async Task Sync_DeletedFile_GoesToTheTrashOnTheOtherSide()
    {
        var (rig, mac) = await StartAsync((office, _) => { office.Write("Shared/Sub/a.txt", "a"); office.Write("Shared/b.txt", "b"); }); await using var __ = rig;
        await Same(rig, mac, "Sub/a.txt", "b.txt");
        await Until(() => mac.Link!.LastFolder != null, "the first run to end");
        File.Delete(Path.Combine(mac.Disk, "Shared", "Sub", "a.txt"));
        await Same(rig, mac, "b.txt");
        Assert.False(Directory.Exists(Path.Combine(rig.Office.Disk, "Shared", "Sub")));
        Assert.Equal("a", File.ReadAllText(Assert.Single(Directory.GetFiles(rig.Office.Shared!.TrashFolder, "a.txt", SearchOption.AllDirectories))));
    }

    [Fact]
    public async Task Sync_ChangedInBothPlaces_KeepsBothVersions()
    {
        var (rig, mac) = await StartAsync((office, _) => office.Write("Shared/plan.txt", "one")); await using var __ = rig;
        await Same(rig, mac, "plan.txt");
        await Until(() => mac.Link!.LastFolder != null, "the first run to end");
        await rig.StopAsync();
        await Until(() => mac.Link!.State != FileLinkState.Online, "the connection to end");
        mac.Write("Shared/plan.txt", "from the mac"); rig.Office.Write("Shared/plan.txt", "from the office");
        await rig.StartAsync();
        var copy = $"plan (Mac {DateTime.Now:yyyy-MM-dd}).txt";
        await Same(rig, mac, "plan.txt", copy);
        foreach (var computer in new[] { rig.Office, mac })
        {
            Assert.Equal("from the office", computer.Read("Shared/plan.txt"));
            Assert.Equal("from the mac", computer.Read("Shared/" + copy));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sync_ManyFilesVanish_NothingIsDeletedUntilSomeoneSaysSo(bool delete)
    {
        var (rig, mac) = await StartAsync((office, _) => { for (var i = 0; i < 12; i++) office.Write($"Shared/{i:00}.txt", "x" + i); }); await using var __ = rig;
        await Until(() => mac.SharedFiles().Length == 12 && mac.Link!.LastFolder is { Again: false }, "the first copy");
        foreach (var file in Directory.GetFiles(Path.Combine(mac.Disk, "Shared"))) File.Delete(file);
        await Until(() => mac.Link!.LastFolder?.HeldDeletes == 12, "it to ask");
        Assert.False(mac.Link!.LastFolder!.HeldAreHere);
        Assert.Equal(12, rig.Office.SharedFiles().Length);
        mac.Link.AnswerHeldDeletes(delete);
        await Until(() => rig.Office.SharedFiles().Length == (delete ? 0 : 12) && mac.SharedFiles().Length == (delete ? 0 : 12), "the answer to be carried out");
    }

    /// <summary>A big deletion takes a while, and syncs start in the middle of it. Still nobody loses a file before the question.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sync_StartsWhileManyFilesAreBeingDeleted_NothingIsDeletedUntilSomeoneSaysSo(bool onTheMac)
    {
        var (rig, mac) = await StartAsync((office, _) => { for (var i = 0; i < 12; i++) office.Write($"Shared/{i:00}.txt", "x" + i); }); await using var __ = rig;
        await Until(() => mac.SharedFiles().Length == 12 && mac.Link!.LastFolder is { Again: false }, "the first copy");
        var (deleting, other) = onTheMac ? (mac, rig.Office) : (rig.Office, mac);
        foreach (var file in Directory.GetFiles(Path.Combine(deleting.Disk, "Shared"))) { File.Delete(file); await Task.Delay(300); mac.Link!.WakeFolder(); }
        await Until(() => mac.Link!.LastFolder?.HeldDeletes == 12, "it to ask about all of them");
        Assert.Equal(!onTheMac, mac.Link!.LastFolder!.HeldAreHere);
        Assert.Equal(12, other.SharedFiles().Length);
        mac.Link.AnswerHeldDeletes(true);
        await Until(() => other.SharedFiles().Length == 0, "the answer to be carried out");
    }

    [Fact]
    public async Task Sync_FolderGoesMissing_DeletesNothing()
    {
        var (rig, mac) = await StartAsync((office, _) => office.Write("Shared/a.txt", "a")); await using var __ = rig;
        await Same(rig, mac, "a.txt");
        var shared = Path.Combine(mac.Disk, "Shared");
        Directory.Move(shared, shared + "-unplugged"); Directory.CreateDirectory(shared); // An empty mount point.
        mac.Link!.WakeFolder();
        await Until(() => mac.Link.FolderProblem != null, "it to say the folder is missing");
        Assert.Contains("missing", mac.Link.FolderProblem);
        Assert.Equal(["a.txt"], rig.Office.SharedFiles());
        Assert.Throws<FolderMissingException>(() => SharedFolder.Open(shared, mac.Disk, create: false));
    }

    [Fact]
    public async Task Sync_NamesWindowsRefuses_AreNamedAndLeftAlone()
    {
        if (OperatingSystem.IsWindows()) return; // Can't exist there in the first place.
        var (rig, mac) = await StartAsync((_, m) => { m.Write("Shared/what?.txt", "x"); m.Write("Shared/ok.txt", "x"); }); await using var __ = rig;
        await Until(() => rig.Office.SharedFiles().SequenceEqual(["ok.txt"]) && mac.Link!.LastFolder != null, "the good one");
        Assert.Equal("what?.txt", Assert.Single(mac.Link!.LastFolder!.Skipped!).Path);
        Assert.True(mac.Has("Shared/what?.txt"));
    }

    [Fact]
    public async Task Sync_ThreeDevices_AllEndUpTheSame()
    {
        var (rig, mac) = await StartAsync((office, _) => office.Write("Shared/o.txt", "o")); await using var __ = rig;
        var laptop = rig.Pair("Laptop"); laptop.Write("Shared/l.txt", "l"); laptop.Link!.SetFolder(laptop.ShareFolder());
        mac.Write("Shared/m.txt", "m");
        await Same(rig, mac, "o.txt", "l.txt", "m.txt");
        await Until(() => laptop.SharedFiles().Length == 3, "the laptop too");
    }

    [Fact]
    public async Task Put_FileChangedMeanwhile_IsLeftAlone()
    {
        await using var rig = new FileShareRig();
        rig.Office.Write("Shared/a.txt", "current"); var folder = rig.Office.ShareFolder();
        var now = (await folder.ScanAsync()).Files[0];
        var half = rig.Office.Write("half", "incoming"); var incoming = new SharedFile("a.txt", 8, DateTime.UtcNow, new string('A', 64));
        Assert.False(await folder.PutAsync(incoming, half, null));
        Assert.False(await folder.PutAsync(incoming, half, new string('B', 64)));
        Assert.False(await folder.RemoveAsync("a.txt", new string('B', 64)));
        Assert.Equal("current", rig.Office.Read("Shared/a.txt"));
        Assert.True(await folder.PutAsync(incoming, half, now.Hash));
        Assert.Equal("incoming", rig.Office.Read("Shared/a.txt"));
        await Assert.ThrowsAsync<IOException>(() => folder.PutAsync(incoming with { Path = ".workops/folder.json" }, half, null));
        await Assert.ThrowsAsync<IOException>(() => folder.PutAsync(incoming with { Path = "../out.txt" }, half, null));
    }

    [Fact]
    public async Task Scan_FileStillBeingWritten_Waits()
    {
        await using var rig = new FileShareRig();
        var folder = rig.Office.ShareFolder();
        File.WriteAllText(Path.Combine(folder.Root, "fresh.txt"), "x");
        var listing = await folder.ScanAsync();
        Assert.Empty(listing.Files); Assert.True(listing.IsBlindTo("fresh.txt"));
        await Until(() => { folder.CheckAsync().Wait(); return folder.ScanAsync().Result.Files.Count == 1; }, "it to settle");
    }

    [Fact]
    public async Task PruneTrash_OldDays_Go()
    {
        await using var rig = new FileShareRig();
        var folder = rig.Office.ShareFolder();
        foreach (var days in new[] { 0, 29, 31 }) Directory.CreateDirectory(Path.Combine(folder.TrashFolder, DateTime.Today.AddDays(-days).ToString("yyyy-MM-dd")));
        folder.PruneTrash(DateTime.Today);
        Assert.Equal(2, Directory.GetDirectories(folder.TrashFolder).Length);
    }

    [Fact]
    public void Open_DriveOrHome_IsRefused()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Throws<ArgumentException>(() => SharedFolder.Open(home, Path.GetTempPath(), create: true));
        Assert.Throws<ArgumentException>(() => SharedFolder.Open(Path.GetPathRoot(home)!, Path.GetTempPath(), create: true));
    }
}
