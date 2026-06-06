using WinWork.Core.Services;
using WinWork.Core.Tests.Helpers;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class ContentFetcherTests
{
    private readonly ContentFetcher _sut = new();

    // ── CanFetch ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(LinkType.WebUrl)]
    [InlineData(LinkType.WebView)]
    [InlineData(LinkType.FilePath)]
    [InlineData(LinkType.Notes)]
    [InlineData(LinkType.StickyNote)]
    public void CanFetch_FetchableType_ReturnsTrue(LinkType type)
    {
        Assert.True(_sut.CanFetch(type));
    }

    [Theory]
    [InlineData(LinkType.Folder)]
    [InlineData(LinkType.Terminal)]
    [InlineData(LinkType.Application)]
    [InlineData(LinkType.ToDo)]
    [InlineData(LinkType.Time)]
    [InlineData(LinkType.Slideshow)]
    [InlineData(LinkType.EventAutomation)]
    [InlineData(LinkType.Terminals)]
    public void CanFetch_NonFetchableType_ReturnsFalse(LinkType type)
    {
        Assert.False(_sut.CanFetch(type));
    }

    // ── FetchAsync ────────────────────────────────────────────────────────────

    [Fact]
    public async Task FetchAsync_NotesLink_ReturnsNotesText()
    {
        var link = new LinkBuilder()
            .WithType(LinkType.Notes)
            .WithNotes("My notes content")
            .Build();

        var result = await _sut.FetchAsync(link);
        Assert.Equal("My notes content", result);
    }

    [Fact]
    public async Task FetchAsync_StickyNoteLink_ReturnsNotesText()
    {
        var link = new LinkBuilder()
            .WithType(LinkType.StickyNote)
            .WithNotes("Sticky note text")
            .Build();

        var result = await _sut.FetchAsync(link);
        Assert.Equal("Sticky note text", result);
    }

    [Fact]
    public async Task FetchAsync_NotesLinkWithNullNotes_ReturnsNull()
    {
        var link = new LinkBuilder()
            .WithType(LinkType.Notes)
            .WithNotes(null)
            .Build();

        var result = await _sut.FetchAsync(link);
        Assert.Null(result);
    }

    [Fact]
    public async Task FetchAsync_FolderType_ReturnsNull()
    {
        var link = new LinkBuilder().WithType(LinkType.Folder).Build();
        var result = await _sut.FetchAsync(link);
        Assert.Null(result);
    }

    [Fact]
    public async Task FetchAsync_TerminalType_ReturnsNull()
    {
        var link = new LinkBuilder().WithType(LinkType.Terminal).WithCommand("dir").Build();
        var result = await _sut.FetchAsync(link);
        Assert.Null(result);
    }

    [Fact]
    public async Task FetchAsync_FilePathWithNonExistentFile_ReturnsNull()
    {
        var link = new LinkBuilder()
            .WithType(LinkType.FilePath)
            .WithUrl(@"C:\does_not_exist_abc123.txt")
            .Build();

        var result = await _sut.FetchAsync(link);
        Assert.Null(result);
    }

    [Fact]
    public async Task FetchAsync_WebUrlWithInvalidScheme_ReturnsNull()
    {
        var link = new LinkBuilder()
            .WithType(LinkType.WebUrl)
            .WithUrl("ftp://example.com/file.txt")
            .Build();

        var result = await _sut.FetchAsync(link);
        Assert.Null(result);
    }
}
