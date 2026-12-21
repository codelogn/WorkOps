using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using WinWork.Core.Interfaces;
using WorkOps.Mac.Views;

namespace WorkOps.Mac.Tests;

public class ProductivityViewsTests
{
    [AvaloniaFact]
    public async Task ProductivityViews_RealButtonsPersistTasksAndHistory_AndRenderHeadlessly()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-ProductivityViews-" + Guid.NewGuid().ToString("N"));
        var output = Environment.GetEnvironmentVariable("WORKOPS_RENDER_DIR") ?? Path.Combine(directory, "headless");
        Directory.CreateDirectory(output);
        var windows = new List<Window>();
        try
        {
            var process = new FakeProcess();
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), process);
            await workspace.InitializeAsync();
            var prefs = await workspace.ReadPreferencesAsync();
            var todo = new TodoWindow(workspace); windows.Add(todo);
            await todo.RefreshAsync(); await Capture(todo, "todos-empty");
            var editor = new TodoEditorWindow(workspace); windows.Add(editor);
            await Capture(editor, "todo-editor");
            editor.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "TaskTitle").Text = "Ship the Mac update";
            Click(editor, "Save task");
            await Until(async () => (await workspace.ReadLibraryAsync()).Any(l => l.Name == "Ship the Mac update"));
            var bulk = new BulkTodoWindow(workspace); windows.Add(bulk);
            await Capture(bulk, "bulk-todos");
            bulk.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "BulkTitles").Text = "Review conflicts\nCheck notification permissions";
            Click(bulk, "Add tasks");
            await Until(async () => (await workspace.ReadLibraryAsync()).Any(l => l.Name == "Review conflicts"));
            await todo.RefreshAsync(); await Capture(todo, "todos");
            var list = todo.GetVisualDescendants().OfType<ListBox>().Single();
            Assert.Equal(3, list.ItemCount);
            list.SelectedIndex = 0;
            Click(todo, "Complete / reopen");
            await Until(async () => (await workspace.ReadLibraryAsync()).Count(l => l.Status == "Completed") == 1);
            await todo.RefreshAsync(); Assert.Equal(2, list.ItemCount);
            var search = todo.GetVisualDescendants().OfType<TextBox>().Single(t => Equals(t.Watermark, "Search tasks…"));
            search.Text = "no match"; await Task.Delay(30); Dispatcher.UIThread.RunJobs(); Assert.Equal(0, list.ItemCount);
            search.Text = ""; await Task.Delay(30); Dispatcher.UIThread.RunJobs();

            var history = new NotificationsWindow(workspace); windows.Add(history);
            await history.RefreshAsync(); await Capture(history, "notifications-empty");
            await workspace.NotifyAsync("Review ready", "Your Mac task list is ready to review.", 1);
            await history.RefreshAsync(); await Capture(history, "notifications");
            var entries = history.GetVisualDescendants().OfType<ListBox>().Single();
            entries.SelectedIndex = 0; Click(history, "Mark read");
            await Until(async () => await workspace.ReadUnreadCountAsync() == 0);
            Assert.NotNull(Assert.Single(await workspace.ReadNotificationsAsync()).ReadAt);
            await history.RefreshAsync(); entries.SelectedIndex = 0; Click(history, "Delete");
            await Until(async () => (await workspace.ReadNotificationsAsync()).Length == 0);

            var overlay = new NotificationOverlay("Task reminder", "Review conflicts before syncing your changes.");
            windows.Add(overlay);
            var delivered = false;
            workspace.Toasts.SetCustomNotificationHandler((title, message) => { delivered = title == "Custom reminder" && message == "Body"; });
            var nativeBefore = process.Calls.Count;
            await workspace.NotifyAsync("Custom reminder", "Body", 2);
            Dispatcher.UIThread.RunJobs();
            Assert.True(delivered); Assert.Equal(nativeBefore, process.Calls.Count);
            await Capture(overlay, "notification-overlay");

            var conflicts = new SyncConflictWindow(workspace.PeerSync); windows.Add(conflicts);
            conflicts.DisplayConflicts([new SyncConflict { EntityType = "Link", LocalId = 7, ConflictAction = "update",
                ServerData = """{"Name":"Release checklist","Status":"Completed","Description":"Approved on the sharing device"}""",
                ClientData = """{"Name":"Release checklist","Status":"In Progress","Description":"Local review still in progress"}""" }]);
            await Capture(conflicts, "sync-conflicts");
            Assert.Contains(conflicts.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "Accept host"));
            Assert.Contains(conflicts.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "Keep local"));
            conflicts.DisplayConflicts([]);
            await Capture(conflicts, "sync-conflicts-empty");
            var main = new MainWindow(workspace); windows.Add(main);
            await main.RefreshAsync(); await Capture(main, "main-productivity");
            Assert.Contains(main.GetVisualDescendants().OfType<Button>(), b => Equals(ToolTip.GetTip(b), "To-dos"));
            Assert.Contains(main.GetVisualDescendants().OfType<Button>(), b => Equals(ToolTip.GetTip(b), "Notifications"));

            async Task Capture(GlassWindow window, string name)
            {
                window.ApplyAppearance(prefs); window.Show(); window.UpdateLayout();
                await Task.Delay(30); Dispatcher.UIThread.RunJobs();
                using var frame = window.CaptureRenderedFrame(); Assert.NotNull(frame);
                frame.Save(Path.Combine(output, name + "-headless.png"));
            }
        }
        finally
        {
            foreach (var window in windows) window.Close();
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory) && !output.StartsWith(directory, StringComparison.Ordinal)) Directory.Delete(directory, true);
        }
    }
    private static void Click(Window window, string label) => window.GetVisualDescendants().OfType<Button>()
        .Single(b => Equals(b.Content, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static async Task Until(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 200; i++) { if (await condition()) return; await Task.Delay(10); Dispatcher.UIThread.RunJobs(); }
        Assert.True(await condition(), "UI action did not persist its result.");
    }
}
