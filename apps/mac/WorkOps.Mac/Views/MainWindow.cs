using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using WinWork.Core.FileSharing;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Views;

public sealed class MainWindow : GlassWindow
{
    /// <summary>Drag payload: the dragged item's id (in-app only).</summary>
    public const string LinkFormat = "application/x-workops-link-id";
    private readonly MacWorkspace _workspace;
    private IReadOnlyList<Link> _library = [];
    private IReadOnlyList<LinkTreeNode> _roots = [];
    private int? _folder;
    private bool _syncingTree;
    private Point? _dragStart;
    private TreeViewItem? _dropTarget;
    private readonly ListBox _links = new() { Background = Brushes.Transparent };
    private readonly TreeView _tree = new() { Background = Brushes.Transparent };
    private readonly TextBlock _treeEmpty = Ui.Text("No folders or items yet.", 12, Ui.Muted);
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
    public event Action? TimesRequested;
    public event Action? FilesRequested;
    public event Action? ChatRequested;
    private readonly Button _chat;
    public event Action? TagsRequested;
    public event Action? HotNavsRequested;
    public event Action? TransferRequested;
    /// <summary>Notes, sticky notes, whiteboards, spreadsheets and web services open in their own windows.</summary>
    public event Func<Link, Task>? ItemWindowRequested;
    /// <summary>Which list the main pane shows: the library (folders), favorites or recently opened items.</summary>
    public enum LibraryView { Library, Favorites, Recent }
    private LibraryView _view = LibraryView.Library;
    private ItemClipboard? _clipboard;
    private readonly List<Button> _viewButtons = [];
    public LibraryView View => _view;
    public ItemClipboard? ItemClip => _clipboard;

    /// <summary>The folder/item hierarchy currently shown in the navigation tree.</summary>
    public IReadOnlyList<LinkTreeNode> TreeRoots => _roots;
    /// <summary>The folder whose contents the list shows (null = top level).</summary>
    public int? CurrentFolder => _folder;

    public MainWindow(MacWorkspace workspace)
    {
        _workspace = workspace;
        Title = "WorkOps";
        Width = 1300; Height = 720; MinWidth = 960; MinHeight = 500;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("220,280,*") };
        var all = Ui.IconButton(Icons.Link, "All items", ShowAllLinks, "nav", "selected");
        var favorites = Ui.IconButton(Icons.Star, "Favorites", () => ShowView(LibraryView.Favorites), "nav");
        var recent = Ui.IconButton(Icons.Clock, "Recently opened", () => ShowView(LibraryView.Recent), "nav");
        _viewButtons.AddRange([all, favorites, recent]);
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
        _chat = Ui.IconButton(Icons.Chat, ChatText.Title, () => ChatRequested?.Invoke(), "nav");
        var sidebar = new StackPanel { Spacing = 2, Children =
        {
            brand, library, all, favorites, recent,
            tools,
            Ui.IconButton(Icons.Todo, "To-dos", () => TodosRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Bell, "Notifications", () => NotificationsRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Note, "Quick notes", () => QuickNotesRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Cloud, "Weather", () => WeatherRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Clock, "Recent files", () => RecentRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Timer, "Times", () => TimesRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Tag, "Tags", () => TagsRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Folder, "Hot Navs", () => HotNavsRequested?.Invoke(), "nav"),
            _chat,
            Ui.IconButton(Icons.Share, "Share files", () => FilesRequested?.Invoke(), "nav"),
            Ui.IconButton(Icons.Transfer, "Import & export", () => TransferRequested?.Invoke(), "nav"),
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
        var treePane = BuildTreePane();
        Grid.SetColumn(treePane, 1); grid.Children.Add(treePane);
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(32, 28, 32, 20) };
        Grid.SetColumn(right, 2); grid.Children.Add(right);
        var header = new DockPanel { LastChildFill = true };
        var add = Ui.IconButton(Icons.Plus, "New item", () => _ = Run(() => EditAsync(null)), "accent");
        add.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(add, Dock.Right); header.Children.Add(add);
        var titles = Ui.Stack(_heading, _count); titles.Spacing = 4;
        header.Children.Add(titles); right.Children.Add(header);
        _search.Margin = new Thickness(0, 20, 0, 14);
        Grid.SetRow(_search, 1); right.Children.Add(_search);
        _search.TextChanged += (_, _) => { ShowTree(); ShowLinks(); };
        _links.ItemTemplate = new FuncDataTemplate<Link>((link, _) =>
        {
            if (link == null) return new Border();
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("44,*,Auto") };
            var supported = MacLinkOpener.SupportedTypes.Contains(link.Type);
            if (!supported) row.Opacity = 0.6;
            var (icon, tint) = LinkTypeVisuals.For(link.Type);
            var badge = new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.Parse(tint), 0.16), HorizontalAlignment = HorizontalAlignment.Left,
                Child = Ui.Icon(icon, 16, Brush.Parse(tint))
            };
            ((Viewbox)badge.Child).HorizontalAlignment = HorizontalAlignment.Center;
            row.Children.Add(badge);
            var detail = Ui.Stack(Ui.Styled(link.Name, "rowTitle"), Ui.Text(LinkTypeVisuals.Describe(link), 12, Ui.Muted));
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
        _links.ContextRequested += (_, e) =>
        {
            if (_links.SelectedItem is Link selected) { _links.ContextMenu = BuildItemMenu(selected); }
            else _links.ContextMenu = BuildBlankMenu(_folder);
        };
        KeyDown += (_, e) => { if (HandleShortcut(e.Key, e.KeyModifiers)) e.Handled = true; };
        _links.SelectionChanged += (_, _) => UpdateActions();
        Grid.SetRow(_links, 2); right.Children.Add(_links);
        _open = Ui.IconButton(Icons.Open, "Open", () => _ = Run(OpenSelectedAsync), "accent");
        _edit = Ui.IconButton(Icons.Edit, "Edit", () => { if (_links.SelectedItem is Link selected) _ = Run(() => EditAsync(selected)); });
        _delete = Ui.IconButton(Icons.Trash, "Delete", () => { if (_links.SelectedItem is Link selected) _ = Run(() => DeleteAsync(selected)); }, "danger");
        _up = Ui.IconButton(Icons.Up, "All links", ShowAllLinks, "ghost");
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

    /// <summary>The navigation tree pane: folders and every item type, like the Windows main tree.</summary>
    private Control BuildTreePane()
    {
        var title = Ui.Styled("FOLDERS & ITEMS", "section");
        title.VerticalAlignment = VerticalAlignment.Center;
        var newFolder = new Button { Content = Ui.Icon(Icons.Plus, 14), Padding = new Thickness(7, 5), MinHeight = 26 };
        newFolder.Classes.Add("ghost");
        ToolTip.SetTip(newFolder, "New folder");
        newFolder.Click += (_, _) => _ = Run(() => EditAsync(null, FolderForNewItem(), LinkType.Folder));
        var header = new DockPanel { Margin = new Thickness(18, 28, 10, 8) };
        DockPanel.SetDock(newFolder, Dock.Right);
        header.Children.Add(newFolder); header.Children.Add(title);

        _tree.Classes.Add("library");
        _tree.Margin = new Thickness(8, 0, 8, 12);
        _tree.ItemTemplate = new FuncTreeDataTemplate<LinkTreeNode>((node, _) => BuildTreeRow(node), node => node.Children);
        // Expansion follows the node (restored from Link.IsExpanded, as on Windows) and user toggles flow back.
        _tree.Styles.Add(new Style(x => x.OfType<TreeViewItem>())
        {
            Setters = { new Setter(TreeViewItem.IsExpandedProperty, new Binding(nameof(LinkTreeNode.IsExpanded), BindingMode.TwoWay)) }
        });
        _tree.SelectionChanged += (_, _) => { if (!_syncingTree && _tree.SelectedItem is LinkTreeNode node) ShowNode(node); };
        _tree.DoubleTapped += (_, e) =>
        {
            // Folders expand/collapse natively on double-click; items open.
            if ((e.Source as StyledElement)?.DataContext is LinkTreeNode { IsFolder: false } node) _ = Run(() => OpenAsync(node.Link));
        };
        _tree.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || _tree.SelectedItem is not LinkTreeNode node) return;
            e.Handled = true;
            if (node.IsFolder) node.IsExpanded = !node.IsExpanded;
            else _ = Run(() => OpenAsync(node.Link));
        }, RoutingStrategies.Tunnel);
        _tree.ContextMenu = new ContextMenu { ItemsSource = new Control[]
        {
            Item("New item…", () => _ = Run(() => EditAsync(null, null, null))),
            Item("New folder…", () => _ = Run(() => EditAsync(null, null, LinkType.Folder))),
            Item("Paste at top level", () => _ = Run(() => PasteAsync(null)), _clipboard != null),
            new Separator(),
            Item("Refresh", () => _ = Run(RefreshAsync))
        } };
        _tree.ContextRequested += (_, _) => _tree.ContextMenu = BuildBlankMenu(null);
        DragDrop.SetAllowDrop(_tree, true);
        _tree.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            var dragged = DraggedLink(e);
            var target = (e.Source as StyledElement)?.DataContext as LinkTreeNode;
            var valid = dragged != null && LinkTreeModel.ResolveDrop(_library, dragged, target?.Link) != null;
            e.DragEffects = valid ? DragDropEffects.Move : DragDropEffects.None;
            SetDropTarget(valid && target != null ? (e.Source as Visual)?.FindAncestorOfType<TreeViewItem>(true) : null);
        });
        _tree.AddHandler(DragDrop.DragLeaveEvent, (_, _) => SetDropTarget(null));
        _tree.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            SetDropTarget(null);
            if (DraggedLink(e) is not { } dragged) return;
            var target = ((e.Source as StyledElement)?.DataContext as LinkTreeNode)?.Link;
            e.DragEffects = DragDropEffects.Move;
            _ = Run(() => MoveAsync(dragged, target));
        });

        _treeEmpty.Margin = new Thickness(18, 4, 18, 0);
        var pane = new DockPanel();
        DockPanel.SetDock(header, Dock.Top); DockPanel.SetDock(_treeEmpty, Dock.Top);
        pane.Children.Add(header); pane.Children.Add(_treeEmpty); pane.Children.Add(_tree);
        return new Border
        {
            Background = Brush.Parse("#1A10141C"), BorderBrush = Brush.Parse("#14FFFFFF"),
            BorderThickness = new Thickness(0, 0, 1, 0), Child = pane
        };
    }

    private Control BuildTreeRow(LinkTreeNode node)
    {
        var (icon, tint) = LinkTypeVisuals.For(node.Link.Type);
        var glyph = Ui.Icon(icon, 13, Brush.Parse(tint));
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.Parse(tint), 0.16), Child = glyph
        };
        var name = new TextBlock
        {
            Text = node.Name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 0, 0)
        };
        Grid.SetColumn(name, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Background = Brushes.Transparent, Children = { badge, name } };
        if (!node.IsSupported) row.Opacity = 0.55;
        ToolTip.SetTip(row, node.IsSupported ? LinkTypeVisuals.Describe(node.Link) : $"{node.Link.Type} item: opens in the Windows app");
        row.ContextMenu = BuildNodeMenu(node);
        row.PointerPressed += (_, e) => _dragStart = e.GetCurrentPoint(row).Properties.IsLeftButtonPressed ? e.GetPosition(this) : null;
        row.PointerReleased += (_, _) => _dragStart = null;
        row.PointerMoved += async (_, e) =>
        {
            if (_dragStart is not { } start || !e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) return;
            var point = e.GetPosition(this);
            if (Math.Abs(point.X - start.X) < 6 && Math.Abs(point.Y - start.Y) < 6) return;
            _dragStart = null;
            try
            {
                var data = new DataObject();
                data.Set(LinkFormat, node.Link.Id.ToString());
                await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
            }
            catch (Exception ex) { Status.Text = ex.Message; Status.Classes.Add("error"); }
            finally { SetDropTarget(null); }
        };
        return row;
    }

    /// <summary>Row menu with the Windows tree's actions.</summary>
    public ContextMenu BuildNodeMenu(LinkTreeNode node) => BuildItemMenu(node.Link);

    /// <summary>The Windows item context menu: open, edit, rename, cut/copy/paste, duplicate, favorite, copy URL, add, move, delete.</summary>
    public ContextMenu BuildItemMenu(Link link)
    {
        var supported = MacLinkOpener.SupportedTypes.Contains(link.Type);
        var folder = link.Type == LinkType.Folder;
        var here = folder ? link.Id : link.ParentId;
        var items = new List<Control>
        {
            Item(folder ? "Show contents" : "Open", () => _ = Run(() => OpenAsync(link)), supported),
            Item("Edit…", () => _ = Run(() => EditAsync(link)), supported),
            Item("Rename…", () => _ = Run(() => RenameAsync(link))),
            new Separator(),
            Item("Cut", () => SetClipboard(link, true)),
            Item("Copy", () => SetClipboard(link, false)),
            Item(folder ? "Paste into folder" : "Paste here", () => _ = Run(() => PasteAsync(here)), _clipboard != null),
            Item("Duplicate", () => _ = Run(() => DuplicateAsync(link))),
            new Separator(),
            Item(link.IsFavorite ? "Remove from Favorites" : "Add to Favorites", () => _ = Run(() => ToggleFavoriteAsync(link))),
        };
        if (!string.IsNullOrWhiteSpace(link.Url) && MacLinkOpener.UsesUrl(link.Type))
            items.Add(Item(link.Type is LinkType.WebUrl or LinkType.WebView ? "Copy URL" : "Copy path", () => _ = Run(() => CopyTextAsync(link.Url!))));
        if (link.Type is LinkType.FilePath or LinkType.FolderPath or LinkType.Application && !string.IsNullOrWhiteSpace(link.Url))
        {
            items.Add(Item("Show in Finder", () => _ = Run(() => _workspace.RevealAsync(link.Url!))));
            if (_workspace.Files.Enabled) items.Add(ShareMenu(link.Url!));
        }
        if (link.Type == LinkType.Server)
            items.Add(Item("Copy password", () => _ = Run(() => CopyPasswordAsync(link))));
        items.AddRange([
            new Separator(),
            Item("New item here…", () => _ = Run(() => EditAsync(null, here, null))),
            Item("New folder here…", () => _ = Run(() => EditAsync(null, here, LinkType.Folder))),
            Item("Move to top level", () => _ = Run(() => MoveAsync(link, null)), link.ParentId != null),
            new Separator(),
            Item("Delete…", () => _ = Run(() => DeleteAsync(link))),
            new Separator(),
            Item("Refresh", () => _ = Run(RefreshAsync))
        ]);
        return new ContextMenu { ItemsSource = items };
    }

    /// <summary>How many chat messages wait to be read, behind the button's name.</summary>
    public void ShowUnread(int count)
    {
        var label = count == 0 ? ChatText.Title : $"{ChatText.Title} ({(count > 99 ? "99+" : count)})";
        ((TextBlock)((StackPanel)_chat.Content!).Children[1]).Text = label; ToolTip.SetTip(_chat, label);
    }

    /// <summary>"Send to device": one entry per paired computer, and the shelf.</summary>
    private MenuItem ShareMenu(string path)
    {
        var there = File.Exists(path) || Directory.Exists(path);
        var choices = _workspace.Files.Peers().Select(peer => Item(peer.Online ? peer.Name : peer.Name + " (when it connects)", () => _ = Run(async () =>
        {
            var count = await _workspace.Files.SendAsync([path], peer);
            Status.Text = $"Sending {WinWork.Core.FileSharing.FileShareText.Files(count)} to {peer.Name}. Share files shows how far it is.";
        }))).Cast<Control>().ToList();
        if (choices.Count > 0) choices.Add(new Separator());
        choices.Add(Item("Put on the shelf", () => _ = Run(async () => { await _workspace.Files.Engine.ShelveAsync([path]); Status.Text = "It is on the shelf in Share files."; })));
        return new MenuItem { Header = "Send to device", IsEnabled = there, ItemsSource = choices };
    }

    /// <summary>Menu for empty space in the list or tree: add, paste and refresh.</summary>
    public ContextMenu BuildBlankMenu(int? folder) => new()
    {
        ItemsSource = new Control[]
        {
            Item("New item…", () => _ = Run(() => EditAsync(null, folder, null))),
            Item("New folder…", () => _ = Run(() => EditAsync(null, folder, LinkType.Folder))),
            Item("Paste", () => _ = Run(() => PasteAsync(folder)), _clipboard != null),
            new Separator(),
            Item("Refresh", () => _ = Run(RefreshAsync))
        }
    };

    private Link? Selected => _links.SelectedItem as Link ?? (_tree.SelectedItem as LinkTreeNode)?.Link;

    /// <summary>Cmd+C/X/V copy, cut and paste items, Cmd+D duplicates, Cmd+N adds, Cmd+Delete deletes, Cmd+F searches.</summary>
    public bool HandleShortcut(Key key, KeyModifiers modifiers)
    {
        if (FocusManager?.GetFocusedElement() is TextBox) return false; // Let text fields keep their own copy/paste.
        if (modifiers != KeyModifiers.Meta && modifiers != (KeyModifiers.Meta | KeyModifiers.Shift)) return false;
        var selected = Selected;
        var shift = modifiers.HasFlag(KeyModifiers.Shift);
        switch (key)
        {
            case Key.C when selected != null: SetClipboard(selected, false); return true;
            case Key.X when selected != null: SetClipboard(selected, true); return true;
            case Key.V when _clipboard != null: _ = Run(() => PasteAsync(FolderForNewItem())); return true;
            case Key.D when selected != null: _ = Run(() => DuplicateAsync(selected)); return true;
            case Key.N: _ = Run(() => EditAsync(null, FolderForNewItem(), shift ? LinkType.Folder : null)); return true;
            case Key.Back or Key.Delete when selected != null: _ = Run(() => DeleteAsync(selected)); return true;
            case Key.F: FocusSearch(); return true;
            case Key.R when selected != null && shift: _ = Run(() => RenameAsync(selected)); return true;
            default: return false;
        }
    }

    public void SetClipboard(Link link, bool cut)
    {
        _clipboard = new ItemClipboard(link.Id, cut);
        Status.Classes.Remove("error");
        Status.Text = cut ? $"Cut “{link.Name}”. Choose a folder and paste." : $"Copied “{link.Name}”. Choose a folder and paste.";
    }

    public async Task PasteAsync(int? folder)
    {
        if (_clipboard is not { } clip) return;
        var target = folder != null && _library.FirstOrDefault(l => l.Id == folder) is { Type: not LinkType.Folder } item ? item.ParentId : folder;
        var copy = await _workspace.PasteAsync(clip, target);
        if (clip.IsCut) _clipboard = null; // A cut pastes once, like Windows.
        await RefreshAsync();
        SelectInTree(copy?.Id ?? clip.Id);
        var where = target == null ? "the top level" : "“" + (_library.FirstOrDefault(l => l.Id == target)?.Name ?? "folder") + "”";
        Status.Text = clip.IsCut ? $"Moved to {where}." : $"Pasted a copy into {where}.";
    }

    public async Task DuplicateAsync(Link link)
    {
        var copy = await _workspace.DuplicateAsync(link.Id, link.ParentId);
        await RefreshAsync();
        SelectInTree(copy.Id);
        Status.Text = $"Duplicated as “{copy.Name}”.";
    }

    private async Task RenameAsync(Link link)
    {
        var dialog = new InputWindow("Rename", "Enter a new name.", link.Name, "Rename");
        dialog.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        if (await dialog.ShowDialog<string?>(this) is { } name && name.Trim() != link.Name)
        {
            await _workspace.RenameAsync(link.Id, name);
            await RefreshAsync();
        }
    }

    public async Task ToggleFavoriteAsync(Link link)
    {
        await _workspace.SetFavoriteAsync(link.Id, !link.IsFavorite);
        await RefreshAsync();
        Status.Text = link.IsFavorite ? $"Removed “{link.Name}” from Favorites." : $"Added “{link.Name}” to Favorites.";
    }

    private async Task CopyTextAsync(string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } board) { await board.SetTextAsync(text); Status.Text = "Copied."; }
    }

    private async Task CopyPasswordAsync(Link link)
    {
        var password = await _workspace.ReadServerPasswordAsync(link)
            ?? throw new InvalidOperationException("No password is saved for this server on this Mac. Edit it to add one.");
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } board)
        {
            await board.SetTextAsync(password);
            Status.Text = "Password copied. It clears from the clipboard in 60 seconds.";
            _ = Task.Delay(TimeSpan.FromSeconds(60)).ContinueWith(async _ =>
            {
                if (await board.GetTextAsync() == password) await board.SetTextAsync("");
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    private static MenuItem Item(string header, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }

    private Link? DraggedLink(DragEventArgs e) =>
#pragma warning disable CS0618 // IDataObject is the drag payload API on Avalonia 11.
        e.Data.Get(LinkFormat) is string text && int.TryParse(text, out var id) ? _library.FirstOrDefault(l => l.Id == id) : null;
#pragma warning restore CS0618

    private void SetDropTarget(TreeViewItem? item)
    {
        if (ReferenceEquals(item, _dropTarget)) return;
        _dropTarget?.Classes.Remove("dropTarget");
        _dropTarget = item;
        _dropTarget?.Classes.Add("dropTarget");
    }

    private string QueryText => _search.Text?.Trim() ?? "";

    private int? FolderForNewItem() => _tree.SelectedItem is LinkTreeNode node
        ? node.IsFolder ? node.Link.Id : node.Link.ParentId
        : _folder;

    private void ShowAllLinks()
    {
        _view = LibraryView.Library;
        _folder = null; _search.Text = ""; ShowLinks(); SelectInTree(null);
    }

    /// <summary>Favorites and Recently opened, like the Windows Quick Access sidebar.</summary>
    public void ShowView(LibraryView view)
    {
        _view = view;
        if (view != LibraryView.Library) _folder = null;
        ShowLinks();
    }

    private void MarkView()
    {
        for (var i = 0; i < _viewButtons.Count; i++)
            if (i == (int)_view) _viewButtons[i].Classes.Add("selected"); else _viewButtons[i].Classes.Remove("selected");
    }

    public void FocusSearch() { _search.Focus(); _search.SelectAll(); }
    /// <summary>Selection-dependent actions are disabled (not silently ignored) without a selection.</summary>
    private void UpdateActions()
    {
        var link = _links.SelectedItem as Link;
        _open.IsEnabled = _edit.IsEnabled = link != null && MacLinkOpener.SupportedTypes.Contains(link.Type);
        _up.IsVisible = _folder != null && _view == LibraryView.Library;
        _delete.IsEnabled = link != null;
    }
    public async Task RefreshAsync()
    {
        _library = await _workspace.ReadLibraryAsync();
        if (_folder != null && _library.All(l => l.Id != _folder)) _folder = null;
        ShowTree();
        ShowLinks();
    }

    /// <summary>Rebuilds the tree, keeping the selection; while searching only matches and their folders remain.</summary>
    private void ShowTree()
    {
        var selected = (_tree.SelectedItem as LinkTreeNode)?.Link.Id;
        var query = QueryText;
        _roots = LinkTreeModel.Build(_library, query, query.Length == 0 ? PersistExpansion : null);
        _syncingTree = true;
        try { _tree.ItemsSource = _roots; }
        finally { _syncingTree = false; }
        _treeEmpty.Text = query.Length == 0 ? "No folders or items yet." : "No matches.";
        _treeEmpty.IsVisible = _roots.Count == 0;
        if (selected != null) SelectInTree(selected);
    }

    private async void PersistExpansion(LinkTreeNode node, bool expanded)
    {
        try { await _workspace.SetExpandedAsync(node.Link.Id, expanded); }
        catch (Exception ex) { Status.Text = ex.Message; Status.Classes.Add("error"); }
    }

    /// <summary>Selects a tree node without redirecting the list, revealing its folders for display.</summary>
    public void SelectInTree(int? id)
    {
        var node = id == null ? null : LinkTreeModel.Find(_roots, id.Value);
        for (var parent = node?.Parent; parent != null; parent = parent.Parent) parent.ShowExpanded();
        _syncingTree = true;
        try { _tree.SelectedItem = node; }
        finally { _syncingTree = false; }
    }

    /// <summary>Tree selection drives the list: a folder shows its contents, an item shows its folder with it selected.</summary>
    public void ShowNode(LinkTreeNode node)
    {
        _view = LibraryView.Library;
        if (QueryText.Length == 0)
        {
            _folder = node.IsFolder ? node.Link.Id : node.Link.ParentId;
            ShowLinks();
        }
        if (!node.IsFolder && _links.ItemsSource is IEnumerable<Link> rows)
            _links.SelectedItem = rows.FirstOrDefault(l => l.Id == node.Link.Id);
    }

    private void ShowLinks()
    {
        var query = QueryText;
        IEnumerable<Link> source = _view switch
        {
            LibraryView.Favorites => _library.Where(l => l.IsFavorite),
            LibraryView.Recent => _library.Where(l => l.LastAccessedAt != null),
            _ => _library
        };
        Link[] rows;
        if (_view == LibraryView.Recent)
            rows = source.Where(l => query.Length == 0 || LinkTreeModel.Matches(l, query))
                .OrderByDescending(l => l.LastAccessedAt).Take(50).ToArray();
        else if (_view == LibraryView.Favorites)
            rows = source.Where(l => query.Length == 0 || LinkTreeModel.Matches(l, query)).OrderBy(l => l.Name).ToArray();
        else
            rows = source.Where(l => query.Length == 0 ? l.ParentId == _folder : LinkTreeModel.Matches(l, query))
                .OrderBy(l => l.Type != LinkType.Folder).ThenBy(l => l.SortOrder).ThenBy(l => l.Name).ToArray();
        _links.ItemsSource = rows;
        _heading.Text = _view switch
        {
            LibraryView.Favorites => "Favorites",
            LibraryView.Recent => "Recently opened",
            _ => _folder == null ? "All items" : _library.FirstOrDefault(l => l.Id == _folder)?.Name ?? "Folder"
        };
        _count.Text = rows.Length == 0
            ? _view switch
            {
                LibraryView.Favorites => "No favorites yet. Right-click an item and choose Add to Favorites.",
                LibraryView.Recent => "No recently opened items.",
                _ => "Nothing here yet. Add an item or capture a quick note."
            }
            : $"{rows.Length} {(rows.Length == 1 ? "item" : "items")} · double-click to open";
        MarkView();
        UpdateActions();
    }
    private async Task OpenSelectedAsync()
    {
        if (_links.SelectedItem is Link link) await OpenAsync(link);
    }

    /// <summary>Folders show their contents; notes open in the editor; Windows-only types explain themselves.</summary>
    public async Task OpenAsync(Link link)
    {
        if (link.Type == LinkType.Folder)
        {
            _folder = link.Id; _search.Text = ""; ShowLinks();
            SelectInTree(link.Id);
            LinkTreeModel.Find(_roots, link.Id)?.ShowExpanded();
        }
        else if (!MacLinkOpener.SupportedTypes.Contains(link.Type))
            throw new InvalidOperationException($"“{link.Name}” is a {link.Type} item. Open it in the Windows app.");
        else if (link.Type is LinkType.Notes or LinkType.StickyNote or LinkType.Whiteboard or LinkType.Spreadsheet or LinkType.WebService
                 && ItemWindowRequested != null)
        {
            await ItemWindowRequested(link);
            await _workspace.MarkOpenedAsync(link.Id);
        }
        else if (link.Type is LinkType.Notes or LinkType.StickyNote) await EditAsync(link);
        else
        {
            var notice = await _workspace.OpenAsync(link);
            Status.Text = notice ?? link.Type switch
            {
                LinkType.WebView => "Opened in your default browser (Web view items have no embedded browser on Mac).",
                LinkType.Slideshow => "Opened the slideshow pages in your default browser.",
                _ => ""
            };
        }
    }

    /// <summary>Moves with the Windows drop rules (folder → inside, item → after it, empty space → top level).</summary>
    public async Task MoveAsync(Link dragged, Link? target)
    {
        if (target?.Id == dragged.Id) return;
        var placement = LinkTreeModel.ResolveDrop(_library, dragged, target)
            ?? throw new InvalidOperationException("A folder can't be moved into itself or one of its subfolders.");
        await _workspace.MoveAsync(dragged.Id, placement.ParentId, placement.SortOrder);
        await RefreshAsync();
        SelectInTree(dragged.Id);
        var parent = placement.ParentId == null ? null : _library.FirstOrDefault(l => l.Id == placement.ParentId);
        Status.Text = parent == null ? $"Moved “{dragged.Name}” to the top level." : $"Moved “{dragged.Name}” to “{parent.Name}”.";
    }

    private Task EditAsync(Link? link) => EditAsync(link, _folder, null);
    private async Task EditAsync(Link? link, int? parent, LinkType? type)
    {
        // New is always explicit; Edit without a selection must not create a blank link.
        var window = new LinkEditorWindow(_workspace, link, parent, type, _library);
        window.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        await window.ShowDialog(this);
        await RefreshAsync();
    }
    private async Task DeleteAsync(Link link)
    {
        var dialog = new ConfirmWindow($"Delete “{link.Name}”?",
            link.Type == LinkType.Folder ? "This also deletes all items in this folder. This cannot be undone."
                : "This removes the item from WorkOps. It does not delete the file on disk.");
        if (await dialog.ShowDialog<bool>(this)) { await _workspace.DeleteAsync(link.Id); await RefreshAsync(); }
    }
}

public sealed class ConfirmWindow : GlassWindow
{
    public ConfirmWindow(string title, string message, string confirm = "Delete", string cancel = "Cancel", string windowTitle = "Confirm deletion")
    {
        Title = windowTitle; Width = 460; Height = 260; CanResize = false;
        var delete = Ui.Button(confirm, () => Close(true), true);
        Content = Frame(title, message, new Border(), new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12, Children =
            {
                Ui.Button(cancel, () => Close(false)),
                delete
            }
        });
    }
}

/// <summary>Single-line text prompt (Rename, new sheet name…). Returns the text, or null when cancelled.</summary>
public sealed class InputWindow : GlassWindow
{
    public TextBox Input { get; }
    public InputWindow(string title, string message, string value, string action)
    {
        Title = title; Width = 460; Height = 280; CanResize = false;
        Input = Ui.Input("", value);
        Input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Close(Input.Text); } };
        Opened += (_, _) => { Input.Focus(); Input.SelectAll(); };
        Content = Frame(title, message, Input, new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12, Children =
            {
                Ui.Button("Cancel", () => Close(null)),
                Ui.Button(action, () => Close(Input.Text), true)
            }
        });
    }
}
