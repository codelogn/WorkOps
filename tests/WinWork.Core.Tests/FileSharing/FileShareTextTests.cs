using WinWork.Core.FileSharing;

namespace WinWork.Core.Tests.FileSharing;

public sealed class FileShareTextTests
{
    private static readonly FilePeer Mac = new("mac", "Robi's Mac", "osx-arm64", true);
    private static FileJob Job(FileJobState state, bool incoming = false, string name = "report.pdf", string? batch = null, long moved = 0, string? error = null, string? path = null) => new()
    { Id = PartialFiles.NewId(), Incoming = incoming, Name = name, PeerId = "mac", PeerName = "Robi's Mac", State = state, Size = 2048, Moved = moved, Batch = batch, Error = error, Path = path };

    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(1, "1 byte")]
    [InlineData(999, "999 bytes")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(5L * 1024 * 1024 * 1024, "5 GB")]
    public void Size_Bytes_ReadsWell(long bytes, string expected) => Assert.Equal(expected, FileShareText.Size(bytes));

    [Theory]
    [InlineData(FileJobState.Moving, "1 KB of 2 KB to Robi's Mac")]
    [InlineData(FileJobState.Done, "Sent 2 KB to Robi's Mac")]
    [InlineData(FileJobState.Waiting, "Next, to Robi's Mac")]
    [InlineData(FileJobState.Failed, "Not sent: disk full")]
    public void Lines_State_SaysWhatHappens(FileJobState state, string detail) =>
        Assert.Equal(detail, Assert.Single(FileShareText.Lines([Job(state, moved: 1024, error: state == FileJobState.Failed ? "disk full" : null)], [Mac])).Detail);

    [Fact]
    public void Lines_DeviceOff_SaysItWaits() =>
        Assert.Equal("Waiting for Robi's Mac to connect", Assert.Single(FileShareText.Lines([Job(FileJobState.Waiting)], [Mac with { Online = false }])).Detail);

    [Fact]
    public void Lines_FolderSentAtOnce_IsOneLineThatOpensTheFolder()
    {
        var top = Path.Combine(Path.GetTempPath(), "Trip (2)");
        var line = Assert.Single(FileShareText.Lines([
            Job(FileJobState.Done, true, "Trip/day 1/a.jpg", "b", path: Path.Combine(top, "day 1", "a.jpg")),
            Job(FileJobState.Done, true, "Trip/b.jpg", "b", path: Path.Combine(top, "b.jpg"))], [Mac]));
        Assert.Equal("Trip (2 files)", line.Title);
        Assert.Equal(top, line.Path);
        Assert.True(line.CanShow); Assert.False(line.CanStop); Assert.False(line.CanRetry);
    }

    [Fact]
    public void Lines_Retry_OnlyForWhatWasSentFromHere()
    {
        Assert.True(FileShareText.Lines([Job(FileJobState.Failed)], [Mac])[0].CanRetry);
        Assert.False(FileShareText.Lines([Job(FileJobState.Failed, incoming: true)], [Mac])[0].CanRetry);
        Assert.False(FileShareText.Lines([Job(FileJobState.Stopped, incoming: true)], [Mac])[0].CanRetry);
    }

    [Theory]
    [InlineData(false, false, false, null, "Pair your computers first")]
    [InlineData(false, false, true, null, "File sharing is off on this computer")]
    [InlineData(true, false, true, FileLinkState.Online, "Connected to Office PC")]
    [InlineData(true, false, true, FileLinkState.OffThere, "off on Office PC")]
    [InlineData(true, false, true, FileLinkState.OldVersion, "older WorkOps")]
    [InlineData(true, false, true, FileLinkState.PairAgain, "unpair, then pair again")]
    [InlineData(true, false, true, FileLinkState.Unreachable, "can't be reached")]
    [InlineData(true, true, false, null, "Connected to Robi's Mac")]
    public void Status_Situation_SaysWhatToDo(bool enabled, bool sharing, bool paired, FileLinkState? link, string expected) =>
        Assert.Contains(expected, FileShareText.Status(enabled, sharing, paired, [Mac], link, "Office PC"));

    [Fact]
    public void Folder_ManyFilesGone_AsksBeforeDeleting()
    {
        Assert.Contains("still on Office PC", FileShareText.Folder(true, null, false, "Office PC", true, null, new(HeldDeletes: 12)));
        Assert.Contains("Delete them here too?", FileShareText.Folder(true, null, false, "Office PC", true, null, new(HeldDeletes: 12, HeldAreHere: true)));
        Assert.Contains("on Office PC too", FileShareText.Folder(true, null, false, "Office PC", false, null, null));
        Assert.Equal("Up to date: 3 files.", FileShareText.Folder(true, null, false, "Office PC", true, null, new(Files: 3)));
        Assert.Equal("", FileShareText.Folder(false, "x", false, null, null, null, null));
    }

    [Fact]
    public void Arrival_OneOrMany_NamesThem()
    {
        Assert.Equal("a.txt from Mac is in your WorkOps folder.", FileShareText.Arrival(new("Mac", [Path.Combine("x", "a.txt")]), Path.Combine("d", "WorkOps")));
        Assert.Equal("2 files from Mac are in your WorkOps folder.", FileShareText.Arrival(new("Mac", ["a", "b"]), Path.Combine("d", "WorkOps")));
    }
}
