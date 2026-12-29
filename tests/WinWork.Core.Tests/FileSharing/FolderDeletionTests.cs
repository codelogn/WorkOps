using WinWork.Core.FileSharing;

namespace WinWork.Core.Tests.FileSharing;

/// <summary>When a deletion is passed on and when somebody is asked first, with a clock that the test moves.</summary>
public sealed class FolderDeletionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "workops-deletion-" + Guid.NewGuid().ToString("N"));
    private readonly Clock _clock = new();
    private readonly SharedFolder _here, _there;
    private FolderSync _sync;

    public FolderDeletionTests()
    {
        _here = SharedFolder.Open(Path.Combine(_root, "here"), Path.Combine(_root, "data"), create: true);
        _there = SharedFolder.Open(Path.Combine(_root, "there"), Path.Combine(_root, "data"), create: true);
        _sync = Start();
    }
    private FolderSync Start() => new(_here, new Host(_there), Path.Combine(_root, "data"), "Mac", _clock);

    private async Task Fill(int files)
    {
        for (var i = 0; i < files; i++)
        {
            var path = Path.Combine(_here.Root, $"{i:00}.txt"); File.WriteAllText(path, "x" + i);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
        }
        Assert.Equal(files, (await _sync.RunAsync()).Sent);
        await _sync.RunAsync();
    }
    private void Delete(int first, int count, SharedFolder? folder = null)
    { for (var i = first; i < first + count; i++) File.Delete(Path.Combine((folder ?? _here).Root, $"{i:00}.txt")); }
    private static int Files(SharedFolder folder) => Directory.GetFiles(folder.Root).Length;
    private async Task<FolderReport> RunAfter(double seconds) { _clock.Now += TimeSpan.FromSeconds(seconds); return await _sync.RunAsync(); }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SmallDeletion_GoesThroughOnceNoMoreFilesDisappear(bool here)
    {
        await Fill(12);
        var (deleting, other) = here ? (_here, _there) : (_there, _here);
        Delete(0, 3, deleting);
        var first = await _sync.RunAsync();
        Assert.Equal((0, 0), (first.Deleted, first.HeldDeletes)); Assert.Equal(FolderSync.QuietTime, first.LookAgainIn);
        Assert.Equal(3, (await RunAfter(3)).Deleted);
        Assert.Equal(9, Files(other));
        Assert.Null((await RunAfter(1)).LookAgainIn);
    }

    [Fact]
    public async Task RunsInTheMiddleOfABigDeletion_DeleteNothingAndThenAskAboutAll()
    {
        await Fill(12);
        for (var i = 0; i < 12; i += 4) { Delete(i, 4); Assert.Equal(0, (await RunAfter(2)).Deleted); }
        Assert.Equal(12, (await RunAfter(3)).HeldDeletes);
        Assert.Equal(12, Files(_there));
    }

    [Fact]
    public async Task BigDeletionWithPauses_IsCountedTogether()
    {
        await Fill(12);
        Delete(0, 6); await _sync.RunAsync(); Assert.Equal(6, (await RunAfter(4)).Deleted); // Looked like a small one.
        _sync = Start(); // WorkOps restarts in between.
        Delete(6, 5); await _sync.RunAsync();
        Assert.Equal(5, (await RunAfter(4)).HeldDeletes);
        Assert.Equal(6, Files(_there));
        // Nobody answers for a long time. That isn't a yes.
        Assert.Equal(5, (await RunAfter(3600)).HeldDeletes);
        _sync.UndoDeletes(); await _sync.RunAsync(); await RunAfter(1);
        Assert.Equal(6, Files(_here));
    }

    [Fact]
    public async Task SmallDeletionsFarApart_NeverAsk()
    {
        await Fill(12);
        for (var i = 0; i < 12; i += 4)
        {
            Delete(i, 4); await RunAfter(360);
            Assert.Equal(4, (await RunAfter(4)).Deleted);
        }
        Assert.Equal(0, Files(_there));
    }

    [Fact]
    public async Task AfterAnswering_TheNextSmallDeletionIsNotAskedAbout()
    {
        await Fill(14);
        Delete(0, 12); await _sync.RunAsync(); Assert.Equal(12, (await RunAfter(3)).HeldDeletes);
        _sync.AllowDeletes(); Assert.Equal(12, (await _sync.RunAsync()).Deleted);
        Delete(12, 1); await _sync.RunAsync();
        Assert.Equal(1, (await RunAfter(3)).Deleted);
        Assert.Equal(1, Files(_there));
    }

    [Fact]
    public async Task FilesThatComeBackBeforeAnAnswer_EndTheQuestion()
    {
        await Fill(12);
        Delete(0, 12); await _sync.RunAsync(); Assert.Equal(12, (await RunAfter(3)).HeldDeletes);
        foreach (var file in Directory.GetFiles(_there.Root)) File.Copy(file, Path.Combine(_here.Root, Path.GetFileName(file)));
        foreach (var file in Directory.GetFiles(_here.Root)) File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-5));
        Assert.Equal(0, (await RunAfter(1)).HeldDeletes);
        Delete(0, 1); await RunAfter(1);
        Assert.Equal(1, (await RunAfter(3)).Deleted);
    }

    [Fact]
    public async Task FolderWhereFilesKeepDisappearing_StillGetsItsDeletionsAfterAWhile()
    {
        await Fill(40);
        FolderReport report = new();
        for (var i = 0; i < 9 && report.Deleted == 0; i++) { Delete(i, 1); report = await RunAfter(i < 2 ? 2 : 100); if (i == 1) Assert.Equal(0, report.Deleted); }
        Assert.True(report.Deleted > 0);
    }

    public void Dispose()
    {
        _here.Dispose(); _there.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>The other folder without a network in between.</summary>
    private sealed class Host(SharedFolder folder) : IFolderHost
    {
        public Task<FolderListing> ListAsync(CancellationToken ct) => folder.ScanAsync(ct);
        public async Task<Stream> DownloadAsync(SharedFile file, long offset, CancellationToken ct) => await folder.OpenAsync(file.Path, file.Hash, offset, ct);
        public async Task<bool> UploadAsync(SharedFile file, string? replaces, Func<long, Task<Stream>> open, CancellationToken ct)
        {
            var half = Path.Combine(folder.Root, "..", "half-" + Guid.NewGuid().ToString("N"));
            await using (var from = await open(0)) await using (var to = File.Create(half)) await from.CopyToAsync(to, ct);
            return await folder.PutAsync(file, half, replaces, ct);
        }
        public Task<bool> DeleteAsync(string path, string hash, CancellationToken ct) => folder.RemoveAsync(path, hash, ct);
    }
}
