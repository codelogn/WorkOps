using WinWork.Core.Tests.Helpers;
using WinWork.Data;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.Data.Repositories;

public class LinkRepositoryTests
{
    private static LinkRepository CreateSut(WinWorkDbContext ctx) => new(ctx);

    private static Link MakeLink(string name, LinkType type = LinkType.WebUrl, int? parentId = null, int sortOrder = 0) =>
        new() { Name = name, Type = type, Url = "https://example.com", ParentId = parentId, SortOrder = sortOrder };

    // ── GetAllAsync ────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetAllAsync_ReturnsAllLinks()
    {
        using var ctx = DbContextFactory.Create();
        ctx.Links.AddRange(MakeLink("A"), MakeLink("B"), MakeLink("C"));
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = (await sut.GetAllAsync()).ToList();
        Assert.Equal(3, result.Count);
    }

    // ── GetByIdAsync ───────────────────────────────────────────────────────────

    [Fact]
    public async Task GetByIdAsync_ExistingId_ReturnsLink()
    {
        using var ctx = DbContextFactory.Create();
        ctx.Links.Add(MakeLink("Test"));
        ctx.SaveChanges();
        var id = ctx.Links.First().Id;

        var sut = CreateSut(ctx);
        var result = await sut.GetByIdAsync(id);
        Assert.NotNull(result);
        Assert.Equal("Test", result!.Name);
    }

    [Fact]
    public async Task GetByIdAsync_NonExistentId_ReturnsNull()
    {
        using var ctx = DbContextFactory.Create();
        var sut = CreateSut(ctx);
        var result = await sut.GetByIdAsync(9999);
        Assert.Null(result);
    }

    // ── GetRootLinksAsync ──────────────────────────────────────────────────────

    [Fact]
    public async Task GetRootLinksAsync_OnlyNullParentId()
    {
        using var ctx = DbContextFactory.Create();
        var root = MakeLink("Root");
        ctx.Links.Add(root);
        ctx.SaveChanges();
        var child = MakeLink("Child", parentId: root.Id);
        ctx.Links.Add(child);
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = (await sut.GetRootLinksAsync()).ToList();
        Assert.Single(result);
        Assert.Equal("Root", result[0].Name);
    }

    // ── GetChildrenAsync ───────────────────────────────────────────────────────

    [Fact]
    public async Task GetChildrenAsync_ReturnsOnlyDirectChildren()
    {
        using var ctx = DbContextFactory.Create();
        var parent = MakeLink("Parent", LinkType.Folder);
        ctx.Links.Add(parent);
        ctx.SaveChanges();

        ctx.Links.AddRange(
            MakeLink("Child1", parentId: parent.Id),
            MakeLink("Child2", parentId: parent.Id),
            MakeLink("Root2") // not a child
        );
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = (await sut.GetChildrenAsync(parent.Id)).ToList();
        Assert.Equal(2, result.Count);
        Assert.All(result, l => Assert.Equal(parent.Id, l.ParentId));
    }

    // ── SearchAsync ────────────────────────────────────────────────────────────

    [Fact]
    public async Task SearchAsync_MatchesNameCaseInsensitive()
    {
        using var ctx = DbContextFactory.Create();
        ctx.Links.AddRange(MakeLink("HelloWorld"), MakeLink("Other"));
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = (await sut.SearchAsync("helloworld")).ToList();
        Assert.Single(result);
        Assert.Equal("HelloWorld", result[0].Name);
    }

    [Fact]
    public async Task SearchAsync_MatchesUrl()
    {
        using var ctx = DbContextFactory.Create();
        var link = MakeLink("Test");
        link.Url = "https://myspecialurl.example.com";
        ctx.Links.Add(link);
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = (await sut.SearchAsync("myspecialurl")).ToList();
        Assert.Single(result);
    }

    [Fact]
    public async Task SearchAsync_EmptyTerm_ReturnsEmpty()
    {
        using var ctx = DbContextFactory.Create();
        ctx.Links.Add(MakeLink("Something"));
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = (await sut.SearchAsync("")).ToList();
        Assert.Empty(result);
    }

    // ── GetFavoritesAsync ──────────────────────────────────────────────────────

    [Fact]
    public async Task GetFavoritesAsync_OnlyFavoriteNonFolders()
    {
        using var ctx = DbContextFactory.Create();
        var fav = MakeLink("Fav");
        fav.IsFavorite = true;
        var nonFav = MakeLink("NonFav");
        var favFolder = MakeLink("FavFolder", LinkType.Folder);
        favFolder.IsFavorite = true;

        ctx.Links.AddRange(fav, nonFav, favFolder);
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = (await sut.GetFavoritesAsync()).ToList();
        Assert.Single(result);
        Assert.Equal("Fav", result[0].Name);
    }

    // ── CreateAsync ────────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateAsync_PersistedAndReturned()
    {
        using var ctx = DbContextFactory.Create();
        var sut = CreateSut(ctx);
        var link = MakeLink("NewLink");
        link.SortOrder = 1; // skip auto-sort for simplicity

        var result = await sut.CreateAsync(link);
        Assert.True(result.Id > 0);
        Assert.Equal("NewLink", result.Name);
        Assert.Equal(1, ctx.Links.Count());
    }

    // ── UpdateAsync ────────────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateAsync_ChangesAreSaved()
    {
        using var ctx = DbContextFactory.Create();
        var link = MakeLink("Original");
        ctx.Links.Add(link);
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        link.Name = "Updated";
        await sut.UpdateAsync(link);

        var fetched = ctx.Links.Find(link.Id);
        Assert.Equal("Updated", fetched!.Name);
    }

    [Fact]
    public async Task UpdateAsync_DifferentInstanceSameId_AlreadyTrackedByEarlierQuery_MergesWithoutThrowing()
    {
        // Reproduces the BulkTodoWindow autosave bug: a long-lived scoped DbContext that already
        // tracks a Link (e.g. via GetAllAsync on window load) must still be able to apply an
        // UpdateAsync call carrying a brand-new, unrelated Link instance with the same Id.
        using var ctx = DbContextFactory.Create();
        var original = MakeLink("Original");
        ctx.Links.Add(original);
        ctx.SaveChanges();
        var id = original.Id;

        var sut = CreateSut(ctx);

        // Simulate the bulk-load that tracks the entity earlier in the same context.
        _ = await sut.GetAllAsync();

        var detachedUpdate = MakeLink("Updated");
        detachedUpdate.Id = id;

        var ex = await Record.ExceptionAsync(() => sut.UpdateAsync(detachedUpdate));
        Assert.Null(ex);

        var fetched = ctx.Links.Find(id);
        Assert.Equal("Updated", fetched!.Name);
    }

    // ── DeleteAsync ────────────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteAsync_ExistingId_RemovesAndReturnsTrue()
    {
        using var ctx = DbContextFactory.Create();
        var link = MakeLink("ToDelete");
        ctx.Links.Add(link);
        ctx.SaveChanges();
        var id = link.Id;

        var sut = CreateSut(ctx);
        var result = await sut.DeleteAsync(id);

        Assert.True(result);
        Assert.Equal(0, ctx.Links.Count());
    }

    [Fact]
    public async Task DeleteAsync_NonExistentId_ReturnsFalse()
    {
        using var ctx = DbContextFactory.Create();
        var sut = CreateSut(ctx);
        var result = await sut.DeleteAsync(9999);
        Assert.False(result);
    }

    // ── UpdateAccessInfoAsync ─────────────────────────────────────────────────

    [Fact]
    public async Task UpdateAccessInfoAsync_IncrementsCount()
    {
        using var ctx = DbContextFactory.Create();
        var link = MakeLink("AccessTest");
        link.AccessCount = 5;
        ctx.Links.Add(link);
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        await sut.UpdateAccessInfoAsync(link.Id);

        var fetched = ctx.Links.Find(link.Id);
        Assert.Equal(6, fetched!.AccessCount);
        Assert.NotNull(fetched.LastAccessedAt);
    }

    // ── GetMaxSortOrderAsync ──────────────────────────────────────────────────

    [Fact]
    public async Task GetMaxSortOrderAsync_ReturnsMaxForParent()
    {
        using var ctx = DbContextFactory.Create();
        ctx.Links.AddRange(
            MakeLink("A", sortOrder: 1),
            MakeLink("B", sortOrder: 5),
            MakeLink("C", sortOrder: 3)
        );
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = await sut.GetMaxSortOrderAsync(null);
        Assert.Equal(5, result);
    }

    [Fact]
    public async Task GetMaxSortOrderAsync_EmptyChildren_ReturnsZero()
    {
        using var ctx = DbContextFactory.Create();
        var sut = CreateSut(ctx);
        var result = await sut.GetMaxSortOrderAsync(null);
        Assert.Equal(0, result);
    }

    // ── MoveAsync ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task MoveAsync_UpdatesParentId()
    {
        using var ctx = DbContextFactory.Create();
        var parent = MakeLink("NewParent", LinkType.Folder);
        var link = MakeLink("ToMove");
        ctx.Links.AddRange(parent, link);
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        await sut.MoveAsync(link.Id, parent.Id, 1);

        var moved = ctx.Links.Find(link.Id);
        Assert.Equal(parent.Id, moved!.ParentId);
    }

    [Fact]
    public async Task MoveAsync_NonExistentLink_ReturnsFalse()
    {
        using var ctx = DbContextFactory.Create();
        var sut = CreateSut(ctx);
        var result = await sut.MoveAsync(9999, null, 0);
        Assert.False(result);
    }

    [Fact]
    public async Task GetAllFlatAsync_ReturnsLinksWithoutTracking()
    {
        using var ctx = DbContextFactory.Create();
        ctx.Links.AddRange(MakeLink("A"), MakeLink("B"));
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = await sut.GetAllFlatAsync();
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task GetStartupEnabledAsync_FiltersCorrectly()
    {
        using var ctx = DbContextFactory.Create();
        var enabled = MakeLink("Start");
        enabled.IsWinStartEnabled = true;
        var disabled = MakeLink("Skip");
        ctx.Links.AddRange(enabled, disabled);
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = await sut.GetStartupEnabledAsync();
        Assert.Single(result);
        Assert.Equal("Start", result[0].Name);
    }

    [Fact]
    public async Task GetReminderCandidatesAsync_OnlyToDoWithStartAt()
    {
        using var ctx = DbContextFactory.Create();
        var todo = MakeLink("Due", LinkType.ToDo);
        todo.StartAt = DateTime.UtcNow.AddHours(1);
        var plain = MakeLink("Plain", LinkType.WebUrl);
        ctx.Links.AddRange(todo, plain);
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = await sut.GetReminderCandidatesAsync();
        Assert.Single(result);
        Assert.Equal(LinkType.ToDo, result[0].Type);
    }

    [Fact]
    public async Task GetPinnedStickyNotesAsync_OnlyPinned()
    {
        using var ctx = DbContextFactory.Create();
        var pinned = MakeLink("Pin", LinkType.StickyNote);
        pinned.StickyNotePinned = true;
        var unpinned = MakeLink("No", LinkType.StickyNote);
        ctx.Links.AddRange(pinned, unpinned);
        ctx.SaveChanges();

        var sut = CreateSut(ctx);
        var result = await sut.GetPinnedStickyNotesAsync();
        Assert.Single(result);
        Assert.True(result[0].StickyNotePinned);
    }
}
