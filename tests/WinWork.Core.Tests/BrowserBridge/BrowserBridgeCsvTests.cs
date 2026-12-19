using WinWork.Core.BrowserBridge;
using WinWork.Core.Tests.Helpers;
using WinWork.Models;
using Xunit;

namespace WinWork.Core.Tests.BrowserBridge;

public class BrowserBridgeCsvTests
{
    private const string Header = "Name,URL,Description,Folder,Favorite,CreatedAt,UpdatedAt,LastOpenedAt,OpenCount";

    // ---------------------------------------------------------------- Field

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("line1\nline2", "\"line1\nline2\"")]
    [InlineData("cr\rhere", "\"cr\rhere\"")]
    [InlineData(" padded", "\" padded\"")]
    [InlineData("padded ", "\"padded \"")]
    [InlineData("https://x.com/?a=1,2", "\"https://x.com/?a=1,2\"")]
    public void Field_QuotesOnlyWhenNeeded(string? input, string expected) =>
        Assert.Equal(expected, BrowserBridgeCsv.Field(input));

    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("+1 trick", "'+1 trick")]
    [InlineData("-10% sale", "'-10% sale")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\tTabbed", "'\tTabbed")]
    [InlineData("\rCR", "\"'\rCR\"")]
    public void Field_NeutralisesFormulaTriggers(string input, string expected) =>
        Assert.Equal(expected, BrowserBridgeCsv.Field(input));

    [Fact]
    public void Field_FormulaCharInsideValue_IsLeftAlone() =>
        Assert.Equal("a=b", BrowserBridgeCsv.Field("a=b"));

    // ---------------------------------------------------------------- IsoUtc / FileName

    [Fact]
    public void IsoUtc_Null_IsEmpty() => Assert.Equal("", BrowserBridgeCsv.IsoUtc(null));

    [Fact]
    public void IsoUtc_UtcKind_FormatsAsIs() =>
        Assert.Equal("2026-12-17T08:30:05Z", BrowserBridgeCsv.IsoUtc(new DateTime(2026, 12, 17, 8, 30, 5, DateTimeKind.Utc)));

    [Fact]
    public void IsoUtc_UnspecifiedKind_IsTreatedAsStoredUtc() =>
        Assert.Equal("2026-12-17T08:30:05Z", BrowserBridgeCsv.IsoUtc(new DateTime(2026, 12, 17, 8, 30, 5, DateTimeKind.Unspecified)));

    [Fact]
    public void IsoUtc_LocalKind_IsConvertedToUtc()
    {
        var local = new DateTime(2026, 12, 17, 8, 30, 5, DateTimeKind.Local);
        var expected = local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        Assert.Equal(expected, BrowserBridgeCsv.IsoUtc(local));
    }

    [Fact]
    public void FileName_UsesLocalDate() =>
        Assert.Equal("workops-bookmarks-2026-01-05.csv", BrowserBridgeCsv.FileName(new DateTime(2026, 1, 5, 23, 59, 0)));

    // ---------------------------------------------------------------- Build

    [Fact]
    public void Build_NoLinks_IsHeaderOnly()
    {
        var csv = BrowserBridgeCsv.Build(Array.Empty<Link>(), out var count);
        Assert.Equal(Header + "\r\n", csv);
        Assert.Equal(0, count);
    }

    [Fact]
    public void Build_IncludesOnlyHttpWebLinks()
    {
        var links = new[]
        {
            Folder(1, "Work"),
            Web(2, "Site", "https://site.com", parentId: 1),
            Web(3, "Local file", "file:///c:/x.txt"),
            new LinkBuilder().WithId(4).WithName("App").WithType(LinkType.Application).WithUrl("https://not-a-web-link.com").Build(),
            Web(5, "No url", null),
        };

        var csv = BrowserBridgeCsv.Build(links, out var count);

        Assert.Equal(1, count);
        var lines = Lines(csv);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("Site,https://site.com,", lines[1]);
    }

    [Fact]
    public void Build_WritesEveryColumn()
    {
        var link = Web(2, "GitHub", "https://github.com", parentId: 1, description: "Code, hosting");
        link.IsFavorite = true;
        link.CreatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        link.UpdatedAt = new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        link.LastAccessedAt = null;
        link.AccessCount = 7;

        var csv = BrowserBridgeCsv.Build(new[] { Folder(1, "Work"), link }, out _);

        Assert.Equal(
            "GitHub,https://github.com,\"Code, hosting\",Work,Yes,2026-01-02T03:04:05Z,2026-02-03T04:05:06Z,,7",
            Lines(csv)[1]);
    }

    [Fact]
    public void Build_NotFavorite_WritesNo()
    {
        var csv = BrowserBridgeCsv.Build(new[] { Web(1, "A", "https://a.com") }, out _);
        Assert.Contains(",No,", Lines(csv)[1]);
    }

    [Fact]
    public void Build_OrdersByFolderPathThenSortOrderThenName()
    {
        var links = new[]
        {
            Folder(1, "b-folder"),
            Folder(2, "A-folder"),
            Folder(3, "Sub", parentId: 2),
            Web(10, "zeta", "https://z.com", parentId: 1, sortOrder: 0),
            Web(11, "second", "https://s.com", parentId: 2, sortOrder: 2),
            Web(12, "first", "https://f.com", parentId: 2, sortOrder: 1),
            Web(13, "beta", "https://b.com", parentId: 3, sortOrder: 0),
            Web(14, "alpha", "https://a.com", parentId: 3, sortOrder: 0),
            Web(15, "root", "https://r.com", parentId: null),
        };

        var csv = BrowserBridgeCsv.Build(links, out var count);

        Assert.Equal(6, count);
        var names = Lines(csv).Skip(1).Select(l => l.Split(',')[0]).ToArray();
        Assert.Equal(new[] { "root", "first", "second", "alpha", "beta", "zeta" }, names);
        Assert.Contains("A-folder / Sub", csv);
    }

    [Fact]
    public void Build_DuplicateFolderIds_DoNotThrow()
    {
        var links = new[] { Folder(1, "Work"), Folder(1, "Work copy"), Web(2, "A", "https://a.com", parentId: 1) };
        var csv = BrowserBridgeCsv.Build(links, out var count);
        Assert.Equal(1, count);
        Assert.Contains(",Work,", csv);
    }

    [Fact]
    public void Build_UsesCrLfLineEndings()
    {
        var csv = BrowserBridgeCsv.Build(new[] { Web(1, "A", "https://a.com") }, out _);
        Assert.EndsWith("\r\n", csv);
        Assert.Equal(2, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
    }

    private static string[] Lines(string csv) => csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private static Link Folder(int id, string name, int? parentId = null) =>
        new LinkBuilder().WithId(id).WithName(name).WithType(LinkType.Folder).WithUrl(null).WithParentId(parentId).Build();

    private static Link Web(int id, string name, string? url, int? parentId = null, string? description = null, int sortOrder = 0) =>
        new LinkBuilder().WithId(id).WithName(name).WithUrl(url).WithParentId(parentId)
            .WithDescription(description).WithSortOrder(sortOrder).Build();
}
