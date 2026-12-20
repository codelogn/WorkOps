using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WinWork.Data;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Tests;

public sealed class ProductivityTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "WorkOps-Productivity-" + Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(_directory, "workops.db");
    private async Task<MacWorkspace> Open(FakeProcess? process = null)
    {
        var workspace = new MacWorkspace(DbPath, process ?? new FakeProcess());
        await workspace.InitializeAsync(); return workspace;
    }
    [Fact]
    public async Task Todo_CreateEditCompleteReopenAndDelete_RoundTripsSharedFields()
    {
        using var workspace = await Open();
        var due = new DateTime(2030, 7, 10, 14, 30, 0, DateTimeKind.Utc);
        var task = await workspace.SaveTodoAsync(0, " Plan release ", "in progress", due, 2, "Notes", true, 45, 2);
        Assert.Equal("Plan release", task.Name); Assert.Equal("In Progress", task.Status);
        Assert.Equal(LinkType.ToDo, task.Type);
        // Seed fields the focused Mac editor must not erase.
        await using (var db = new WinWorkDbContext(new DbContextOptionsBuilder<WinWorkDbContext>().UseSqlite($"Data Source={DbPath}").Options))
        {
            var entity = await db.Links.SingleAsync(l => l.Id == task.Id);
            entity.RecurrenceRuleJson = """{"Frequency":"Daily"}"""; entity.Notes = "Retain Windows notes";
            await db.SaveChangesAsync();
        }
        await workspace.SaveTodoAsync(task.Id, "Updated", "On Hold", due, 1, "Changed", true, 60, 3);
        await workspace.SetTodoStatusAsync(task.Id, "Completed");
        var saved = (await workspace.ReadLibraryAsync()).Single(l => l.Id == task.Id);
        Assert.Equal("Completed", saved.Status); Assert.Equal(due, saved.StartAt);
        Assert.Equal(1, saved.Priority); Assert.Equal("Changed", saved.Description);
        Assert.True(saved.EnableReminder); Assert.Equal(60, saved.MinutesInterval); Assert.Equal(3, saved.NotificationType);
        Assert.Equal("Retain Windows notes", saved.Notes); Assert.Equal("""{"Frequency":"Daily"}""", saved.RecurrenceRuleJson);
        await workspace.SetTodoStatusAsync(task.Id, "Not Started");
        Assert.Equal("Not Started", (await workspace.ReadLibraryAsync()).Single(l => l.Id == task.Id).Status);
        await workspace.DeleteAsync(task.Id);
        Assert.DoesNotContain(await workspace.ReadLibraryAsync(), l => l.Id == task.Id);
    }
    [Theory]
    [InlineData("", 1, 30, 0)]
    [InlineData("Title", 0, 30, 0)]
    [InlineData("Title", 1, 0, 0)]
    [InlineData("Title", 1, 30, 4)]
    public async Task Todo_InvalidDraftDoesNotPersist(string name, int priority, int interval, int style)
    {
        using var workspace = await Open();
        var count = (await workspace.ReadLibraryAsync()).Count;
        await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveTodoAsync(0, name, null, null, priority, "", false, interval, style));
        Assert.Equal(count, (await workspace.ReadLibraryAsync()).Count);
    }
    [Fact]
    public async Task Todo_RejectsOtherTypesAndMissingIds()
    {
        using var workspace = await Open();
        var note = await workspace.SaveQuickNoteAsync("Keep note");
        await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveTodoAsync(note.Id, "No", null, null, null, "", false, 30, 0));
        await Assert.ThrowsAsync<ArgumentException>(() => workspace.SetTodoStatusAsync(note.Id, "Completed"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.SaveTodoAsync(int.MaxValue, "No", null, null, null, "", false, 30, 0));
        await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.SetTodoStatusAsync(int.MaxValue, "Completed"));
        Assert.Contains(await workspace.ReadLibraryAsync(), l => l.Id == note.Id && l.Type == LinkType.StickyNote);
    }
    [Fact]
    public async Task Bulk_AddsTrimmedTitles_AndRejectsEmptyOrOverLimitWithoutChanges()
    {
        using var workspace = await Open();
        var count = (await workspace.ReadLibraryAsync()).Count;
        Assert.Equal(2, await workspace.AddTodosAsync(" One\r\n\n Two "));
        var rows = (await workspace.ReadLibraryAsync()).Where(l => l.Type == LinkType.ToDo).ToArray();
        Assert.Contains(rows, l => l.Name == "One" && l.Status == "Not Started");
        Assert.Contains(rows, l => l.Name == "Two");
        await Assert.ThrowsAsync<ArgumentException>(() => workspace.AddTodosAsync(" \r\n "));
        await Assert.ThrowsAsync<ArgumentException>(() => workspace.AddTodosAsync(string.Join("\n", Enumerable.Repeat("Task", 201))));
        Assert.Equal(count + 2, (await workspace.ReadLibraryAsync()).Count);
    }
    [Fact]
    public async Task Notifications_SharedHistoryAndNativeAdapter_MarkReadDeleteClearPersist()
    {
        var process = new FakeProcess();
        using (var workspace = await Open(process))
        {
            await workspace.NotifyAsync("Reminder", "Quotes \" and ; shell text", 1);
            await workspace.NotifyAsync("Second", "Body", 0);
            Assert.Equal(2, await workspace.ReadUnreadCountAsync());
            var rows = await workspace.ReadNotificationsAsync();
            Assert.Equal(2, rows.Length);
            var call = process.Calls.First(c => c.Executable == "/usr/bin/osascript");
            Assert.Contains("Reminder", call.Arguments);
            Assert.Contains("Quotes \" and ; shell text", call.Arguments);
            await workspace.UpdateNotificationsAsync(rows[0].Id);
            Assert.Equal(1, await workspace.ReadUnreadCountAsync());
            await workspace.UpdateNotificationsAsync();
            Assert.Equal(0, await workspace.ReadUnreadCountAsync());
            await workspace.UpdateNotificationsAsync(rows[0].Id, delete: true);
            Assert.Single(await workspace.ReadNotificationsAsync());
        }
        using var reopened = await Open();
        Assert.Single(await reopened.ReadNotificationsAsync());
        await reopened.UpdateNotificationsAsync(delete: true);
        Assert.Empty(await reopened.ReadNotificationsAsync());
    }
    [Fact]
    public async Task SharedReminderService_AutomaticTick_RecordsHistoryAndUsesMacToastAdapter()
    {
        var process = new FakeProcess();
        using var workspace = await Open(process);
        await workspace.SaveTodoAsync(0, "Automatic reminder", null, null, null, "Time to review", true, 30, 1);
        workspace.StartReminders();
        var deadline = DateTime.UtcNow.AddSeconds(40);
        while (DateTime.UtcNow < deadline && !(await workspace.ReadNotificationsAsync()).Any(n => n.Title == "Automatic reminder"))
            await Task.Delay(100);
        Assert.Contains(await workspace.ReadNotificationsAsync(), n => n.Title == "Automatic reminder" && n.Message == "Time to review" && n.Status == "Due");
        Assert.Contains(process.Calls, c => c.Executable == "/usr/bin/osascript" && c.Arguments.Contains("Automatic reminder"));
    }
    [Fact]
    public async Task Conflicts_UnpairedAndUnsupportedResolutionFailClearly()
    {
        using var workspace = await Open();
        await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.PeerSync.ReadConflictsAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => workspace.PeerSync.ResolveConflictAsync(new(), WinWork.Core.Interfaces.ConflictResolution.SaveAsCopy));
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
