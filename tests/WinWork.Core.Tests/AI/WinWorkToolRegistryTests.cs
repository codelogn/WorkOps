using System.Text.Json;
using Moq;
using WinWork.Core.AI;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Tests.AI;

public class WinWorkToolRegistryTests
{
    private readonly Mock<ILinkService> _links = new(MockBehavior.Strict);
    private readonly Mock<ITagService> _tags = new(MockBehavior.Strict);
    private readonly Mock<IImportExportService> _export = new(MockBehavior.Strict);
    private readonly WinWorkToolRegistry _sut;

    public WinWorkToolRegistryTests()
    {
        _sut = new WinWorkToolRegistry(_links.Object, _tags.Object, _export.Object);
    }

    [Fact]
    public void GetToolDefinitions_IncludesCoreCrudTools()
    {
        var names = _sut.GetToolDefinitions().Select(t => t.Name).ToHashSet();
        Assert.Contains("create_link", names);
        Assert.Contains("delete_link", names);
        Assert.Contains("create_tag", names);
    }

    [Fact]
    public async Task ExecuteAsync_CreateLink_CallsLinkService()
    {
        using var args = JsonDocument.Parse("""{"name":"Docs","type":"WebUrl","url":"https://example.com"}""");
        _links.Setup(s => s.CreateLinkAsync(It.IsAny<Link>()))
            .ReturnsAsync((Link l) => { l.Id = 5; return l; });

        var result = await _sut.ExecuteAsync("create_link", args.RootElement);

        Assert.True(result.Success);
        _links.Verify(s => s.CreateLinkAsync(It.Is<Link>(l => l.Name == "Docs" && l.Type == LinkType.WebUrl)), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_SearchLinks_ReturnsMatches()
    {
        using var args = JsonDocument.Parse("""{"query":"git"}""");
        _links.Setup(s => s.SearchLinksAsync("git"))
            .ReturnsAsync(new[] { new Link { Id = 1, Name = "GitHub", Type = LinkType.WebUrl } });

        var result = await _sut.ExecuteAsync("search_links", args.RootElement);

        Assert.True(result.Success);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownTool_Fails()
    {
        using var args = JsonDocument.Parse("{}");
        var result = await _sut.ExecuteAsync("unknown_tool", args.RootElement);
        Assert.False(result.Success);
        Assert.Contains("Unknown tool", result.Error);
    }
}
