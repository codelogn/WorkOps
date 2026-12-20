using WinWork.Core.Tests.Helpers;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.Data.Repositories;

public class LinkTimestampTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task UpdateAsync_TrackedOrDetached_PreservesCreationAndBumpsUpdate(int mode)
    {
        using var db = DbContextFactory.Create();
        var created = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var original = new Link { Name = "Before", Url = "", CreatedAt = created, UpdatedAt = created };
        db.Links.Add(original);
        await db.SaveChangesAsync();
        var id = original.Id;
        if (mode == 2) db.ChangeTracker.Clear();
        var edited = mode == 0 ? original : new Link { Id = id, Name = "After", Url = "" };
        edited.Name = "After";
        edited.Notes = "Saved note";
        edited.CreatedAt = DateTime.UtcNow;
        var before = DateTime.UtcNow;
        var result = await new LinkRepository(db).UpdateAsync(edited);
        Assert.Equal(created, result.CreatedAt);
        Assert.InRange(result.UpdatedAt, before, DateTime.UtcNow);
        db.ChangeTracker.Clear();
        var persisted = await db.Links.FindAsync(id);
        Assert.Equal(created, persisted!.CreatedAt);
        Assert.Equal("Saved note", persisted.Notes);
        Assert.Equal(result.UpdatedAt, persisted.UpdatedAt);
    }

    [Fact]
    public async Task PeerApply_ExistingLink_PreservesCreationAndAcceptsOriginUpdated()
    {
        using var db = DbContextFactory.Create();
        var created = new DateTime(2020, 1, 1);
        var updated = new DateTime(2026, 12, 20, 9, 12, 0);
        var link = new Link { Name = "Original", CreatedAt = created };
        db.Links.Add(link);
        await db.SaveChangesAsync();
        using var json = System.Text.Json.JsonDocument.Parse(
            """{"name":"Updated","created_at":"2025-01-01T00:00:00","updated_at":"2026-12-20T09:12:00"}""");
        WinWork.Core.PeerSync.PeerEntityCodec.Apply(db, link, json.RootElement);
        Assert.Equal(created, link.CreatedAt);
        Assert.Equal(updated, link.UpdatedAt);
        Assert.Equal("Updated", link.Name);
    }

    [Fact]
    public async Task MoveAsync_ChangedParent_BumpsUpdateAndPreservesCreation()
    {
        using var db = DbContextFactory.Create();
        var old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var folder = new Link { Name = "Folder", Url = "", Type = LinkType.Folder };
        var link = new Link { Name = "Move me", Url = "", CreatedAt = old, UpdatedAt = old };
        db.Links.AddRange(folder, link);
        await db.SaveChangesAsync();
        var before = DateTime.UtcNow;
        Assert.True(await new LinkRepository(db).MoveAsync(link.Id, folder.Id, 1));
        Assert.Equal(old, link.CreatedAt);
        Assert.InRange(link.UpdatedAt, before, DateTime.UtcNow);
    }
}
