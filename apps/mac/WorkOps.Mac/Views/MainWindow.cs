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
    private readonly TextBox _search = Ui.Search("Search names, links and tags…");
    private readonly TextBlock _heading = Ui.Styled("All links", "title");
    private readonly TextBlock _count = Ui.Text("", 13, Ui.Muted);
    private readonly StackPanel _actions;
    private readonly Button _open, _edit, _delete, _up;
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
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("220,*") };
        var all = Ui.IconButton(Icons.Link, "All links", () => { _folder = null; _search.Text = ""; ShowLinks(); }, "nav", "selected");
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(6, 0, 0, 2),
            Children =
            {
                new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Background = Ui.Accent,
                    Child = new TextBlock { Text = "W", FontWeight = FontWeight.Bold, FontSize = 16,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } },
                new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children =
                    { Ui.Styled("WorkOps", "brand"), Ui.Text("Your everyday workspace", 11, Ui.Muted) } }
            }
        };
        var library = Ui.Styled("LIBRARY", "section"); library.Margin = new Thickness(10, 14, 0, 2);
        var tools = Ui.Styled("TOOLS", "section"); tools.Margin = new Thickness(10, 14, 0, 2);
        var sidebar = new StackPanel { Spacing = 2, Children =
        {
            brand, library, all,
            tools,
            Ui.IconButton(Icons.Todo, "To-dos", () => TodosRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Bell, "Notifications", () => NotificationsRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Note, "Quick notes", () => QuickNotesRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Cloud, "Weather", () => WeatherRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Clock, "Recent items", () => RecentRequested?.Invoke(), "nav"),
        } };
        var settings = Ui.IconButton(Icons.Settings, "Settings", () => SettingsRequested?.Invoke(), "nav");
        var railContent = new DockPanel { Margin = new Thickness(12, 24, 12, 16) };
        DockPanel.SetDock(settings, Dock.Bottom);
        railContent.Children.Add(settings); railContent.Children.Add(sidebar);
        var rail = new Border
        {
            Background = Brush.Parse("#3310141C"), BorderBrush = Brush.Parse("#1AFFFFFF"),
            BorderThickness = new Thickness(0, 0, 1, 0), Child = railContent
        };
        grid.Children.Add(rail);
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(32, 28, 32, 20) };
        Grid.SetColumn(right, 1); grid.Children.Add(right);
        var header = new DockPanel { LastChildFill = true };
        var add = Ui.IconButton(Icons.Plus, "New link", () => _ = Run(() => EditAsync(null)), "accent");
        add.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(add, Dock.Right); header.Children.Add(add);
        var titles = Ui.Stack(_heading, _count); titles.Spacing = 4;
        header.Children.Add(titles); right.Children.Add(header);
        _search.Margin = new Thickness(0, 20, 0, 14);
        Grid.SetRow(_search, 1); right.Children.Add(_search);
        _search.TextChanged += (_, _) => ShowLinks();
        _links.ItemTemplate = new FuncDataTemplate<Link>((link, _) =>
        {
            if (link == null) return new Border();
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("44,*,Auto") };
            var (icon, tint) = link.Type switch
            {
                LinkType.Folder => (Icons.Folder, "#F5B942"),
                LinkType.Notes or LinkType.StickyNote => (Icons.Note, "#B18CFF"),
                LinkType.FolderPath => (Icons.Folder, "#5AC8FA"),
                _ => (Icons.External, "#5AA9FF")
            };
            var badge = new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.Parse(tint), 0.16), HorizontalAlignment = HorizontalAlignment.Left,
                Child = Ui.Icon(icon, 16, Brush.Parse(tint))
            };
            ((Viewbox)badge.Child).HorizontalAlignment = HorizontalAlignment.Center;
            row.Children.Add(badge);
            var detail = Ui.Stack(Ui.Styled(link.Name, "rowTitle"),
                Ui.Text(link.Type is LinkType.Notes or LinkType.StickyNote ? "Note · " + (link.NotesSearchText ?? "").Split('\n')[0]
                    : link.Url ?? "Folder", 12, Ui.Muted));
            detail.Children.Add(new WrapPanel
            {
                Children =
                {
                    new TextBlock { Text = "Created " + WinWork.Core.Utils.ItemTimestampFormatter.Format(link.CreatedAt),
                        FontSize = 10, Foreground = Brush.Parse("#7F8694"), Margin = new Thickness(0, 0, 12, 0) },
                    Ui.Text("Updated " + WinWork.Core.Utils.ItemTimestampFormatter.Format(link.UpdatedAt), 10, Brush.Parse("#7F8694"))
                }
            });
            detail.Spacing = 3;
            Grid.SetColumn(detail, 1); row.Children.Add(detail);
            var tags = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 260 };
            foreach (var tag in link.LinkTags)
                tags.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2), Margin = new Thickness(4, 2, 0, 2),
                    Background = Brush.Parse("#260A84FF"),
                    Child = new TextBlock { Text = "#" + tag.Tag.Name, FontSize = 11, Foreground = Brush.Parse("#93BDFC") }
                });
            Grid.SetColumn(tags, 2); row.Children.Add(tags);
            return row;
        });
        _links.DoubleTapped += (_, _) => _ = Run(OpenSelectedAsync);
        _links.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; _ = Run(OpenSelectedAsync); }
        };
        _links.SelectionChanged += (_, _) => UpdateActions();
        Grid.SetRow(_links, 2); right.Children.Add(_links);
        _open = Ui.IconButton(Icons.Open, "Open", () => _ = Run(OpenSelectedAsync), "accent");
        _edit = Ui.IconButton(Icons.Edit, "Edit", () => { if (_links.SelectedItem is Link selected) _ = Run(() => EditAsync(selected)); });
        _delete = Ui.IconButton(Icons.Trash, "Delete", () => _ = Run(DeleteSelectedAsync), "danger");
        _up = Ui.IconButton(Icons.Up, "All links", () => { _folder = null; _search.Text = ""; ShowLinks(); }, "ghost");
        var refresh = Ui.IconButton(Icons.Refresh, "Refresh", () => _ = Run(RefreshAsync), "ghost");
        var bar = new DockPanel { LastChildFill = false };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _open, _edit, _delete } };
        var trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _up, refresh } };
        DockPanel.SetDock(left, Dock.Left); DockPanel.SetDock(trailing, Dock.Right);
        bar.Children.Add(left); bar.Children.Add(trailing);
        _actions = Ui.Stack(Ui.Rule(), bar, Status);
        _actions.Spacing = 10;
        Grid.SetRow(_actions, 3); right.Children.Add(_actions);
        Content = grid;
        UpdateActions();
    }
    public void FocusSearch() { _search.Focus(); _search.SelectAll(); }
    /// <summary>Selection-dependent actions are disabled (not silently ignored) without a selection.</summary>
    private void UpdateActions()
    {
        var selected = _links.SelectedItem is Link;
        _open.IsEnabled = _edit.IsEnabled = _delete.IsEnabled = selected;
        _up.IsVisible = _folder != null;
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
        UpdateActions();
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
        var delete = Ui.Button("Delete", () => Close(true), true);
        Content = Frame(title, message, new Border(), new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12, Children =
            {
                Ui.Button("Cancel", () => Close(false)),
                delete
            }
        });
    }
}
