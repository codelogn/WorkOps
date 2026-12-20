using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Views;

public sealed class MainWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private IReadOnlyList<Link> _library = [];
    private int? _folder;
    private readonly ListBox _links = new() { Background = Brushes.Transparent };
    private readonly TextBox _search = Ui.Input("Search names, links and tags…");
    private readonly TextBlock _heading = Ui.Text("All links", 26);
    private readonly TextBlock _count = Ui.Text("", 13, Ui.Muted);
    private readonly StackPanel _actions;
    public event Action? QuickNotesRequested;
    public event Action? WeatherRequested;
    public event Action? RecentRequested;
    public event Action? SettingsRequested;
    public event Action? TodosRequested;
    public event Action? NotificationsRequested;

    public MainWindow(MacWorkspace workspace)
    {
        _workspace = workspace;
        Title = "WorkOps";
        Width = 1080; Height = 700; MinWidth = 780; MinHeight = 500;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("190,*") };
        var sidebar = Ui.Stack(Ui.Text("WorkOps", 24), Ui.Text("Your everyday workspace", 12, Ui.Muted),
            Ui.Rule(),
            Ui.Button("All links", () => { _folder = null; _search.Text = ""; ShowLinks(); }),
            Ui.Button("To-dos", () => TodosRequested?.Invoke()),
            Ui.Button("Notifications", () => NotificationsRequested?.Invoke()),
            Ui.Button("Quick notes", () => QuickNotesRequested?.Invoke()),
            Ui.Button("Weather", () => WeatherRequested?.Invoke()),
            Ui.Button("Recent items", () => RecentRequested?.Invoke()),
            Ui.Rule(), Ui.Button("Settings", () => SettingsRequested?.Invoke()));
        sidebar.Margin = new Thickness(20, 28);
        var rail = new Border { Background = Brush.Parse("#4410141C"), Child = sidebar };
        grid.Children.Add(rail);
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(28) };
        Grid.SetColumn(right, 1); grid.Children.Add(right);
        var header = new DockPanel { LastChildFill = true };
        var add = Ui.Button("+ New link", () => _ = Run(() => EditAsync(null)), true);
        DockPanel.SetDock(add, Dock.Right); header.Children.Add(add);
        header.Children.Add(Ui.Stack(_heading, _count)); right.Children.Add(header);
        _search.Margin = new Thickness(0, 24, 0, 16);
        Grid.SetRow(_search, 1); right.Children.Add(_search);
        _search.TextChanged += (_, _) => ShowLinks();
        _links.ItemTemplate = new FuncDataTemplate<Link>((link, _) =>
        {
            if (link == null) return new Border();
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("40,*,150"), Margin = new Thickness(4, 6) };
            row.Children.Add(Ui.Text(link.Type == LinkType.Folder ? "▸" :
                link.Type is LinkType.Notes or LinkType.StickyNote ? "≡" : "↗", 23, Brush.Parse("#60A5FA")));
            var detail = Ui.Stack(Ui.Text(link.Name, 15),
                Ui.Text(link.Type is LinkType.Notes or LinkType.StickyNote ? "Note · " + (link.NotesSearchText ?? "").Split('\n')[0]
                    : link.Url ?? "Folder", 12, Ui.Muted));
            detail.Children.Add(new WrapPanel
            {
                Children =
                {
                    new TextBlock { Text = "Created " + WinWork.Core.Utils.ItemTimestampFormatter.Format(link.CreatedAt),
                        FontSize = 10, Foreground = Ui.Muted, Margin = new Thickness(0, 0, 12, 0) },
                    Ui.Text("Updated " + WinWork.Core.Utils.ItemTimestampFormatter.Format(link.UpdatedAt), 10, Ui.Muted)
                }
            });
            detail.Spacing = 5;
            Grid.SetColumn(detail, 1); row.Children.Add(detail);
            var tags = Ui.Text(string.Join("  ", link.LinkTags.Select(t => "#" + t.Tag.Name)), 12, Brush.Parse("#93BDFC"));
            tags.VerticalAlignment = VerticalAlignment.Center;
            tags.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(tags, 2); row.Children.Add(tags);
            return row;
        });
        _links.DoubleTapped += (_, _) => _ = Run(OpenSelectedAsync);
        _links.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; _ = Run(OpenSelectedAsync); }
        };
        Grid.SetRow(_links, 2); right.Children.Add(_links);
        _actions = Ui.Stack(Ui.Rule(), new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Children =
            {
                Ui.Button("Open", () => _ = Run(OpenSelectedAsync)),
                Ui.Button("Edit", () => { if (_links.SelectedItem is Link selected) _ = Run(() => EditAsync(selected)); }),
                Ui.Button("Delete", () => _ = Run(DeleteSelectedAsync)),
                Ui.Button("↑ All links", () => { _folder = null; _search.Text = ""; ShowLinks(); }),
                Ui.Button("Refresh", () => _ = Run(RefreshAsync))
            }
        }, Status);
        Grid.SetRow(_actions, 3); right.Children.Add(_actions);
        Content = grid;
    }
    public async Task RefreshAsync()
    {
        _library = await _workspace.ReadLibraryAsync();
        ShowLinks();
    }
    private void ShowLinks()
    {
        var query = _search.Text?.Trim() ?? "";
        var supported = _library.Where(l => MacLinkOpener.SupportedTypes.Contains(l.Type));
        var rows = supported.Where(l => query.Length == 0 ? l.ParentId == _folder :
            (l.Name + " " + l.Url + " " + l.NotesSearchText + " " +
                string.Join(" ", l.LinkTags.Select(t => t.Tag.Name))).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(l => l.Type != LinkType.Folder).ThenBy(l => l.SortOrder).ThenBy(l => l.Name).ToArray();
        _links.ItemsSource = rows;
        _heading.Text = _folder == null ? "All links" : _library.FirstOrDefault(l => l.Id == _folder)?.Name ?? "Folder";
        _count.Text = rows.Length == 0 ? "No links yet. Add a link or capture a quick note."
            : $"{rows.Length} {(rows.Length == 1 ? "item" : "items")} · double-click to open";
    }
    private async Task OpenSelectedAsync()
    {
        if (_links.SelectedItem is not Link link) return;
        if (link.Type == LinkType.Folder) { _folder = link.Id; _search.Text = ""; ShowLinks(); }
        else if (link.Type is LinkType.Notes or LinkType.StickyNote) await EditAsync(link);
        else await _workspace.OpenAsync(link);
    }
    private async Task EditAsync(Link? link)
    {
        // New is always explicit; Edit without a selection must not create a blank link.
        var window = new LinkEditorWindow(_workspace, link, _folder);
        window.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        await window.ShowDialog(this);
        await RefreshAsync();
    }
    private async Task DeleteSelectedAsync()
    {
        if (_links.SelectedItem is not Link link) return;
        var dialog = new ConfirmWindow($"Delete “{link.Name}”?",
            link.Type == LinkType.Folder ? "This also deletes all items in this folder. This cannot be undone."
                : "This removes the item from WorkOps. It does not delete the file on disk.");
        if (await dialog.ShowDialog<bool>(this)) { await _workspace.DeleteAsync(link.Id); await RefreshAsync(); }
    }
}

public sealed class ConfirmWindow : GlassWindow
{
    public ConfirmWindow(string title, string message)
    {
        Title = "Confirm deletion"; Width = 460; Height = 260; CanResize = false;
        Content = Frame(title, message, new Border(), new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12, Children =
            {
                Ui.Button("Cancel", () => Close(false)),
                Ui.Button("Delete", () => Close(true), true)
            }
        });
    }
}
