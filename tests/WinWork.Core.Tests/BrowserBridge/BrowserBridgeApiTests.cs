using Moq;
using WinWork.Core.BrowserBridge;
using WinWork.Core.Interfaces;
using WinWork.Core.Tests.Helpers;
using WinWork.Models;
using Xunit;

namespace WinWork.Core.Tests.BrowserBridge;

public class BrowserBridgeApiTests
{
    private readonly Mock<ILinkService> _links = new();
    private readonly List<Link> _store = new();
    private int _nextId = 100;

    public BrowserBridgeApiTests()
    {
        _links.Setup(l => l.GetAllLinksFlatAsync()).ReturnsAsync(() => _store.ToList());
        _links.Setup(l => l.GetLinkAsync(It.IsAny<int>())).ReturnsAsync((int id) => _store.FirstOrDefault(l => l.Id == id));
        _links.Setup(l => l.GetMaxSortOrderAsync(It.IsAny<int?>()))
              .ReturnsAsync((int? parent) => _store.Where(l => l.ParentId == parent).Select(l => l.SortOrder).DefaultIfEmpty(0).Max());
        _links.Setup(l => l.CreateLinkAsync(It.IsAny<Link>())).ReturnsAsync((Link l) =>
        {
            l.Id = _nextId++;
            _store.Add(l);
            return l;
        });
        _links.Setup(l => l.UpdateLinkAsync(It.IsAny<Link>())).ReturnsAsync((Link l) => l);
        _links.Setup(l => l.UpdateAccessInfoAsync(It.IsAny<int>())).Returns(Task.CompletedTask);
    }

    private BrowserBridgeApi Sut(string? defaultFolder = null) => new(_links.Object, defaultFolder);

    // ---------------------------------------------------------------- folders / search / lookup

    [Fact]
    public async Task GetFoldersAsync_ReturnsFolderPaths()
    {
        _store.Add(Folder(1, "Work"));
        _store.Add(Folder(2, "Dev", parentId: 1));
        _store.Add(Web(3, "Site", "https://site.com"));

        var folders = await Sut().GetFoldersAsync();

        Assert.Equal(new[] { "Work", "Work / Dev" }, folders.Select(f => f.Path));
    }

    [Fact]
    public async Task SearchAsync_MapsResultsWithFolderPath()
    {
        _store.Add(Folder(1, "Work"));
        _store.Add(Web(2, "GitHub", "https://github.com", parentId: 1, description: "code"));

        var results = await Sut().SearchAsync("git", null);

        var r = Assert.Single(results);
        Assert.Equal(2, r.Id);
        Assert.Equal("Work", r.FolderPath);
        Assert.Equal("code", r.Description);
        Assert.Equal(1, r.FolderId);
    }

    [Fact]
    public async Task LookupAsync_FindsSavedLinkIgnoringWwwSlashAndFragment()
    {
        _store.Add(Web(5, "Docs", "https://www.example.com/docs/"));

        var hit = await Sut().LookupAsync("http://example.com/docs#intro");

        Assert.NotNull(hit);
        Assert.Equal(5, hit!.Id);
        Assert.Equal(string.Empty, hit.FolderPath);
    }

    [Theory]
    [InlineData("https://other.com")]
    [InlineData("chrome://newtab")]
    [InlineData(null)]
    public async Task LookupAsync_NoMatchOrNonWebUrl_ReturnsNull(string? url)
    {
        _store.Add(Web(5, "Docs", "https://example.com/docs"));
        Assert.Null(await Sut().LookupAsync(url));
    }

    [Fact]
    public async Task LookupAsync_PicksMostRecentlyUpdatedDuplicate()
    {
        var older = Web(1, "Old", "https://example.com");
        older.UpdatedAt = DateTime.UtcNow.AddDays(-2);
        var newer = Web(2, "New", "https://example.com/");
        newer.UpdatedAt = DateTime.UtcNow;
        _store.AddRange(new[] { older, newer });

        Assert.Equal(2, (await Sut().LookupAsync("https://example.com"))!.Id);
    }

    [Fact]
    public async Task GetRecentAsync_SortsByCreatedNotUpdatedOrOpenedAndMapsFolder()
    {
        _store.Add(Folder(1, "Work"));
        var old = Web(2, "Old", "https://old.example", parentId: 1);
        old.CreatedAt = new DateTime(2026, 1, 1);
        old.UpdatedAt = DateTime.UtcNow;
        old.LastAccessedAt = DateTime.UtcNow;
        old.AccessCount = 100;
        var newer = Web(3, "New", "https://new.example", parentId: 1);
        newer.CreatedAt = old.CreatedAt.AddDays(1);
        var tied = Web(4, "Tie", "https://tie.example");
        tied.CreatedAt = newer.CreatedAt;
        _store.AddRange(new[] { old, newer, tied, Web(5, "Unsafe", "javascript:alert(1)") });

        var results = await Sut().GetRecentAsync(null);

        Assert.Equal(new[] { 4, 3, 2 }, results.Select(r => r.Id));
        Assert.Equal("Work", results[1].FolderPath);
        Assert.Equal(1, results[1].FolderId);
    }

    [Theory]
    [InlineData(null, 12)]
    [InlineData(-1, 12)]
    [InlineData(0, 12)]
    [InlineData(3, 3)]
    [InlineData(500, 50)]
    public async Task GetRecentAsync_ClampsLimit(int? limit, int expected)
    {
        for (var id = 1; id <= 60; id++)
            _store.Add(Web(id, $"Site {id}", $"https://example.com/{id}"));
        Assert.Equal(expected, (await Sut().GetRecentAsync(limit)).Count);
    }

    [Fact]
    public async Task GetRecentAsync_NoWebLinks_ReturnsEmpty()
    {
        _store.Add(Folder(1, "Work"));
        Assert.Empty(await Sut().GetRecentAsync(null));
    }

    // ---------------------------------------------------------------- create

    [Fact]
    public async Task CreateAsync_NoFolder_CreatesDefaultBrowserFolderOnceAndSavesInside()
    {
        var api = Sut();

        var first = await api.CreateAsync(new BridgeSaveRequest { Name = "A", Url = "https://a.com" });
        var second = await api.CreateAsync(new BridgeSaveRequest { Name = "B", Url = "https://b.com" });

        var folder = Assert.Single(_store, l => l.Type == LinkType.Folder);
        Assert.Equal("Browser", folder.Name);
        Assert.Null(folder.ParentId);
        Assert.Equal(folder.Id, first.FolderId);
        Assert.Equal(folder.Id, second.FolderId);
        Assert.Equal("Browser", first.FolderPath);
    }

    [Fact]
    public async Task CreateAsync_ReusesExistingRootFolderCaseInsensitively()
    {
        _store.Add(Folder(7, " browser "));

        var saved = await Sut().CreateAsync(new BridgeSaveRequest { Name = "A", Url = "https://a.com" });

        Assert.Equal(7, saved.FolderId);
        Assert.Single(_store, l => l.Type == LinkType.Folder);
    }

    [Fact]
    public async Task CreateAsync_CustomDefaultFolderName_IsUsed()
    {
        var saved = await Sut("Inbox").CreateAsync(new BridgeSaveRequest { Name = "A", Url = "https://a.com" });
        Assert.Equal("Inbox", saved.FolderPath);
    }

    [Fact]
    public async Task CreateAsync_NestedFolderWithDefaultName_IsNotTreatedAsDefault()
    {
        _store.Add(Folder(1, "Work"));
        _store.Add(Folder(2, "Browser", parentId: 1));

        var saved = await Sut().CreateAsync(new BridgeSaveRequest { Name = "A", Url = "https://a.com" });

        Assert.NotEqual(2, saved.FolderId);
        Assert.Equal("Browser", saved.FolderPath);
    }

    [Fact]
    public async Task CreateAsync_WithFolder_SetsFieldsSortOrderAndTrimsInput()
    {
        _store.Add(Folder(1, "Work"));
        _store.Add(Web(2, "Existing", "https://e.com", parentId: 1, sortOrder: 4));

        var saved = await Sut().CreateAsync(new BridgeSaveRequest
        {
            Name = "  GitHub \n  Home ",
            Url = " https://github.com ",
            Description = "  Where   code lives ",
            FolderId = 1,
            IsFavorite = true,
        });

        var link = _store.Single(l => l.Id == saved.Id);
        Assert.Equal("GitHub Home", link.Name);
        Assert.Equal("https://github.com", link.Url);
        Assert.Equal("Where code lives", link.Description);
        Assert.Equal(LinkType.WebUrl, link.Type);
        Assert.Equal(1, link.ParentId);
        Assert.Equal(5, link.SortOrder);
        Assert.True(link.IsFavorite);
        Assert.Equal("Work", saved.FolderPath);
    }

    [Fact]
    public async Task CreateAsync_BlankNameAndDescription_FallBackToHostAndNull()
    {
        _store.Add(Folder(1, "Work"));

        var saved = await Sut().CreateAsync(new BridgeSaveRequest { Name = "  ", Url = "https://www.example.com/x", FolderId = 1 });

        Assert.Equal("example.com", saved.Name);
        Assert.Null(_store.Single(l => l.Id == saved.Id).Description);
    }

    [Fact]
    public async Task CreateAsync_ClipsOverlongFields()
    {
        _store.Add(Folder(1, "Work"));
        var saved = await Sut().CreateAsync(new BridgeSaveRequest
        {
            Name = new string('n', 1000),
            Url = "https://a.com",
            Description = new string('d', 5000),
            FolderId = 1,
        });

        Assert.Equal(BrowserBridgeRules.MaxNameLength, saved.Name.Length);
        Assert.Equal(BrowserBridgeRules.MaxDescriptionLength, saved.Description.Length);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/secret.txt")]
    [InlineData("")]
    [InlineData(null)]
    public async Task CreateAsync_NonWebUrl_Throws400(string? url)
    {
        var ex = await Assert.ThrowsAsync<BridgeRequestException>(() =>
            Sut().CreateAsync(new BridgeSaveRequest { Name = "x", Url = url }));
        Assert.False(ex.NotFound);
        _links.Verify(l => l.CreateLinkAsync(It.IsAny<Link>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_NullRequest_Throws()
    {
        await Assert.ThrowsAsync<BridgeRequestException>(() => Sut().CreateAsync(null!));
    }

    [Fact]
    public async Task CreateAsync_UnknownOrNonFolderTarget_Throws400()
    {
        _store.Add(Web(3, "Not a folder", "https://x.com"));

        await Assert.ThrowsAsync<BridgeRequestException>(() =>
            Sut().CreateAsync(new BridgeSaveRequest { Name = "x", Url = "https://a.com", FolderId = 3 }));
        await Assert.ThrowsAsync<BridgeRequestException>(() =>
            Sut().CreateAsync(new BridgeSaveRequest { Name = "x", Url = "https://a.com", FolderId = 999 }));
    }

    // ---------------------------------------------------------------- update

    [Fact]
    public async Task UpdateAsync_UpdatesFieldsAndMovesToEndOfNewFolder()
    {
        _store.Add(Folder(1, "Old"));
        _store.Add(Folder(2, "New"));
        _store.Add(Web(3, "Sibling", "https://s.com", parentId: 2, sortOrder: 9));
        _store.Add(Web(4, "Page", "https://p.com", parentId: 1, sortOrder: 1));

        var dto = await Sut().UpdateAsync(4, new BridgeSaveRequest
        {
            Name = "Renamed",
            Url = "https://p.com/new",
            Description = "",
            FolderId = 2,
            IsFavorite = true,
        });

        var link = _store.Single(l => l.Id == 4);
        Assert.Equal("Renamed", link.Name);
        Assert.Equal("https://p.com/new", link.Url);
        Assert.Null(link.Description);
        Assert.Equal(2, link.ParentId);
        Assert.Equal(10, link.SortOrder);
        Assert.True(link.IsFavorite);
        Assert.Equal("New", dto.FolderPath);
    }

    [Fact]
    public async Task UpdateAsync_SameFolder_KeepsSortOrder()
    {
        _store.Add(Folder(1, "Work"));
        _store.Add(Web(4, "Page", "https://p.com", parentId: 1, sortOrder: 3));

        await Sut().UpdateAsync(4, new BridgeSaveRequest { Name = "P", Url = "https://p.com", FolderId = 1 });

        Assert.Equal(3, _store.Single(l => l.Id == 4).SortOrder);
    }

    [Fact]
    public async Task UpdateAsync_MissingOrNonWebLink_Throws404()
    {
        _store.Add(Folder(1, "Work"));

        var missing = await Assert.ThrowsAsync<BridgeRequestException>(() =>
            Sut().UpdateAsync(42, new BridgeSaveRequest { Name = "x", Url = "https://a.com" }));
        var folder = await Assert.ThrowsAsync<BridgeRequestException>(() =>
            Sut().UpdateAsync(1, new BridgeSaveRequest { Name = "x", Url = "https://a.com" }));

        Assert.True(missing.NotFound);
        Assert.True(folder.NotFound);
    }

    // ---------------------------------------------------------------- opened

    [Fact]
    public async Task MarkOpenedAsync_UpdatesAccessInfo()
    {
        _store.Add(Web(4, "Page", "https://p.com"));

        await Sut().MarkOpenedAsync(4);

        _links.Verify(l => l.UpdateAccessInfoAsync(4), Times.Once);
    }

    [Fact]
    public async Task MarkOpenedAsync_UnknownLink_Throws404()
    {
        var ex = await Assert.ThrowsAsync<BridgeRequestException>(() => Sut().MarkOpenedAsync(5));
        Assert.True(ex.NotFound);
    }

    [Fact]
    public void DefaultFolderName_BlankFallsBackToBrowser()
    {
        Assert.Equal("Browser", Sut("   ").DefaultFolderName);
        Assert.Equal("Reading", Sut(" Reading ").DefaultFolderName);
    }

    // ---------------------------------------------------------------- export

    [Fact]
    public async Task ExportAsync_ReturnsCsvCountAndDatedFileName()
    {
        _store.Add(Folder(1, "Work"));
        _store.Add(Web(2, "GitHub", "https://github.com", parentId: 1));
        _store.Add(Web(3, "Docs", "https://docs.example.com"));

        var export = await Sut().ExportAsync(new DateTime(2026, 12, 17, 9, 0, 0));

        Assert.Equal("workops-bookmarks-2026-12-17.csv", export.FileName);
        Assert.Equal(2, export.Count);
        Assert.StartsWith("Name,URL,Description,Folder,", export.Csv);
        Assert.Contains("GitHub,https://github.com,,Work,", export.Csv);
    }

    [Fact]
    public async Task ExportAsync_WithoutDate_UsesToday()
    {
        var export = await Sut().ExportAsync();
        Assert.Equal($"workops-bookmarks-{DateTime.Now:yyyy-MM-dd}.csv", export.FileName);
        Assert.Equal(0, export.Count);
    }

    // ---------------------------------------------------------------- helpers

    private static Link Folder(int id, string name, int? parentId = null) =>
        new LinkBuilder().WithId(id).WithName(name).WithType(LinkType.Folder).WithUrl(null).WithParentId(parentId).Build();

    private static Link Web(int id, string name, string url, int? parentId = null, string? description = null, int sortOrder = 0) =>
        new LinkBuilder().WithId(id).WithName(name).WithUrl(url).WithParentId(parentId)
            .WithDescription(description).WithSortOrder(sortOrder).Build();
}
