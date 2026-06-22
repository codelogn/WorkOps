using System.Text.Json;
using WinWork.Core.AI;
using WinWork.Models;

namespace WinWork.Core.Tests.AI;

public class LinkToolMapperTests
{
    [Theory]
    [InlineData(LinkType.Folder)]
    [InlineData(LinkType.WebUrl)]
    [InlineData(LinkType.Terminal)]
    [InlineData(LinkType.ToDo)]
    [InlineData(LinkType.StickyNote)]
    [InlineData(LinkType.EventAutomation)]
    [InlineData(LinkType.WebService)]
    [InlineData(LinkType.Terminals)]
    [InlineData(LinkType.Server)]
    public void CreateFromArgs_SetsType(LinkType type)
    {
        var json = $$"""{"name":"Test","type":"{{type}}"}""";
        using var doc = JsonDocument.Parse(json);
        var link = LinkToolMapper.CreateFromArgs(doc.RootElement);
        Assert.Equal(type, link.Type);
        Assert.Equal("Test", link.Name);
    }

    [Fact]
    public void ApplyArgs_SetsTerminalCommand()
    {
        var link = new Link { Name = "Run", Type = LinkType.Terminal };
        using var doc = JsonDocument.Parse("""{"command":"Get-Process","terminalType":"PowerShell"}""");
        LinkToolMapper.ApplyArgs(link, doc.RootElement);
        Assert.Equal("Get-Process", link.Command);
        Assert.Equal("PowerShell", link.TerminalType);
    }

    [Fact]
    public void ApplyArgs_ValidatesJsonBlob()
    {
        var link = new Link { Name = "Svc", Type = LinkType.WebService };
        using var doc = JsonDocument.Parse("""{"webServiceConfigJson":"{\"method\":\"GET\"}"}""");
        LinkToolMapper.ApplyArgs(link, doc.RootElement);
        Assert.Contains("GET", link.WebServiceConfigJson);
    }

    [Fact]
    public void ApplyArgs_InvalidJsonBlob_Throws()
    {
        var link = new Link { Name = "Svc", Type = LinkType.WebService };
        using var doc = JsonDocument.Parse("""{"webServiceConfigJson":"not-json"}""");
        Assert.Throws<ArgumentException>(() => LinkToolMapper.ApplyArgs(link, doc.RootElement));
    }

    [Fact]
    public void CreateFromArgs_DefaultsToWebUrl_WhenTypeMissing()
    {
        using var doc = JsonDocument.Parse("""{"name":"Default"}""");
        var link = LinkToolMapper.CreateFromArgs(doc.RootElement);
        Assert.Equal(LinkType.WebUrl, link.Type);
    }
}
