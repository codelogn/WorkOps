using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Threading;
using WinWork.Core.Utils;
using WinWork.Models;
using System.Globalization;

namespace WorkOps.Mac.Views;

/// <summary>Global to-do list backed by the same LinkService and Link fields as Windows.</summary>
public sealed class TodoWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly ListBox _list = new() { Name = "TodoList" };
    private readonly TextBox _search = Ui.Input("Search tasks…");
    private readonly ComboBox _filter = new() { ItemsSource = new[] { "All", "Active", "Completed" }, SelectedIndex = 1 };
    private readonly ComboBox _sort = new() { ItemsSource = new[] { "Updated", "Name", "Due", "Priority" }, SelectedIndex = 0 };
    private Link[] _items = [];
    public TodoWindow(MacWorkspace workspace)
    {
        _workspace = workspace;
        Title = "WorkOps · To-dos"; Width = 820; Height = 660; MinWidth = 660;
        _list.ItemTemplate = new FuncDataTemplate<Link>((link, _) => link == null ? new Border() :
            Ui.Stack(Ui.Text(link.Name, 15), Ui.Text(
                $"{ToDoStatus.Normalize(link.Status)} · Due {(link.StartAt is { } due ? ItemTimestampFormatter.Format(due) : "not set")} · Priority {link.Priority?.ToString() ?? "—"}", 12, Ui.Muted),
                Ui.Text($"Created {ItemTimestampFormatter.Format(link.CreatedAt)} · Updated {ItemTimestampFormatter.Format(link.UpdatedAt)}", 12, Ui.Muted)));
        _list.DoubleTapped += (_, _) => _ = Run(EditSelectedAsync);
        _search.TextChanged += (_, _) => Filter();
        _filter.SelectionChanged += (_, _) => Filter();
        _sort.SelectionChanged += (_, _) => Filter();
        var top = new Grid { ColumnDefinitions = new("*,120,120"), ColumnSpacing = 12 };
        top.Children.Add(_search); Grid.SetColumn(_filter, 1); top.Children.Add(_filter);
        Grid.SetColumn(_sort, 2); top.Children.Add(_sort);
        var content = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 16 };
        content.Children.Add(top); Grid.SetRow(_list, 1); content.Children.Add(_list);
        Content = Frame("To-dos", "Search, plan and finish tasks across your entire library.", content,
            Actions(Ui.Button("+ New task", () => _ = Run(() => EditAsync(null)), true),
                Ui.Button("Edit", () => _ = Run(EditSelectedAsync)),
                Ui.Button("Complete / reopen", () => _ = Run(ToggleAsync)),
                Ui.Button("Delete", () => _ = Run(DeleteAsync)),
                Ui.Button("Bulk add", () => _ = Run(BulkAsync)),
                Ui.Button("Refresh", () => _ = Run(RefreshAsync))));
        workspace.Changed += OnChanged;
        Closed += (_, _) => workspace.Changed -= OnChanged;
    }
    public static WrapPanel Actions(params Control[] controls)
    {
        var panel = new WrapPanel();
        foreach (var control in controls) { control.Margin = new Thickness(0, 0, 8, 8); panel.Children.Add(control); }
        return panel;
    }
    private void OnChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => _ = Run(RefreshAsync));
    public async Task RefreshAsync()
    {
        _items = (await _workspace.ReadLibraryAsync()).Where(l => l.Type == LinkType.ToDo).ToArray();
        Filter();
    }
    private void Filter()
    {
        var selected = (_list.SelectedItem as Link)?.Id;
        var query = _search.Text?.Trim() ?? "";
        var rows = _items.Where(l => (l.Name + " " + l.Description).Contains(query, StringComparison.OrdinalIgnoreCase))
            .Where(l => _filter.SelectedIndex == 0 || (ToDoStatus.Normalize(l.Status) == "Completed") == (_filter.SelectedIndex == 2));
        rows = _sort.SelectedIndex switch
        {
            1 => rows.OrderBy(l => l.Name),
            2 => rows.OrderBy(l => l.StartAt ?? DateTime.MaxValue),
            3 => rows.OrderBy(l => l.Priority ?? int.MaxValue),
            _ => rows.OrderByDescending(l => l.UpdatedAt)
        };
        var visible = rows.ToArray(); _list.ItemsSource = visible;
        _list.SelectedItem = visible.FirstOrDefault(l => l.Id == selected);
        Status.Text = $"{visible.Length} shown · {_items.Length} total";
    }
    private Task EditSelectedAsync() => _list.SelectedItem is Link link ? EditAsync(link) : Task.CompletedTask;
    private async Task EditAsync(Link? link)
    {
        var editor = new TodoEditorWindow(_workspace, link);
        editor.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        await editor.ShowDialog(this); await RefreshAsync();
    }
    private async Task ToggleAsync()
    {
        if (_list.SelectedItem is not Link link) return;
        await _workspace.SetTodoStatusAsync(link.Id, ToDoStatus.Normalize(link.Status) == "Completed" ? "Not Started" : "Completed");
        await RefreshAsync();
    }
    private async Task DeleteAsync()
    {
        if (_list.SelectedItem is not Link link) return;
        if (await new ConfirmWindow($"Delete “{link.Name}”?", "This permanently deletes the task.").ShowDialog<bool>(this))
        { await _workspace.DeleteAsync(link.Id); await RefreshAsync(); }
    }
    private async Task BulkAsync()
    {
        var bulk = new BulkTodoWindow(_workspace);
        bulk.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        await bulk.ShowDialog(this); await RefreshAsync();
    }
}

public sealed class TodoEditorWindow : GlassWindow
{
    public TodoEditorWindow(MacWorkspace workspace, Link? link = null)
    {
        Title = link == null ? "New task" : "Edit task"; Width = 580; Height = 750;
        var name = Ui.Input("Task title", link?.Name); name.Name = "TaskTitle";
        var status = new ComboBox { ItemsSource = ToDoStatus.ValidStatuses, SelectedItem = ToDoStatus.Normalize(link?.Status), HorizontalAlignment = HorizontalAlignment.Stretch };
        var due = Ui.Input("yyyy-MM-dd HH:mm (optional)", link?.StartAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
        var priority = Ui.Input("Optional positive number", link?.Priority?.ToString());
        var description = Ui.Input("Description", link?.Description); description.AcceptsReturn = true; description.MinHeight = 64;
        var reminder = new CheckBox { Content = "Repeat interval reminder while WorkOps is running", IsChecked = link?.EnableReminder ?? false };
        var interval = Ui.Input("Minutes", (link?.MinutesInterval ?? 30).ToString());
        var style = new ComboBox { ItemsSource = new[] { "Native notification", "Native toast", "In-app overlay", "Speech (Windows; preserved)" },
            SelectedIndex = Math.Clamp(link?.NotificationType ?? 0, 0, 3), HorizontalAlignment = HorizontalAlignment.Stretch };
        var save = Ui.Button("Save task", () => _ = Run(async () =>
        {
            DateTime? utc = null;
            if (!string.IsNullOrWhiteSpace(due.Text))
            {
                if (!DateTime.TryParseExact(due.Text, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ||
                    TimeZoneInfo.Local.IsInvalidTime(parsed)) throw new ArgumentException("Use a valid local date and time: yyyy-MM-dd HH:mm.");
                utc = DateTime.SpecifyKind(parsed, DateTimeKind.Local).ToUniversalTime();
            }
            int? rank = null;
            if (!string.IsNullOrWhiteSpace(priority.Text))
            { if (!int.TryParse(priority.Text, out var number) || number < 1) throw new ArgumentException("Priority must be a positive integer."); rank = number; }
            if (!int.TryParse(interval.Text, out var minutes) || minutes < 1) throw new ArgumentException("Enter a positive reminder interval.");
            await workspace.SaveTodoAsync(link?.Id ?? 0, name.Text ?? "", status.SelectedItem as string, utc,
                rank, description.Text ?? "", reminder.IsChecked == true, minutes, style.SelectedIndex);
            Close();
        }), true);
        Control Field(string label, Control input)
        {
            var field = Ui.Stack(Ui.Text(label, 13, Ui.Muted), input); field.Spacing = 5; return field;
        }
        Control Pair(Control left, Control right)
        {
            var pair = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 12 };
            pair.Children.Add(left); Grid.SetColumn(right, 1); pair.Children.Add(right); return pair;
        }
        var form = Ui.Stack(Field("Title", name), Field("Status", status),
            Pair(Field("Due date and time", due), Field("Priority (1 = highest)", priority)),
            Field("Description", description), reminder,
            Pair(Field("Reminder interval (minutes)", interval), Field("Notification style", style)),
            Ui.Text("Interval reminders are independent of the due date. Existing recurrence and advanced fields are preserved.", 12, Ui.Muted));
        form.Spacing = 10;
        Content = Frame(link == null ? "New task" : "Edit task", "Due time uses your Mac’s local time zone.",
            new ScrollViewer { Content = form },
            TodoWindow.Actions(save, Ui.Button("Cancel", Close)));
    }
}

public sealed class BulkTodoWindow : GlassWindow
{
    public BulkTodoWindow(MacWorkspace workspace)
    {
        Title = "Bulk add tasks"; Width = 580; Height = 520;
        var input = Ui.Input("One task title per line"); input.AcceptsReturn = true;
        input.VerticalContentAlignment = VerticalAlignment.Top; input.Name = "BulkTitles";
        Content = Frame("Bulk add tasks", "Add up to 200 tasks. Each starts as Not Started; edit details afterwards.", input,
            TodoWindow.Actions(Ui.Button("Add tasks", () => _ = Run(async () =>
            { await workspace.AddTodosAsync(input.Text ?? ""); Close(); }), true), Ui.Button("Cancel", Close)));
    }
}
