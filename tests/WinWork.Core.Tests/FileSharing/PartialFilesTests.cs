using System.Security.Cryptography;
using WinWork.Core.FileSharing;

namespace WinWork.Core.Tests.FileSharing;

public sealed class PartialFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "workops-half-" + Guid.NewGuid().ToString("N"));
    private readonly byte[] _content = RandomNumberGenerator.GetBytes(300_000);
    private readonly string _id = PartialFiles.NewId();
    private string Hash => Convert.ToHexString(SHA256.HashData(_content));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static string Keep(string half) { var to = half + ".kept"; File.Move(half, to); return to; }

    [Fact]
    public async Task Append_AfterABreak_ContinuesWhereItStopped()
    {
        Assert.Equal(0, await new PartialFiles(_folder).BeginAsync(_id, _content.Length, Hash));
        Assert.Equal(100_000, await new PartialFiles(_folder).AppendAsync(_id, 0, new MemoryStream(_content, 0, 100_000)));
        var later = new PartialFiles(_folder); // As after a restart.
        Assert.Equal(100_000, await later.BeginAsync(_id, _content.Length, Hash));
        await later.AppendAsync(_id, 100_000, new MemoryStream(_content, 100_000, 200_000));
        Assert.Equal(_content, File.ReadAllBytes(await later.FinishAsync(_id, Keep)));
    }

    [Fact]
    public async Task Append_WrongOffset_WritesNothingAndSaysWhereItIs()
    {
        var files = new PartialFiles(_folder);
        await files.BeginAsync(_id, _content.Length, Hash);
        await files.AppendAsync(_id, 0, new MemoryStream(_content, 0, 1000));
        Assert.Equal(1000, await files.AppendAsync(_id, 5000, new MemoryStream(_content, 5000, 1000)));
        Assert.Equal(1000, await files.AppendAsync(_id, 0, new MemoryStream(_content, 0, 1000)));
    }

    [Fact]
    public async Task Append_MoreThanPromised_Throws()
    {
        var files = new PartialFiles(_folder);
        await files.BeginAsync(_id, 10, Hash);
        await Assert.ThrowsAsync<InvalidDataException>(() => files.AppendAsync(_id, 0, new MemoryStream(_content)));
    }

    [Fact]
    public async Task Finish_DamagedFile_IsThrownAwayAndNeverPlaced()
    {
        var files = new PartialFiles(_folder);
        await files.BeginAsync(_id, 100, Hash);
        await files.AppendAsync(_id, 0, new MemoryStream(_content, 0, 100));
        var placed = false;
        await Assert.ThrowsAsync<InvalidDataException>(() => files.FinishAsync(_id, _ => placed = true));
        Assert.False(placed);
        Assert.Equal(0, await files.BeginAsync(_id, 100, Hash));
    }

    [Fact]
    public async Task Finish_Incomplete_ThrowsAndKeepsTheHalf()
    {
        var files = new PartialFiles(_folder);
        await files.BeginAsync(_id, _content.Length, Hash);
        await files.AppendAsync(_id, 0, new MemoryStream(_content, 0, 100));
        await Assert.ThrowsAsync<InvalidDataException>(() => files.FinishAsync(_id, Keep));
        Assert.Equal(100, await files.BeginAsync(_id, _content.Length, Hash));
    }

    [Fact]
    public async Task Begin_ChangedPromise_StartsOver()
    {
        var files = new PartialFiles(_folder);
        await files.BeginAsync(_id, _content.Length, Hash);
        await files.AppendAsync(_id, 0, new MemoryStream(_content, 0, 100));
        Assert.Equal(0, await files.BeginAsync(_id, _content.Length, new string('A', 64)));
    }

    [Fact]
    public async Task Begin_DiskAlmostFull_SaysSo()
    {
        var files = new PartialFiles(_folder) { FreeSpace = _ => PartialFiles.SpareBytes + 10 };
        Assert.Equal(0, await files.BeginAsync(_id, 10, Hash));
        var ex = await Assert.ThrowsAsync<IOException>(() => files.BeginAsync(PartialFiles.NewId(), 11, Hash));
        Assert.Contains("free disk space", ex.Message);
    }

    [Theory]
    [InlineData("../../../../etc/passwd-aaaaaaaaaa")]
    [InlineData("")]
    [InlineData("ABCDEFABCDEFABCDEFABCDEFABCDEFAB")]
    public async Task Begin_InvalidId_IsRefused(string id) =>
        await Assert.ThrowsAsync<ArgumentException>(() => new PartialFiles(_folder).BeginAsync(id, 1, Hash));

    [Fact]
    public async Task Finish_EmptyFile_Works()
    {
        var files = new PartialFiles(_folder);
        await files.BeginAsync(_id, 0, Convert.ToHexString(SHA256.HashData([])));
        Assert.Empty(File.ReadAllBytes(await files.FinishAsync(_id, Keep)));
    }

    [Fact]
    public async Task Prune_OldHalves_AreRemoved()
    {
        var files = new PartialFiles(_folder);
        await files.BeginAsync(_id, 100, Hash);
        files.Prune(DateTime.UtcNow.AddDays(6)); Assert.NotEmpty(Directory.GetFiles(_folder));
        files.Prune(DateTime.UtcNow.AddDays(8)); Assert.Empty(Directory.GetFiles(_folder));
    }
}
