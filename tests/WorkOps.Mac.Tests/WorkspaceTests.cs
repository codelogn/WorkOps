using Microsoft.Data.Sqlite;
using WinWork.Models;

namespace WorkOps.Mac.Tests;

public class WorkspaceTests
{
    [Theory]
    [InlineData(" work,WORK, personal ,, ", new[] { "work", "personal" })]
    [InlineData("", new string[0])]
    public void Tags_TrimAndDeduplicate(string input, string[] expected) =>
        Assert.Equal(expected, MacWorkspace.ParseTags(input));
    [Fact]
    public void Tags_RejectOverlongNames() =>
        Assert.Throws<ArgumentException>(() => MacWorkspace.ParseTags(new string('x', 101)));
    [Theory]
    [InlineData(null, false)][InlineData("", false)][InlineData("Markdown", false)]
    [InlineData("UEsDBAoAAAA", true)][InlineData("  UEsDBAoAAAA", true)]
    public void Notes_ConservativelyPreserveWindowsPackages(string? input, bool expected) =>
        Assert.Equal(expected, MacWorkspace.IsRichNote(input));

    [Fact]
    public async Task Workspace_UsesRealSharedSchema_PersistsCrudTagsAndIndependentQuickNotes()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Mac-Test-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "workops.db");
        try
        {
            using (var workspace = new MacWorkspace(path, new FakeProcess()))
            {
                await workspace.InitializeAsync();
                foreach (var seed in (await workspace.ReadLibraryAsync()).Where(link => link.ParentId == null))
                    await workspace.DeleteAsync(seed.Id);
                var created = await workspace.SaveLinkAsync(new(0, null, "Docs", LinkType.WebUrl,
                    "https://example.org", "", "work,read"));
                var row = Assert.Single(await workspace.ReadLibraryAsync());
                Assert.Equal(2, row.LinkTags.Count);
                await workspace.SaveLinkAsync(new(created.Id, null, "Updated", LinkType.WebUrl,
                    "https://example.org/new", "", "work"));
                row = Assert.Single(await workspace.ReadLibraryAsync());
                Assert.Equal("Updated", row.Name);
                Assert.Equal("work", Assert.Single(row.LinkTags).Tag.Name, ignoreCase: true);
                var one = await workspace.SaveQuickNoteAsync("Same note");
                var two = await workspace.SaveQuickNoteAsync("Same note");
                Assert.NotEqual(one.Id, two.Id);
                Assert.Equal(one.ParentId, two.ParentId);
                Assert.Equal(LinkType.StickyNote, one.Type);
                Assert.Equal("Same note", one.NotesSearchText);
                await workspace.DeleteAsync(created.Id);
                Assert.DoesNotContain(await workspace.ReadLibraryAsync(), link => link.Id == created.Id);
                var preferences = await workspace.ReadPreferencesAsync();
                Assert.False(preferences.IncludeWebsites);
                await workspace.SavePreferencesAsync(preferences with
                { Opacity = 72, City = "Dhaka", IncludeWebsites = true });
            }
            using (var reopened = new MacWorkspace(path, new FakeProcess()))
            {
                await reopened.InitializeAsync();
                var preferences = await reopened.ReadPreferencesAsync();
                Assert.Equal(72, preferences.Opacity);
                Assert.Equal("Dhaka", preferences.City);
                Assert.True(preferences.IncludeWebsites);
                var rows = await reopened.ReadLibraryAsync();
                var folder = Assert.Single(rows, row => row.Type == LinkType.Folder);
                Assert.Equal("Quick Notes", folder.Name);
                await reopened.DeleteAsync(folder.Id);
                Assert.Empty(await reopened.ReadLibraryAsync());
            }
        }
        finally { SqliteConnection.ClearAllPools(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task Workspace_ValidationFailure_RollsBack_AndRichNotesAreNotOverwritten()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Mac-Test-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "workops.db");
        try
        {
            using var workspace = new MacWorkspace(path, new FakeProcess());
            await workspace.InitializeAsync();
                foreach (var seed in (await workspace.ReadLibraryAsync()).Where(link => link.ParentId == null))
                    await workspace.DeleteAsync(seed.Id);
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveLinkAsync(
                new(0, null, "Invalid", LinkType.WebUrl, "javascript:bad", "", "test")));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveLinkAsync(
                new(0, null, "Unsupported", LinkType.Terminal, "/tmp/path", "", "")));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveQuickNoteAsync(" "));
            Assert.Empty(await workspace.ReadLibraryAsync());
            var row = await workspace.SaveLinkAsync(new(0, null, "Windows note", LinkType.StickyNote,
                "", "UEsDBFakeFixture", ""));
            await workspace.SaveLinkAsync(new(row.Id, null, "Renamed", LinkType.StickyNote,
                "", "Do not overwrite original", ""));
            Assert.Equal("UEsDBFakeFixture", Assert.Single(await workspace.ReadLibraryAsync()).Notes);
            var preferences = await workspace.ReadPreferencesAsync();
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SavePreferencesAsync(preferences with { Shortcut = "N" }));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SavePreferencesAsync(preferences with { Opacity = 0 }));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SavePreferencesAsync(preferences with { Unit = "K" }));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SavePreferencesAsync(preferences with { BackgroundColor = "no" }));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.AddHotNavAsync("relative"));
            await workspace.AddHotNavAsync(directory);
            Assert.Contains(await workspace.ReadHotNavsAsync(), nav => nav.Roots.Any(root => root.Path == directory));
        }
        finally { SqliteConnection.ClearAllPools(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
