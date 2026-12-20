using Moq;
using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

public class RecentItemsServiceTests
{
    [Fact]
    public void Merge_MacAppBundles_ClassifiesOnlyBundleItselfAsApp()
    {
        var now = DateTimeOffset.UtcNow;
        var items = RecentItemsService.Merge(
            [new RecentTarget("App", "/Applications/Notes.app", now, true),
             new RecentTarget("File", "/Applications/Notes.app/data.txt", now, true)], []);
        Assert.Equal(RecentItemKind.App, items.Single(item => item.Name == "App").Kind);
        Assert.Equal(RecentItemKind.File, items.Single(item => item.Name == "File").Kind);
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
    private static long WebKit(DateTimeOffset time)
        => (time - new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.Zero)).Ticks / 10;

    [Fact]
    public void Read_DefaultPrivacy_DoesNotReadHistory()
    {
        var source = new Mock<IRecentItemsSource>(MockBehavior.Strict);
        source.Setup(s => s.ReadRecentTargets()).Returns(Array.Empty<RecentTarget>());
        Assert.Empty(new RecentItemsService(source.Object).Read());
        source.Verify(s => s.ReadBrowserHistory(), Times.Never);
    }

    [Fact]
    public void Read_OptIn_ReadsAndMergesHistory()
    {
        var source = new Mock<IRecentItemsSource>(MockBehavior.Strict);
        source.Setup(s => s.ReadRecentTargets()).Returns(
            new[] { new RecentTarget("Doc", @"C:\doc.txt", Now.AddMinutes(-1), true) });
        source.Setup(s => s.ReadBrowserHistory()).Returns(
            new[] { new BrowserHistoryEntry("https://example.com", "Site", WebKit(Now)) });
        var items = new RecentItemsService(source.Object).Read(true);
        Assert.Equal(new[] { RecentItemKind.Site, RecentItemKind.File }, items.Select(i => i.Kind));
        source.VerifyAll();
    }

    [Fact]
    public void Merge_ResolvedTargets_ClassifiesAppsSkipsMissingAndSorts()
    {
        var items = RecentItemsService.Merge(new[]
        {
            new RecentTarget("Old", @"C:\old.txt", Now.AddDays(-1), true),
            new RecentTarget("Gone", @"C:\gone.txt", Now, false),
            new RecentTarget("App", @"C:\app.EXE", Now, true),
            new RecentTarget("Folder", @"C:\folder", Now.AddMinutes(-1), true),
            new RecentTarget("Blank", " ", Now, true)
        }, Array.Empty<BrowserHistoryEntry>());
        Assert.Equal(new[] { "App", "Folder", "Old" }, items.Select(i => i.Name));
        Assert.Equal(RecentItemKind.App, items[0].Kind);
        Assert.All(items.Skip(1), i => Assert.Equal(RecentItemKind.File, i.Kind));
    }

    [Fact]
    public void Merge_DuplicatePaths_KeepsNewestIgnoringCase()
    {
        var items = RecentItemsService.Merge(new[]
        {
            new RecentTarget("Old", @"C:\file.txt", Now.AddDays(-1), true),
            new RecentTarget("New", @"c:\FILE.txt", Now, true)
        }, Array.Empty<BrowserHistoryEntry>());
        Assert.Equal("New", Assert.Single(items).Name);
    }

    [Fact]
    public void Merge_EmptyName_UsesTarget()
    {
        var item = Assert.Single(RecentItemsService.Merge(
            new[] { new RecentTarget("", @"C:\file.txt", Now, true) },
            Array.Empty<BrowserHistoryEntry>()));
        Assert.Equal(@"C:\file.txt", item.Name);
    }

    [Theory]
    [InlineData("not a URL")]
    [InlineData("file:///C:/private.txt")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com")]
    [InlineData("")]
    public void Merge_InvalidOrUnsafeSites_AreSkipped(string url)
    {
        Assert.Empty(RecentItemsService.Merge(Array.Empty<RecentTarget>(),
            new[] { new BrowserHistoryEntry(url, "Title", WebKit(Now)) }));
    }

    [Fact]
    public void Merge_History_PreservesCaseSensitivePathsAndNewestDuplicate()
    {
        var items = RecentItemsService.Merge(Array.Empty<RecentTarget>(), new[]
        {
            new BrowserHistoryEntry("https://example.com/A", "Old", WebKit(Now.AddHours(-1))),
            new BrowserHistoryEntry("https://example.com/A", "New", WebKit(Now)),
            new BrowserHistoryEntry("https://example.com/a", "", WebKit(Now)),
            new BrowserHistoryEntry("http://example.org", "HTTP", WebKit(Now.AddHours(-2))),
            new BrowserHistoryEntry("https://example.com/zero", "Invalid time", 0)
        });
        Assert.Equal(3, items.Count);
        Assert.Contains(items, i => i.Name == "New" && i.AccessedAt == Now);
        Assert.Contains(items, i => i.Name == "example.com");
        Assert.All(items, i => Assert.Equal(RecentItemKind.Site, i.Kind));
        Assert.Equal("HTTP", items[^1].Name);
    }

    [Fact]
    public void Merge_EqualTimes_UsesNameAsStableTieBreak()
    {
        var items = RecentItemsService.Merge(new[]
        {
            new RecentTarget("Zebra", @"C:\z.txt", Now, true),
            new RecentTarget("Alpha", @"C:\a.txt", Now, true)
        }, Array.Empty<BrowserHistoryEntry>());
        Assert.Equal(new[] { "Alpha", "Zebra" }, items.Select(i => i.Name));
    }

    [Fact]
    public void Merge_ManyItems_LimitsEachSectionIndependently()
    {
        var targets = Enumerable.Range(0, 60).Select(i =>
            new RecentTarget($"Doc {i}", $@"C:\{i}.txt", Now.AddMinutes(-i), true));
        var sites = Enumerable.Range(0, 60).Select(i =>
            new BrowserHistoryEntry($"https://example.com/{i}", $"Site {i}", WebKit(Now.AddMinutes(-i))));
        var items = RecentItemsService.Merge(targets, sites);
        Assert.Equal(50, items.Count(i => i.Kind == RecentItemKind.File));
        Assert.Equal(50, items.Count(i => i.Kind == RecentItemKind.Site));
        Assert.DoesNotContain(items, i => i.Name == "Doc 59" || i.Name == "Site 59");
    }

    [Fact]
    public void Merge_EmptyInputs_ReturnsEmpty()
        => Assert.Empty(RecentItemsService.Merge(Array.Empty<RecentTarget>(), Array.Empty<BrowserHistoryEntry>()));

    [Fact]
    public void FromWebKitTime_KnownUnixEpochAndMicroseconds_ConvertsExactly()
    {
        Assert.Equal(DateTimeOffset.UnixEpoch, RecentItemsService.FromWebKitTime(11644473600000000));
        Assert.Equal(DateTimeOffset.UnixEpoch.AddTicks(10),
            RecentItemsService.FromWebKitTime(11644473600000001));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(long.MaxValue)]
    [InlineData(300000000000000000)] // Ticks fit in long, but year exceeds DateTimeOffset.MaxValue.
    public void FromWebKitTime_InvalidValue_ReturnsNull(long value)
        => Assert.Null(RecentItemsService.FromWebKitTime(value));

    [Theory]
    [InlineData(-60, "Just now")]
    [InlineData(0, "Just now")]
    [InlineData(59, "Just now")]
    [InlineData(60, "1m ago")]
    [InlineData(3599, "59m ago")]
    [InlineData(3600, "1h ago")]
    [InlineData(86399, "23h ago")]
    [InlineData(86400, "1d ago")]
    public void RelativeTime_Age_UsesExpectedUnit(int seconds, string expected)
        => Assert.Equal(expected, RecentItemsService.RelativeTime(Now.AddSeconds(-seconds), Now));
}
