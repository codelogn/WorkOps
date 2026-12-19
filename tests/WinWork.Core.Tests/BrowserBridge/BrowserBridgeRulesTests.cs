using WinWork.Core.BrowserBridge;
using WinWork.Core.Tests.Helpers;
using WinWork.Models;
using Xunit;

namespace WinWork.Core.Tests.BrowserBridge;

public class BrowserBridgeRulesTests
{
    // ---------------------------------------------------------------- IsAllowedHost

    [Theory]
    [InlineData("127.0.0.1:5838", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("localhost:5838", true)]
    [InlineData("LOCALHOST", true)]
    [InlineData("[::1]:5838", true)]
    [InlineData("[::1]", true)]
    [InlineData("evil.example.com:5838", false)]
    [InlineData("127.0.0.1.nip.io", false)]
    [InlineData("[::1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsAllowedHost_OnlyLoopbackNames(string? host, bool expected)
    {
        Assert.Equal(expected, BrowserBridgeRules.IsAllowedHost(host));
    }

    // ---------------------------------------------------------------- IsAllowedOrigin

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("chrome-extension://abcdefghijklmnop", true)]
    [InlineData("CHROME-EXTENSION://abc", true)]
    [InlineData("chrome-extension://", false)]
    [InlineData("https://example.com", false)]
    [InlineData("null", false)]
    [InlineData("moz-extension://abc", false)]
    public void IsAllowedOrigin_RejectsWebPages(string? origin, bool expected)
    {
        Assert.Equal(expected, BrowserBridgeRules.IsAllowedOrigin(origin));
    }

    // ---------------------------------------------------------------- IsKeyValid

    [Theory]
    [InlineData("Bearer secret-key", "secret-key", true)]
    [InlineData("bearer secret-key", "secret-key", true)]
    [InlineData("Bearer  secret-key ", "secret-key", true)]
    [InlineData("Bearer wrong", "secret-key", false)]
    [InlineData("Basic secret-key", "secret-key", false)]
    [InlineData("secret-key", "secret-key", false)]
    [InlineData("", "secret-key", false)]
    [InlineData(null, "secret-key", false)]
    [InlineData("Bearer ", "", false)]
    [InlineData("Bearer x", null, false)]
    public void IsKeyValid_RequiresExactBearerKey(string? header, string? expected, bool valid)
    {
        Assert.Equal(valid, BrowserBridgeRules.IsKeyValid(header, expected));
    }

    [Fact]
    public void GenerateKey_Is32UrlSafeCharsAndRandom()
    {
        var a = BrowserBridgeRules.GenerateKey();
        var b = BrowserBridgeRules.GenerateKey();
        Assert.Equal(32, a.Length);
        Assert.All(a, ch => Assert.True(char.IsLetterOrDigit(ch)));
        Assert.NotEqual(a, b);
    }

    // ---------------------------------------------------------------- URLs

    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("http://example.com/a?b=1", true)]
    [InlineData("  https://example.com  ", true)]
    [InlineData("ftp://example.com", false)]
    [InlineData("chrome://extensions", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("example.com", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsWebUrl_OnlyAbsoluteHttp(string? url, bool expected)
    {
        Assert.Equal(expected, BrowserBridgeRules.IsWebUrl(url));
    }

    [Theory]
    [InlineData("https://www.Example.com/Path/", "example.com/Path")]
    [InlineData("http://example.com/Path#section", "example.com/Path")]
    [InlineData("https://example.com:8443/a?q=1", "example.com:8443/a?q=1")]
    [InlineData("https://example.com:443/", "example.com")]
    [InlineData("  https://example.com  ", "example.com")]
    [InlineData("file:///C:/x.txt", "file:///C:/x.txt")]
    [InlineData("not a url", "not a url")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeUrl_CanonicalisesForDuplicateDetection(string? url, string expected)
    {
        Assert.Equal(expected, BrowserBridgeRules.NormalizeUrl(url));
    }

    [Theory]
    [InlineData("https://www.github.com/x", "github.com")]
    [InlineData("https://Docs.GitHub.com", "docs.github.com")]
    [InlineData("C:\\file.txt", "")]
    [InlineData(null, "")]
    public void HostOf_StripsWwwAndLowercases(string? url, string expected)
    {
        Assert.Equal(expected, BrowserBridgeRules.HostOf(url));
    }

    [Theory]
    [InlineData("  hello \n\t world  ", 50, "hello world")]
    [InlineData("abcdef", 3, "abc")]
    [InlineData("ab cd", 3, "ab")]
    [InlineData("   ", 10, "")]
    [InlineData(null, 10, "")]
    public void Clip_CollapsesWhitespaceAndTruncates(string? value, int max, string expected)
    {
        Assert.Equal(expected, BrowserBridgeRules.Clip(value, max));
    }

    [Theory]
    [InlineData(null, BrowserBridgeRules.DefaultSearchResults)]
    [InlineData(0, BrowserBridgeRules.DefaultSearchResults)]
    [InlineData(-5, BrowserBridgeRules.DefaultSearchResults)]
    [InlineData(7, 7)]
    [InlineData(5000, BrowserBridgeRules.MaxSearchResults)]
    public void ClampLimit_AppliesDefaultAndMax(int? requested, int expected)
    {
        Assert.Equal(expected, BrowserBridgeRules.ClampLimit(requested));
    }

    // ---------------------------------------------------------------- folders

    [Fact]
    public void BuildFolderPaths_BuildsNestedPathsSortedAndIgnoresNonFolders()
    {
        var links = new[]
        {
            Folder(1, "Work"),
            Folder(2, "Projects", parentId: 1),
            Folder(3, "archive"),
            new LinkBuilder().WithId(4).WithParentId(2).Build(),
        };

        var paths = BrowserBridgeRules.BuildFolderPaths(links);

        Assert.Equal(new[] { "archive", "Work", "Work / Projects" }, paths.Select(p => p.Path));
        Assert.Equal(2, paths.Single(p => p.Path == "Work / Projects").Id);
    }

    [Fact]
    public void BuildFolderPaths_ToleratesCyclesMissingParentsAndDuplicateIds()
    {
        var links = new[]
        {
            Folder(1, "A", parentId: 2),
            Folder(2, "B", parentId: 1),
            Folder(3, "Orphan", parentId: 99),
            Folder(3, "Orphan duplicate"),
        };

        var paths = BrowserBridgeRules.BuildFolderPaths(links);

        Assert.Contains(paths, p => p.Id == 1 && p.Path == "B / A");
        Assert.Contains(paths, p => p.Id == 3 && p.Path == "Orphan");
    }

    [Fact]
    public void FolderPath_NullId_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, BrowserBridgeRules.FolderPath(null, new Dictionary<int, Link>()));
    }

    // ---------------------------------------------------------------- ranking

    [Fact]
    public void RankWebLinks_OnlyReturnsWebUrlLinksWithHttpUrls()
    {
        var links = new[]
        {
            Web(1, "Docs", "https://docs.example.com"),
            new LinkBuilder().WithId(2).WithName("Docs folder").WithType(LinkType.Folder).WithUrl(null).Build(),
            new LinkBuilder().WithId(3).WithName("Docs file").WithType(LinkType.FilePath).WithUrl("C:\\docs.txt").Build(),
            new LinkBuilder().WithId(4).WithName("Docs ftp").WithType(LinkType.WebUrl).WithUrl("ftp://docs").Build(),
        };

        var result = BrowserBridgeRules.RankWebLinks(links, "docs", 10);

        Assert.Equal(new[] { 1 }, result.Select(l => l.Id));
    }

    [Fact]
    public void RankWebLinks_NameMatchesOutrankUrlAndDescriptionMatches()
    {
        var links = new[]
        {
            Web(1, "Team wiki", "https://wiki.example.com", description: "github notes"),
            Web(2, "Source code", "https://github.com/acme"),
            Web(3, "GitHub", "https://github.com"),
            Web(4, "My github stars", "https://example.com/stars"),
            Web(5, "Forgithubbers", "https://example.com/fg"),
        };

        var ids = BrowserBridgeRules.RankWebLinks(links, "github", 10).Select(l => l.Id).ToList();

        // prefix (3) > word-start (4) > substring (5) > host (2) > description (1)
        Assert.Equal(new[] { 3, 4, 5, 2, 1 }, ids);
    }

    [Fact]
    public void RankWebLinks_EveryTokenMustMatch()
    {
        var links = new[]
        {
            Web(1, "GitHub pull requests", "https://github.com/pulls"),
            Web(2, "GitHub issues", "https://github.com/issues"),
        };

        var ids = BrowserBridgeRules.RankWebLinks(links, "git pull", 10).Select(l => l.Id);

        Assert.Equal(new[] { 1 }, ids);
    }

    [Fact]
    public void RankWebLinks_MatchesNotesAsLastResort()
    {
        var link = Web(1, "Board", "https://trello.com/b/1");
        link.Notes = "sprint planning";

        Assert.Single(BrowserBridgeRules.RankWebLinks(new[] { link }, "sprint", 10));
    }

    [Fact]
    public void RankWebLinks_FavoriteAndUsageBreakTies()
    {
        var plain = Web(1, "Mail", "https://mail.example.com");
        var used = Web(2, "Mail", "https://mail2.example.com");
        used.AccessCount = 50;
        var fav = Web(3, "Mail", "https://mail3.example.com");
        fav.IsFavorite = true;

        var ids = BrowserBridgeRules.RankWebLinks(new[] { plain, used, fav }, "mail", 10).Select(l => l.Id).ToList();

        Assert.Equal(1, ids.Last());
        Assert.Equal(3, ids.Count);
    }

    [Fact]
    public void RankWebLinks_EmptyQuery_FavoritesThenMostUsedThenRecent()
    {
        var old = Web(1, "Old", "https://a.com");
        old.LastAccessedAt = DateTime.UtcNow.AddDays(-10);
        var recent = Web(2, "Recent", "https://b.com");
        recent.LastAccessedAt = DateTime.UtcNow;
        var busy = Web(3, "Busy", "https://c.com");
        busy.AccessCount = 9;
        var fav = Web(4, "Fav", "https://d.com");
        fav.IsFavorite = true;

        var ids = BrowserBridgeRules.RankWebLinks(new[] { old, recent, busy, fav }, "   ", 3).Select(l => l.Id);

        Assert.Equal(new[] { 4, 3, 2 }, ids);
    }

    [Fact]
    public void RankWebLinks_RespectsLimit()
    {
        var links = Enumerable.Range(1, 20).Select(i => Web(i, $"Page {i}", $"https://p{i}.com"));
        Assert.Equal(5, BrowserBridgeRules.RankWebLinks(links, "page", 5).Count);
    }

    [Fact]
    public void Score_NoMatch_IsZero_AndNullFieldsAreSafe()
    {
        var link = new Link { Id = 1, Name = null!, Url = "https://x.com", Type = LinkType.WebUrl };
        Assert.Equal(0, BrowserBridgeRules.Score(link, new[] { "zzz" }));
        Assert.True(BrowserBridgeRules.Score(link, new[] { "x.com" }) > 0);
    }

    // ---------------------------------------------------------------- helpers

    private static Link Folder(int id, string name, int? parentId = null) =>
        new LinkBuilder().WithId(id).WithName(name).WithType(LinkType.Folder).WithUrl(null).WithParentId(parentId).Build();

    private static Link Web(int id, string name, string url, string? description = null) =>
        new LinkBuilder().WithId(id).WithName(name).WithUrl(url).WithDescription(description).Build();
}
