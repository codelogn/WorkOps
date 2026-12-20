using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Threading;
using WinWork.Core.Utils;
using WinWork.Models;

namespace WorkOps.Mac.Views;

public sealed class NotificationsWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly ListBox _list = new() { Name = "NotificationList" };
    private readonly CheckBox _unread = new() { Content = "Unread only" };
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(10) };
    private bool _busy;
    public NotificationsWindow(MacWorkspace workspace)
    {
        _workspace = workspace; Title = "WorkOps · Notifications"; Width = 760; Height = 620;
        _list.ItemTemplate = new FuncDataTemplate<Notification>((n, _) => n == null ? new Border() :
            Ui.Stack(Ui.Text((n.ReadAt == null ? "● " : "") + n.Title, 15), Ui.Text(n.Message, 13),
                Ui.Text($"{ItemTimestampFormatter.Format(n.CreatedAt)} · {n.Status ?? "Notification"}", 12, Ui.Muted)));
        _unread.IsCheckedChanged += (_, _) => _ = Run(RefreshAsync);
        var content = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 12 };
        content.Children.Add(_unread); Grid.SetRow(_list, 1); content.Children.Add(_list);
        Content = Frame("Notifications", "Recent reminders and notification history · latest 200 entries", content,
            TodoWindow.Actions(Ui.Button("Mark read", () => _ = Run(() => UpdateSelected(false))),
                Ui.Button("Mark all read", () => _ = Run(async () => { await workspace.UpdateNotificationsAsync(); await RefreshAsync(); })),
                Ui.Button("Delete", () => _ = Run(() => UpdateSelected(true))),
                Ui.Button("Clear history", () => _ = Run(async () =>
                {
                    if (await new ConfirmWindow("Clear notification history?", "This permanently deletes all history entries.").ShowDialog<bool>(this))
                    { await workspace.UpdateNotificationsAsync(delete: true); await RefreshAsync(); }
                })),
                Ui.Button("Refresh", () => _ = Run(RefreshAsync))));
        _refresh.Tick += (_, _) => _ = Run(RefreshAsync);
        Opened += (_, _) => _refresh.Start(); Closed += (_, _) => _refresh.Stop();
    }
    public async Task RefreshAsync()
    {
        if (_busy) return; _busy = true;
        try
        {
            var id = (_list.SelectedItem as Notification)?.Id;
            var rows = (await _workspace.ReadNotificationsAsync()).Where(n => _unread.IsChecked != true || n.ReadAt == null).ToArray();
            _list.ItemsSource = rows; _list.SelectedItem = rows.FirstOrDefault(n => n.Id == id);
            Status.Text = $"{await _workspace.ReadUnreadCountAsync()} unread · {rows.Length} shown";
        }
        finally { _busy = false; }
    }
    private async Task UpdateSelected(bool delete)
    {
        if (_list.SelectedItem is not Notification n) return;
        await _workspace.UpdateNotificationsAsync(n.Id, delete); await RefreshAsync();
    }
}

/// <summary>Custom notification style; native styles continue through osascript.</summary>
public sealed class NotificationOverlay : GlassWindow
{
    private readonly DispatcherTimer _dismiss = new() { Interval = TimeSpan.FromSeconds(12) };
    public NotificationOverlay(string title, string message)
    {
        Title = "WorkOps notification"; Width = 400; Height = 260; CanResize = false;
        ShowInTaskbar = false;
        Content = Frame(title, "WorkOps reminder", new ScrollViewer { Content = Ui.Text(message, 14) },
            Ui.Button("Dismiss", Close));
        _dismiss.Tick += (_, _) => Close();
        Opened += (_, _) =>
        {
            var screen = Screens.Primary;
            if (screen != null)
            {
                var area = screen.WorkingArea;
                Position = new Avalonia.PixelPoint(area.Right - (int)(Width * DesktopScaling) - 24, area.Y + 24);
            }
            _dismiss.Start();
        };
        Closed += (_, _) => _dismiss.Stop();
    }
}
