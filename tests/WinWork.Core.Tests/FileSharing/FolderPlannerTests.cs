using WinWork.Core.FileSharing;

namespace WinWork.Core.Tests.FileSharing;

public sealed class FolderPlannerTests
{
    private static FolderListing Listing(string? hash, params string[] blind) =>
        new("id", 1, hash == null ? [] : [new("Docs/a.txt", 1, DateTime.UnixEpoch, hash)], blind, []);

    [Theory]
    // before, here, there, expected
    [InlineData(null, "1", null, FolderAction.Upload)]
    [InlineData(null, null, "1", FolderAction.Download)]
    [InlineData(null, "1", "1", FolderAction.Remember)]
    [InlineData(null, "1", "2", FolderAction.KeepBoth)]
    [InlineData("1", "2", "1", FolderAction.Upload)]
    [InlineData("1", "1", "2", FolderAction.Download)]
    [InlineData("1", "2", "3", FolderAction.KeepBoth)]
    [InlineData("1", "2", "2", FolderAction.Remember)]
    [InlineData("1", null, "1", FolderAction.DeleteThere)]
    [InlineData("1", "1", null, FolderAction.DeleteHere)]
    [InlineData("1", null, "2", FolderAction.Download)] // Changed beats deleted.
    [InlineData("1", "2", null, FolderAction.Upload)]
    [InlineData("1", null, null, FolderAction.Forget)]
    public void Plan_OneFile_TakesTheRightStep(string? before, string? here, string? there, FolderAction expected)
    {
        var memory = new Dictionary<string, string>();
        if (before != null) memory[SharedNames.Key("Docs/a.txt")] = before;
        Assert.Equal(expected, Assert.Single(FolderPlanner.Plan(memory, Listing(here), Listing(there))).Action);
    }

    [Fact]
    public void Plan_NothingChanged_DoesNothing() =>
        Assert.Empty(FolderPlanner.Plan(new Dictionary<string, string> { [SharedNames.Key("Docs/a.txt")] = "1" }, Listing("1"), Listing("1")));

    [Theory]
    [InlineData("Docs/a.txt")]
    [InlineData("Docs/")]
    [InlineData("docs/")]
    public void Plan_FileThatCantBeRead_IsNotTakenForDeleted(string blind)
    {
        var memory = new Dictionary<string, string> { [SharedNames.Key("Docs/a.txt")] = "1" };
        Assert.Empty(FolderPlanner.Plan(memory, Listing(null, blind), Listing("1")));
        Assert.Empty(FolderPlanner.Plan(memory, Listing("1"), Listing(null, blind)));
    }

    [Fact]
    public void Plan_NamesThatDifferInCapitals_AreOneFile()
    {
        var there = new FolderListing("id", 1, [new("docs/A.TXT", 1, DateTime.UnixEpoch, "1")], [], []);
        Assert.Equal(FolderAction.Remember, Assert.Single(FolderPlanner.Plan(new Dictionary<string, string>(), Listing("1"), there)).Action);
    }

    [Theory]
    [InlineData(9, 9, false)]
    [InlineData(10, 20, false)]
    [InlineData(11, 20, true)]
    [InlineData(10, 10, true)]
    public void IsSuspicious_ManyDeletesAtOnce_Asks(int deletes, int before, bool expected) => Assert.Equal(expected, FolderPlanner.IsSuspicious(deletes, before));
}
