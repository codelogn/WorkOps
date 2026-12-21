using System.Text.Json;
using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class WorkOpsDataExchangeTests
{
    [Fact]
    public void BuildExportJson_UsesWindowsFormat_AndCarriesEveryConfig_ButNoSecrets()
    {
        var tag = new Tag { Id = 3, Name = "infra", Color = "#112233" };
        var server = new Link
        {
            Id = 1, Name = "Prod", Type = LinkType.Server, ServerConfigJson = "{\"host\":\"prod\"}",
            WhiteboardConfigJson = "{}", StickyNoteColor = "#FFF59D", Priority = 2
        };
        server.LinkTags.Add(new LinkTag { LinkId = 1, TagId = 3, Tag = tag });
        var nav = new HotNav { Id = 4, Name = "Code" };
        nav.Roots.Add(new HotNavRoot { Path = "/src", SortOrder = 0 });
        var json = WorkOpsDataExchange.BuildExportJson([server], [tag], [nav],
            [new AppSettings { Key = "Weather.City", Value = "Houston" }, new AppSettings { Key = "Ai.ApiKey", Value = "secret" }]);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("2.0", root.GetProperty("version").GetString());
        Assert.Equal("WorkOps", root.GetProperty("application").GetString());
        var link = root.GetProperty("links")[0];
        Assert.Equal("Server", link.GetProperty("type").GetString());
        Assert.Equal("{\"host\":\"prod\"}", link.GetProperty("serverConfigJson").GetString());
        Assert.Equal(3, link.GetProperty("tagIds")[0].GetInt32());
        Assert.Equal("/src", root.GetProperty("hotNavs")[0].GetProperty("roots")[0].GetProperty("path").GetString());
        Assert.Equal(1, root.GetProperty("settings").GetArrayLength());
        Assert.DoesNotContain("secret", json);
    }

    [Fact]
    public void ReadLink_RoundTripsExportedLink()
    {
        var original = new Link
        {
            Name = "Sheet", Type = LinkType.Spreadsheet, SpreadsheetConfigJson = "{\"sheets\":[]}", SpreadsheetSearchText = "rent",
            IsFavorite = true, StartAt = new DateTime(2027, 1, 2, 3, 4, 5, DateTimeKind.Utc), StickyNoteFontSize = 18, MinutesInterval = 15
        };
        using var doc = JsonDocument.Parse(WorkOpsDataExchange.BuildExportJson([original], [], [], []));
        var read = WorkOpsDataExchange.ReadLink(doc.RootElement.GetProperty("links")[0]);
        Assert.Equal(LinkType.Spreadsheet, read.Type);
        Assert.Equal(original.SpreadsheetConfigJson, read.SpreadsheetConfigJson);
        Assert.Equal("rent", read.SpreadsheetSearchText);
        Assert.True(read.IsFavorite);
        Assert.Equal(original.StartAt, read.StartAt);
        Assert.Equal(18, read.StickyNoteFontSize);
        Assert.Equal(15, read.MinutesInterval);
    }

    [Theory]
    [InlineData("""{"name":"A","linkType":"document"}""", LinkType.FilePath)]
    [InlineData("""{"title":"A","linkType":"website"}""", LinkType.WebUrl)]
    [InlineData("""{"name":"A","type":"terminals"}""", LinkType.Terminals)]
    [InlineData("""{"name":"A","type":17}""", LinkType.Server)]
    [InlineData("""{"name":"A","type":"NotAType"}""", LinkType.Folder)]
    public void ReadLink_AcceptsOlderAndNumericTypes(string json, LinkType expected)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(expected, WorkOpsDataExchange.ReadLink(doc.RootElement).Type);
    }

    [Fact]
    public void UniqueName_AddsTheFirstFreeNumber()
    {
        var taken = new HashSet<(string, LinkType)> { ("Docs", LinkType.WebUrl), ("Docs (2)", LinkType.WebUrl) };
        Assert.Equal("Docs (3)", WorkOpsDataExchange.UniqueName("Docs", LinkType.WebUrl, taken));
        Assert.Equal("Docs", WorkOpsDataExchange.UniqueName("Docs", LinkType.Folder, taken));
    }

    [Theory]
    [InlineData("PeerSync.ApiKeyHash", true)][InlineData("Credentials.Default", true)][InlineData("", true)]
    [InlineData("BackgroundOpacity", false)]
    public void IsPrivateSettingKey(string key, bool expected) => Assert.Equal(expected, WorkOpsDataExchange.IsPrivateSettingKey(key));
}
