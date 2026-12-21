using Moq;
using WinWork.Core.Services;
using WinWork.Core.Tests.Helpers;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class LinkServiceTests
{
    private readonly Mock<ILinkRepository> _repo = new(MockBehavior.Strict);
    private readonly Mock<ILinkOpenerService> _opener = new(MockBehavior.Strict);
    private readonly LinkService _sut;

    public LinkServiceTests() => _sut = new LinkService(_repo.Object, _opener.Object);

    // ── SearchLinksAsync ───────────────────────────────────────────────────────

    [Fact]
    public async Task SearchLinksAsync_EmptyTerm_ReturnsEmptyWithoutCallingRepo()
    {
        var result = await _sut.SearchLinksAsync("");
        Assert.Empty(result);
    }

    [Fact]
    public async Task SearchLinksAsync_WhitespaceTerm_ReturnsEmptyWithoutCallingRepo()
    {
        var result = await _sut.SearchLinksAsync("   ");
        Assert.Empty(result);
    }

    [Fact]
    public async Task SearchLinksAsync_ValidTerm_CallsRepoWithTrimmedTerm()
    {
        _repo.Setup(r => r.SearchAsync("hello")).ReturnsAsync(Array.Empty<Link>());
        await _sut.SearchLinksAsync("  hello  ");
        _repo.Verify(r => r.SearchAsync("hello"), Times.Once);
    }

    // ── ValidateLinkAsync ──────────────────────────────────────────────────────

    [Fact]
    public async Task ValidateLinkAsync_NullLink_ReturnsFalse()
    {
        Assert.False(await _sut.ValidateLinkAsync(null!));
    }

    [Fact]
    public async Task ValidateLinkAsync_EmptyName_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("").Build();
        Assert.False(await _sut.ValidateLinkAsync(link));
    }

    [Fact]
    public async Task ValidateLinkAsync_FolderType_NoUrlRequired_ReturnsTrue()
    {
        var link = new LinkBuilder().WithType(LinkType.Folder).WithName("MyFolder").WithUrl(null).Build();
        Assert.True(await _sut.ValidateLinkAsync(link));
    }

    [Fact]
    public async Task ValidateLinkAsync_ServerType_NoUrlRequired_ReturnsTrue()
    {
        // Server items keep host/port/user in ServerConfigJson; Url stays empty.
        var link = new LinkBuilder().WithType(LinkType.Server).WithName("Prod").WithUrl(null).Build();
        link.ServerConfigJson = new ServerConfig { Host = "prod", Port = 22 }.ToJson();
        Assert.True(await _sut.ValidateLinkAsync(link));
    }

    [Fact]
    public async Task CreateLinkAsync_ServerType_WithoutUrl_IsCreated()
    {
        var link = new LinkBuilder().WithType(LinkType.Server).WithName("Prod").WithUrl(null).Build();
        _repo.Setup(r => r.CreateAsync(link)).ReturnsAsync(link);
        Assert.Same(link, await _sut.CreateLinkAsync(link));
    }

    [Fact]
    public async Task ValidateLinkAsync_TerminalType_WithCommand_ReturnsTrue()
    {
        var link = new LinkBuilder().WithType(LinkType.Terminal).WithName("MyTerminal").WithCommand("dir").Build();
        Assert.True(await _sut.ValidateLinkAsync(link));
    }

    [Fact]
    public async Task ValidateLinkAsync_TerminalType_EmptyCommand_ReturnsFalse()
    {
        var link = new LinkBuilder().WithType(LinkType.Terminal).WithName("MyTerminal").WithCommand(null).Build();
        Assert.False(await _sut.ValidateLinkAsync(link));
    }

    [Fact]
    public async Task ValidateLinkAsync_WebUrlType_EmptyUrl_ReturnsFalse()
    {
        var link = new LinkBuilder().WithType(LinkType.WebUrl).WithName("MyUrl").WithUrl("").Build();
        Assert.False(await _sut.ValidateLinkAsync(link));
    }

    [Fact]
    public async Task ValidateLinkAsync_WebUrlType_ValidUrl_CallsOpenerValidate()
    {
        _opener.Setup(o => o.ValidateLink("https://example.com", LinkType.WebUrl)).Returns(true);
        var link = new LinkBuilder().WithType(LinkType.WebUrl).WithName("MyUrl").WithUrl("https://example.com").Build();
        Assert.True(await _sut.ValidateLinkAsync(link));
        _opener.Verify(o => o.ValidateLink("https://example.com", LinkType.WebUrl), Times.Once);
    }

    [Fact]
    public async Task ValidateLinkAsync_NotesType_NoUrlRequired_ReturnsTrue()
    {
        var link = new LinkBuilder().WithType(LinkType.Notes).WithName("MyNote").WithUrl(null).Build();
        Assert.True(await _sut.ValidateLinkAsync(link));
    }

    [Fact]
    public async Task ValidateLinkAsync_WhiteboardType_NoUrlRequired_ReturnsTrue()
    {
        var link = new LinkBuilder().WithType(LinkType.Whiteboard).WithName("MyBoard").WithUrl(null).Build();
        Assert.True(await _sut.ValidateLinkAsync(link));
    }

    // ── CreateLinkAsync ────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateLinkAsync_InvalidLink_ThrowsArgumentException()
    {
        var link = new LinkBuilder().WithName("").Build();
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.CreateLinkAsync(link));
    }

    [Fact]
    public async Task CreateLinkAsync_WebUrlWithoutUrl_ThrowsArgumentException()
    {
        var link = new LinkBuilder().WithType(LinkType.WebUrl).WithName("Test").WithUrl("").Build();
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.CreateLinkAsync(link));
    }

    [Fact]
    public async Task CreateLinkAsync_TerminalWithoutCommand_ThrowsArgumentException()
    {
        var link = new LinkBuilder().WithType(LinkType.Terminal).WithName("Test").WithCommand(null).Build();
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.CreateLinkAsync(link));
    }

    [Fact]
    public async Task CreateLinkAsync_FolderLink_CreatesSuccessfully()
    {
        var link = new LinkBuilder().WithType(LinkType.Folder).WithName("MyFolder").WithUrl(null).Build();
        _repo.Setup(r => r.CreateAsync(link)).ReturnsAsync(link);
        var result = await _sut.CreateLinkAsync(link);
        Assert.Equal("MyFolder", result.Name);
    }

    [Fact]
    public async Task CreateLinkAsync_TerminalWithCommand_CreatesSuccessfully()
    {
        var link = new LinkBuilder().WithType(LinkType.Terminal).WithName("MyTerminal").WithCommand("ls").Build();
        _repo.Setup(r => r.CreateAsync(link)).ReturnsAsync(link);
        var result = await _sut.CreateLinkAsync(link);
        Assert.Equal("MyTerminal", result.Name);
    }

    [Fact]
    public async Task CreateLinkAsync_WebUrlWithValidUrl_CreatesSuccessfully()
    {
        _opener.Setup(o => o.ValidateLink("https://example.com", LinkType.WebUrl)).Returns(true);
        var link = new LinkBuilder().WithType(LinkType.WebUrl).WithName("TestUrl").WithUrl("https://example.com").Build();
        _repo.Setup(r => r.CreateAsync(link)).ReturnsAsync(link);
        var result = await _sut.CreateLinkAsync(link);
        Assert.Equal("TestUrl", result.Name);
    }

    [Fact]
    public async Task CreateLinkAsync_WhiteboardWithoutUrl_CreatesSuccessfully()
    {
        var link = new LinkBuilder().WithType(LinkType.Whiteboard).WithName("MyBoard").WithUrl(null).Build();
        _repo.Setup(r => r.CreateAsync(link)).ReturnsAsync(link);
        var result = await _sut.CreateLinkAsync(link);
        Assert.Equal("MyBoard", result.Name);
    }

    [Fact]
    public async Task UpdateLinkAsync_WhiteboardWithoutUrl_UpdatesSuccessfully()
    {
        var link = new LinkBuilder().WithId(5).WithType(LinkType.Whiteboard).WithName("MyBoard").WithUrl(null).Build();
        link.WhiteboardConfigJson = new WhiteboardConfig { ExcalidrawData = "{\"elements\":[]}" }.ToJson();
        _repo.Setup(r => r.GetByIdAsync(5)).ReturnsAsync(link);
        _repo.Setup(r => r.UpdateAsync(link)).ReturnsAsync(link);
        var result = await _sut.UpdateLinkAsync(link);
        Assert.NotNull(result.WhiteboardConfigJson);
        _repo.Verify(r => r.UpdateAsync(link), Times.Once);
    }

    // ── UpdateLinkAsync ────────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateLinkAsync_NonExistentId_ThrowsInvalidOperationException()
    {
        _opener.Setup(o => o.ValidateLink("https://example.com", LinkType.WebUrl)).Returns(true);
        var link = new LinkBuilder().WithId(99).WithType(LinkType.WebUrl).WithName("Test").WithUrl("https://example.com").Build();
        _repo.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((Link?)null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.UpdateLinkAsync(link));
    }

    [Fact]
    public async Task UpdateLinkAsync_ExistingLink_CallsRepoUpdate()
    {
        var link = new LinkBuilder().WithId(1).WithType(LinkType.Folder).WithName("Updated").WithUrl(null).Build();
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(link);
        _repo.Setup(r => r.UpdateAsync(link)).ReturnsAsync(link);
        var result = await _sut.UpdateLinkAsync(link);
        Assert.Equal("Updated", result.Name);
        _repo.Verify(r => r.UpdateAsync(link), Times.Once);
    }

    // ── DeleteLinkRecursiveAsync ───────────────────────────────────────────────

    [Fact]
    public async Task DeleteLinkRecursiveAsync_NonExistentLink_ReturnsEmptyList()
    {
        _repo.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((Link?)null);
        var result = await _sut.DeleteLinkRecursiveAsync(99);
        Assert.Empty(result);
    }

    [Fact]
    public async Task DeleteLinkRecursiveAsync_LeafLink_ReturnsOneItem()
    {
        var link = new LinkBuilder().WithId(1).WithName("Leaf").WithType(LinkType.WebUrl).Build();
        link.Children = new List<Link>();
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(link);
        _repo.Setup(r => r.DeleteAsync(1)).ReturnsAsync(true);

        var result = await _sut.DeleteLinkRecursiveAsync(1);
        Assert.Single(result);
        Assert.Equal("Leaf", result[0].Name);
    }

    [Fact]
    public async Task DeleteLinkRecursiveAsync_FolderWithChildren_RecursivelyDeletesAll()
    {
        var child = new LinkBuilder().WithId(2).WithName("Child").WithType(LinkType.WebUrl).Build();
        child.Children = new List<Link>();

        var parent = new LinkBuilder().WithId(1).WithName("Parent").WithType(LinkType.Folder).Build();
        parent.Children = new List<Link> { child };

        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(parent);
        _repo.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(child);
        _repo.Setup(r => r.DeleteAsync(It.IsAny<int>())).ReturnsAsync(true);

        var result = await _sut.DeleteLinkRecursiveAsync(1);
        Assert.Equal(2, result.Count);
    }

    // ── MoveLinkAsync ──────────────────────────────────────────────────────────

    [Fact]
    public async Task MoveLinkAsync_NonExistentParent_ThrowsArgumentException()
    {
        _repo.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((Link?)null);
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.MoveLinkAsync(1, 99, 0));
    }

    [Fact]
    public async Task MoveLinkAsync_FolderIntoDescendant_ThrowsInvalidOperationException()
    {
        var folder = new LinkBuilder().WithId(1).WithType(LinkType.Folder).Build();
        var child = new LinkBuilder().WithId(2).WithType(LinkType.Folder).WithParentId(1).Build();

        _repo.Setup(r => r.GetByIdAsync(2)).ReturnsAsync(child);
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(folder);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.MoveLinkAsync(1, 2, 0));
    }

    [Fact]
    public async Task MoveLinkAsync_ToValidParent_Succeeds()
    {
        var link = new LinkBuilder().WithId(1).WithType(LinkType.WebUrl).Build();
        var newParent = new LinkBuilder().WithId(3).WithType(LinkType.Folder).Build();

        _repo.Setup(r => r.GetByIdAsync(3)).ReturnsAsync(newParent);
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(link);
        _repo.Setup(r => r.MoveAsync(1, 3, 0)).ReturnsAsync(true);

        var result = await _sut.MoveLinkAsync(1, 3, 0);
        Assert.True(result);
    }

    // ── DuplicateLinkAsync ─────────────────────────────────────────────────────

    [Fact]
    public async Task DuplicateLinkAsync_NonExistentSource_ThrowsArgumentException()
    {
        _repo.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((Link?)null);
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.DuplicateLinkAsync(99, null));
    }

    [Fact]
    public async Task DuplicateLinkAsync_NonExistentParent_ThrowsArgumentException()
    {
        var source = new LinkBuilder().WithId(1).WithType(LinkType.WebUrl).Build();
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(source);
        _repo.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((Link?)null);

        await Assert.ThrowsAsync<ArgumentException>(() => _sut.DuplicateLinkAsync(1, 99));
    }

    [Fact]
    public async Task DuplicateLinkAsync_SingleLink_CreatesCopyWithSuffixAndAppendedSortOrder()
    {
        var source = new LinkBuilder().WithId(1).WithName("My Site").WithType(LinkType.WebUrl)
            .WithUrl("https://example.com").Build();

        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(source);
        _repo.Setup(r => r.GetMaxSortOrderAsync(null)).ReturnsAsync(4);
        _repo.Setup(r => r.GetChildrenAsync(1)).ReturnsAsync(Array.Empty<Link>());

        Link? created = null;
        _repo.Setup(r => r.CreateAsync(It.IsAny<Link>()))
            .ReturnsAsync((Link l) => { l.Id = 10; created = l; return l; });

        var result = await _sut.DuplicateLinkAsync(1, null);

        Assert.Equal(10, result.Id);
        Assert.NotNull(created);
        Assert.Equal("My Site (Copy)", created!.Name);
        Assert.Equal("https://example.com", created.Url);
        Assert.Null(created.ParentId);
        Assert.Equal(5, created.SortOrder); // max (4) + 1
        Assert.NotSame(source, created); // a distinct instance, not the original
        Assert.Equal("My Site", source.Name); // original name untouched
        _repo.Verify(r => r.CreateAsync(It.IsAny<Link>()), Times.Once);
    }

    [Fact]
    public async Task DuplicateLinkAsync_FolderWithChildren_DeepClonesSubtree()
    {
        var folder = new LinkBuilder().WithId(1).WithName("Folder").WithType(LinkType.Folder).WithUrl(null).Build();
        var childA = new LinkBuilder().WithId(2).WithName("A").WithType(LinkType.WebUrl).WithParentId(1).WithSortOrder(0).Build();
        var childB = new LinkBuilder().WithId(3).WithName("B").WithType(LinkType.WebUrl).WithParentId(1).WithSortOrder(1).Build();
        var targetParent = new LinkBuilder().WithId(7).WithType(LinkType.Folder).WithUrl(null).Build();

        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(folder);
        _repo.Setup(r => r.GetByIdAsync(7)).ReturnsAsync(targetParent);
        _repo.Setup(r => r.GetMaxSortOrderAsync(7)).ReturnsAsync(-1);
        _repo.Setup(r => r.GetChildrenAsync(1)).ReturnsAsync(new[] { childA, childB });
        _repo.Setup(r => r.GetChildrenAsync(2)).ReturnsAsync(Array.Empty<Link>());
        _repo.Setup(r => r.GetChildrenAsync(3)).ReturnsAsync(Array.Empty<Link>());

        var created = new List<Link>();
        var nextId = 100;
        _repo.Setup(r => r.CreateAsync(It.IsAny<Link>()))
            .ReturnsAsync((Link l) => { l.Id = nextId++; created.Add(l); return l; });

        var result = await _sut.DuplicateLinkAsync(1, 7);

        // One copy for the folder + one per child = 3 creates.
        Assert.Equal(3, created.Count);

        var folderCopy = created[0];
        Assert.Equal("Folder (Copy)", folderCopy.Name);
        Assert.Equal(7, folderCopy.ParentId);
        Assert.Equal(result.Id, folderCopy.Id);

        // Children keep their names and are re-parented under the new folder copy.
        var childCopies = created.Skip(1).ToList();
        Assert.All(childCopies, c => Assert.Equal(folderCopy.Id, c.ParentId));
        Assert.Contains(childCopies, c => c.Name == "A");
        Assert.Contains(childCopies, c => c.Name == "B");
    }

    [Fact]
    public async Task DuplicateLinkAsync_CopiesWhiteboardSpreadsheetPriorityAndNoteSearchText()
    {
        var source = new LinkBuilder().WithId(1).WithName("Board").WithType(LinkType.Whiteboard).WithUrl(null).Build();
        source.WhiteboardConfigJson = "{\"excalidrawData\":\"{}\"}";
        source.WhiteboardSearchText = "launch";
        source.SpreadsheetConfigJson = "{\"sheets\":[]}";
        source.SpreadsheetSearchText = "rent";
        source.Priority = 2;
        source.NotesSearchText = "plain";
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(source);
        _repo.Setup(r => r.GetMaxSortOrderAsync(null)).ReturnsAsync(0);
        _repo.Setup(r => r.GetChildrenAsync(1)).ReturnsAsync(Array.Empty<Link>());
        Link? created = null;
        _repo.Setup(r => r.CreateAsync(It.IsAny<Link>())).ReturnsAsync((Link l) => { l.Id = 9; created = l; return l; });

        await _sut.DuplicateLinkAsync(1, null);

        Assert.Equal(source.WhiteboardConfigJson, created!.WhiteboardConfigJson);
        Assert.Equal("launch", created.WhiteboardSearchText);
        Assert.Equal(source.SpreadsheetConfigJson, created.SpreadsheetConfigJson);
        Assert.Equal("rent", created.SpreadsheetSearchText);
        Assert.Equal(2, created.Priority);
        Assert.Equal("plain", created.NotesSearchText);
    }

    // ── OpenLinkAsync ──────────────────────────────────────────────────────────

    [Fact]
    public async Task OpenLinkAsync_NonExistentId_ThrowsArgumentException()
    {
        _repo.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((Link?)null);
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.OpenLinkAsync(99));
    }

    [Fact]
    public async Task OpenLinkAsync_FolderLink_ThrowsInvalidOperationException()
    {
        var link = new LinkBuilder().WithId(1).WithType(LinkType.Folder).Build();
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(link);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.OpenLinkAsync(1));
    }

    [Fact]
    public async Task OpenLinkAsync_SuccessfulOpen_UpdatesAccessInfo()
    {
        var link = new LinkBuilder().WithId(1).WithType(LinkType.WebUrl).Build();
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(link);
        _opener.Setup(o => o.OpenAsync(link)).ReturnsAsync(true);
        _repo.Setup(r => r.UpdateAccessInfoAsync(1)).Returns(Task.CompletedTask);

        await _sut.OpenLinkAsync(1);
        _repo.Verify(r => r.UpdateAccessInfoAsync(1), Times.Once);
    }

    [Fact]
    public async Task OpenLinkAsync_FailedOpen_DoesNotUpdateAccessInfo()
    {
        var link = new LinkBuilder().WithId(1).WithType(LinkType.WebUrl).Build();
        _repo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(link);
        _opener.Setup(o => o.OpenAsync(link)).ReturnsAsync(false);

        await _sut.OpenLinkAsync(1);
        _repo.Verify(r => r.UpdateAccessInfoAsync(It.IsAny<int>()), Times.Never);
    }

    // ── GetStartupEnabledLinksAsync ────────────────────────────────────────────

    [Fact]
    public async Task GetStartupEnabledLinksAsync_ExcludesFolders()
    {
        var folder = new LinkBuilder().WithType(LinkType.Folder).WithId(1).Build();
        folder.IsWinStartEnabled = true;
        var webUrl = new LinkBuilder().WithType(LinkType.WebUrl).WithId(2).Build();
        webUrl.IsWinStartEnabled = true;

        _repo.Setup(r => r.GetStartupEnabledAsync()).ReturnsAsync(new[] { webUrl });

        var result = (await _sut.GetStartupEnabledLinksAsync()).ToList();
        Assert.Single(result);
        Assert.Equal(2, result[0].Id);
    }

    [Fact]
    public async Task GetStartupEnabledLinksAsync_OnlyReturnsEnabled()
    {
        var enabled = new LinkBuilder().WithType(LinkType.WebUrl).WithId(1).Build();
        enabled.IsWinStartEnabled = true;
        var disabled = new LinkBuilder().WithType(LinkType.WebUrl).WithId(2).Build();
        disabled.IsWinStartEnabled = false;

        _repo.Setup(r => r.GetStartupEnabledAsync()).ReturnsAsync(new[] { enabled });

        var result = (await _sut.GetStartupEnabledLinksAsync()).ToList();
        Assert.Single(result);
        Assert.Equal(1, result[0].Id);
    }
}
