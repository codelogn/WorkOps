using Moq;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class QuickNoteServiceTests
{
    private readonly Mock<ILinkService> _links = new(MockBehavior.Strict);
    private readonly List<Link> _created = new();
    private readonly List<Link> _roots = new();
    private readonly QuickNoteService _sut;

    public QuickNoteServiceTests()
    {
        _links.Setup(l => l.GetRootLinksAsync()).ReturnsAsync(() => _roots.ToArray());
        _links.Setup(l => l.GetMaxSortOrderAsync(It.IsAny<int?>())).ReturnsAsync(4);
        _links.Setup(l => l.CreateLinkAsync(It.IsAny<Link>())).ReturnsAsync((Link link) =>
        {
            link.Id = 100 + _created.Count;
            _created.Add(link);
            if (link.ParentId == null) _roots.Add(link);
            return link;
        });
        _sut = new QuickNoteService(_links.Object, new FixedClock());
    }

    [Fact]
    public async Task SaveAsync_MissingFolder_CreatesRootFolderAndSearchableStickyNote()
    {
        const string content = "  First line  \r\n**Keep Markdown**\n";
        var note = await _sut.SaveAsync(content);

        var folder = _created[0];
        Assert.Equal("Quick Notes", folder.Name);
        Assert.Equal(LinkType.Folder, folder.Type);
        Assert.Null(folder.ParentId);
        Assert.Equal(5, folder.SortOrder);
        Assert.Equal(LinkType.StickyNote, note.Type);
        Assert.Equal(13, (int)note.Type);
        Assert.Equal(folder.Id, note.ParentId);
        Assert.Equal(5, note.SortOrder);
        Assert.Equal(content, note.Notes);
        Assert.Equal(content, note.NotesSearchText);
        Assert.Equal("First line · 2026-12-19 10:11:12", note.Name);
    }

    [Fact]
    public async Task SaveAsync_ExistingFolder_ReusesCaseInsensitiveRootFolder()
    {
        _roots.Add(new Link { Id = 9, Name = "quick notes", Type = LinkType.Folder });
        var note = await _sut.SaveAsync("note");
        Assert.Equal(9, note.ParentId);
        Assert.Single(_created);
        _links.Verify(l => l.GetMaxSortOrderAsync(null), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_NameCollisionWithNonFolder_DoesNotUseItAsParent()
    {
        _roots.Add(new Link { Id = 9, Name = "Quick Notes", Type = LinkType.StickyNote });
        var note = await _sut.SaveAsync("note");
        Assert.NotEqual(9, note.ParentId);
        Assert.Equal(2, _created.Count);
    }

    [Fact]
    public async Task SaveAsync_RepeatedSaves_CreatesNewNotesNotUpdates()
    {
        var first = await _sut.SaveAsync("same text");
        var second = await _sut.SaveAsync("same text");
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(first.ParentId, second.ParentId);
        Assert.Single(_created, l => l.Type == LinkType.Folder);
    }

    [Fact]
    public async Task SaveAsync_ConcurrentSaves_CreatesOnlyOneFolder()
    {
        var notes = await Task.WhenAll(_sut.SaveAsync("one"), _sut.SaveAsync("two"));
        Assert.Equal(notes[0].ParentId, notes[1].ParentId);
        Assert.Single(_created, l => l.Type == LinkType.Folder);
    }

    [Fact]
    public async Task SaveAsync_FolderDeleted_RecreatesItInsteadOfUsingStaleId()
    {
        var first = await _sut.SaveAsync("one");
        _roots.Clear();
        var second = await _sut.SaveAsync("two");
        Assert.NotEqual(first.ParentId, second.ParentId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n ")]
    public async Task SaveAsync_BlankInput_RejectsWithoutDatabaseCalls(string? content)
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _sut.SaveAsync(content!));
        _links.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaveAsync_LeadingBlankLines_UsesFirstNonblankLine()
    {
        var note = await _sut.SaveAsync("\r\n  \n   Actual title\r\nbody");
        Assert.Equal("Actual title · 2026-12-19 10:11:12", note.Name);
    }

    [Theory]
    [InlineData(80)]
    [InlineData(81)]
    public async Task SaveAsync_LongFirstLine_BoundsTitleWithoutTruncatingBody(int length)
    {
        var content = new string('x', length);
        var note = await _sut.SaveAsync(content);
        Assert.Equal(new string('x', 80) + " · 2026-12-19 10:11:12", note.Name);
        Assert.Equal(content, note.Notes);
    }

    [Fact]
    public async Task SaveAsync_CreateFails_PropagatesAndAllowsRetry()
    {
        _roots.Add(new Link { Id = 9, Name = "Quick Notes", Type = LinkType.Folder });
        _links.SetupSequence(l => l.CreateLinkAsync(It.IsAny<Link>()))
            .ThrowsAsync(new InvalidOperationException("database unavailable"))
            .ReturnsAsync(new Link { Id = 10, Notes = "retry" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.SaveAsync("retry"));
        var note = await _sut.SaveAsync("retry");
        Assert.Equal(10, note.Id);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 19, 10, 11, 12, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
