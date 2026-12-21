using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WinWork.Core.Services;
using WinWork.Core.Utils;
using WinWork.Models;

namespace WorkOps.Mac.Views;

/// <summary>Tag manager (Windows Tag Management dialog): add, rename, recolour and delete tags.</summary>
public sealed class TagsWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    public ListBox List { get; } = new();
    public TextBox NameBox { get; } = Ui.Input("Tag name");
    public TextBox ColorBox { get; } = Ui.Input("#60A5FA");
    public TextBox DescriptionBox { get; } = Ui.Input("Description (optional)");
    private int _editing;

    public sealed record Row(Tag Tag, int Uses)
    {
        public override string ToString() => Tag.Name;
    }

    public TagsWindow(MacWorkspace workspace)
    {
        _workspace = workspace;
        Title = "WorkOps · Tags"; Width = 640; Height = 640;
        List.ItemTemplate = new FuncDataTemplate<Row>((row, _) => row == null ? new Border() : new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Children =
            {
                new Border { Width = 14, Height = 14, CornerRadius = new(7), VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(MacAppearance.ParseColor(row.Tag.Color)) },
                Ui.Text(row.Tag.Name, 14),
                Ui.Text(row.Uses == 1 ? "1 item" : $"{row.Uses} items", 12, Ui.Muted)
            }
        });
        List.SelectionChanged += (_, _) =>
        {
            if (List.SelectedItem is not Row row) return;
            _editing = row.Tag.Id; NameBox.Text = row.Tag.Name; ColorBox.Text = row.Tag.Color; DescriptionBox.Text = row.Tag.Description ?? "";
        };
        var form = Ui.Stack(Ui.Field("Name", NameBox), Ui.Field("Colour", ColorBox), DescriptionBox,
            TodoWindow.Actions(Ui.Button("Save tag", () => _ = Run(SaveAsync), true),
                Ui.Button("New tag", () => { _editing = 0; List.SelectedItem = null; NameBox.Text = ""; ColorBox.Text = "#60A5FA"; DescriptionBox.Text = ""; }),
                Ui.Button("Delete tag", () => _ = Run(DeleteAsync))));
        var content = new Grid { RowDefinitions = new("*,Auto"), RowSpacing = 16 };
        content.Children.Add(List); Grid.SetRow(form, 1); content.Children.Add(form);
        Content = Frame("Tags", "Rename or recolour a tag everywhere it is used. Deleting a tag never deletes items.", content);
    }

    public async Task RefreshAsync()
    {
        List.ItemsSource = (await _workspace.ReadTagsAsync()).Select(t => new Row(t.Tag, t.Uses)).ToArray();
    }

    public async Task SaveAsync()
    {
        await _workspace.SaveTagAsync(_editing, NameBox.Text ?? "", ColorBox.Text ?? "", string.IsNullOrWhiteSpace(DescriptionBox.Text) ? null : DescriptionBox.Text);
        await RefreshAsync();
        Status.Text = "Tag saved.";
    }

    private async Task DeleteAsync()
    {
        if (List.SelectedItem is not Row row) throw new InvalidOperationException("Choose a tag first.");
        var detail = row.Uses == 0 ? "This tag is not used by any item." : $"It is removed from {row.Uses} item(s). The items stay.";
        if (!await new ConfirmWindow($"Delete the tag “{row.Tag.Name}”?", detail).ShowDialog<bool>(this)) return;
        await _workspace.DeleteTagAsync(row.Tag.Id);
        _editing = 0; NameBox.Text = ""; await RefreshAsync();
    }
}

/// <summary>Hot Nav manager: folder trees shown in the menu bar, each with one or more roots and a depth.</summary>
public sealed class HotNavsWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    public ListBox List { get; } = new();
    public TextBox NameBox { get; } = Ui.Input("Hot Nav name");
    public TextBox RootsBox { get; } = Ui.Input("One absolute folder path per line");
    public TextBox DepthBox { get; } = Ui.Input("8");
    private readonly CheckBox _files = new() { Content = "Show files, not only folders", IsChecked = true };
    private int _editing;

    public HotNavsWindow(MacWorkspace workspace)
    {
        _workspace = workspace;
        Title = "WorkOps · Hot Navs"; Width = 700; Height = 700;
        RootsBox.AcceptsReturn = true; RootsBox.MinHeight = 90;
        List.ItemTemplate = new FuncDataTemplate<HotNav>((nav, _) => nav == null ? new Border() :
            Ui.Stack(Ui.Text(nav.Name, 14), Ui.Text(string.Join("  ·  ", nav.Roots.OrderBy(r => r.SortOrder).Select(r =>
                Directory.Exists(r.Path) ? r.Path : r.Path + " (not on this Mac)")), 12, Ui.Muted)));
        List.SelectionChanged += (_, _) =>
        {
            if (List.SelectedItem is not HotNav nav) return;
            _editing = nav.Id; NameBox.Text = nav.Name; DepthBox.Text = nav.MaxDepth?.ToString() ?? "";
            RootsBox.Text = string.Join("\n", nav.Roots.OrderBy(r => r.SortOrder).Select(r => r.Path)); _files.IsChecked = nav.IncludeFiles;
        };
        var add = Ui.Button("Add folder…", () => _ = Run(async () =>
        {
            var folder = (await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a folder" })).FirstOrDefault()?.TryGetLocalPath();
            if (folder == null) return;
            RootsBox.Text = string.IsNullOrWhiteSpace(RootsBox.Text) ? folder : RootsBox.Text.TrimEnd() + "\n" + folder;
            if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = Path.GetFileName(folder.TrimEnd('/'));
        }));
        var form = Ui.Stack(Ui.Field("Name", NameBox), Ui.Field("Folders", RootsBox), add,
            Ui.Field("Depth (levels shown in the menu, blank for unlimited)", DepthBox), _files,
            TodoWindow.Actions(Ui.Button("Save Hot Nav", () => _ = Run(SaveAsync), true),
                Ui.Button("New Hot Nav", () => { _editing = 0; List.SelectedItem = null; NameBox.Text = RootsBox.Text = ""; DepthBox.Text = "8"; }),
                Ui.Button("Delete", () => _ = Run(DeleteAsync))));
        var content = new Grid { RowDefinitions = new("*,Auto"), RowSpacing = 16 };
        content.Children.Add(List); Grid.SetRow(form, 1); content.Children.Add(form);
        Content = Frame("Hot Navs", "Folder trees in the WorkOps menu bar menu. Paths saved on Windows show as unavailable.", content);
    }

    public async Task RefreshAsync() => List.ItemsSource = (await _workspace.ReadHotNavsAsync()).OrderBy(h => h.SortOrder).ThenBy(h => h.Name).ToArray();

    public async Task SaveAsync()
    {
        int? depth = string.IsNullOrWhiteSpace(DepthBox.Text) ? null : ItemForms.ParsePositive(DepthBox.Text, "Depth", 20);
        await _workspace.SaveHotNavAsync(_editing, NameBox.Text ?? "", (RootsBox.Text ?? "").Split('\n'), depth, _files.IsChecked == true);
        await RefreshAsync();
        Status.Text = "Hot Nav saved. It is in the menu bar menu now.";
    }

    private async Task DeleteAsync()
    {
        if (List.SelectedItem is not HotNav nav) throw new InvalidOperationException("Choose a Hot Nav first.");
        if (!await new ConfirmWindow($"Delete the Hot Nav “{nav.Name}”?", "Only the menu entry is removed. Your folders are not touched.").ShowDialog<bool>(this)) return;
        await _workspace.DeleteHotNavAsync(nav.Id);
        _editing = 0; await RefreshAsync();
    }
}

/// <summary>Import, export and backup (the Windows sidebar Import/Export buttons and Settings → Backup).</summary>
public sealed class TransferWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly CheckBox _container = new() { Content = "Put imported items in a new “Import” folder", IsChecked = true };
    private readonly CheckBox _rename = new() { Content = "Rename items whose name already exists" };
    private readonly CheckBox _colors = new() { Content = "Update colours of existing tags" };
    private readonly CheckBox _settings = new() { Content = "Add settings that are not set here yet (never overwrites)", IsChecked = true };
    public TextBox BackupFolder { get; }

    public TransferWindow(MacWorkspace workspace, string backupFolder)
    {
        _workspace = workspace;
        Title = "WorkOps · Import & export"; Width = 620; Height = 760;
        BackupFolder = Ui.Input(MacWorkspace.DefaultBackupFolder, backupFolder);
        var form = Ui.Stack(
            Ui.Text("Export", 17),
            Ui.Text("A WorkOps export (.json) holds every item, tag, Hot Nav and setting (no passwords or LAN keys). The Windows app imports it.", 12, Ui.Muted),
            TodoWindow.Actions(Ui.Button("Export everything (.json)…", () => _ = Run(() => ExportAsync("json")), true),
                Ui.Button("Bookmarks (.html)…", () => _ = Run(() => ExportAsync("html"))),
                Ui.Button("Spreadsheet (.csv)…", () => _ = Run(() => ExportAsync("csv")))),
            Ui.Rule(), Ui.Text("Import", 17),
            Ui.Text("Choose a WorkOps export from Mac or Windows, a Chrome or Edge “Bookmarks” file, or bookmarks HTML exported from Safari or Firefox. A backup is made first.", 12, Ui.Muted),
            _container, _rename, _colors, _settings,
            Ui.Button("Import a file…", () => _ = Run(ImportAsync), true),
            Ui.Rule(), Ui.Text("Backup", 17),
            Ui.Field("Backup folder", BackupFolder),
            TodoWindow.Actions(Ui.Button("Back up now", () => _ = Run(BackupAsync)),
                Ui.Button("Show backups in Finder", () => _ = Run(() => _workspace.RevealAsync(EnsureFolder())))),
            Ui.Text("Backups are full copies of the database, made safely while WorkOps is open. To restore one, quit WorkOps and replace " + workspace.DatabasePath + " with it.", 12, Ui.Muted));
        Content = Frame("Import & export", "Move your library between Macs, Windows PCs and browsers.", new ScrollViewer { Content = form });
    }

    private string EnsureFolder()
    {
        var folder = string.IsNullOrWhiteSpace(BackupFolder.Text) ? MacWorkspace.DefaultBackupFolder : BackupFolder.Text.Trim();
        if (!Path.IsPathFullyQualified(folder)) throw new ArgumentException("The backup folder must be an absolute path.");
        Directory.CreateDirectory(folder);
        return folder;
    }

    private async Task ExportAsync(string format)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export WorkOps data", SuggestedFileName = $"WorkOps_Export_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.{format}",
            DefaultExtension = format
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        if (format == "json")
        {
            var result = await _workspace.ExportAsync(path);
            Status.Text = $"Exported {result.Links} items, {result.Tags} tags, {result.HotNavs} Hot Navs and {result.Settings} settings.";
        }
        else { await _workspace.ExportItemsAsync(path, format); Status.Text = "Exported to " + Path.GetFileName(path) + "."; }
    }

    private async Task ImportAsync()
    {
        var file = (await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Import into WorkOps", AllowMultiple = false })).FirstOrDefault();
        if (file?.TryGetLocalPath() is not { } path) return;
        Status.Text = "Importing…";
        var result = await _workspace.ImportAsync(path, new WorkOpsImportOptions(_container.IsChecked == true, _rename.IsChecked == true,
            _colors.IsChecked == true, _settings.IsChecked == true));
        Status.Text = $"Imported {result.Links} items, {result.Tags} tags, {result.HotNavs} Hot Navs and {result.Settings} settings" +
            (result.ContainerName != null ? $" into “{result.ContainerName}”." : ".");
    }

    private async Task BackupAsync()
    {
        var folder = EnsureFolder();
        await _workspace.SetSettingAsync("BackupFolder", folder);
        var path = await _workspace.BackupAsync(folder);
        Status.Text = "Backed up to " + Path.GetFileName(path) + ".";
    }
}

/// <summary>Times: to-dos with a due time and a live countdown, like the Windows Times window.</summary>
public sealed class TimesWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly StackPanel _rows = new() { Spacing = 10 };
    private Link[] _items = [];

    public TimesWindow(MacWorkspace workspace)
    {
        _workspace = workspace;
        Title = "WorkOps · Times"; Width = 620; Height = 640;
        _tick.Tick += (_, _) => Render();
        Opened += (_, _) => _tick.Start();
        Closed += (_, _) => _tick.Stop();
        Content = Frame("Times", "Countdowns for to-dos with a due time. Set due times in To-dos.", new ScrollViewer { Content = _rows },
            Ui.Button("Refresh", () => _ = Run(RefreshAsync)));
    }

    public async Task RefreshAsync()
    {
        _items = (await _workspace.ReadLibraryAsync())
            .Where(l => l.Type == LinkType.ToDo && l.StartAt != null && ToDoStatus.Normalize(l.Status) != "Completed")
            .OrderBy(l => l.StartAt).ToArray();
        Render();
    }

    public static string Countdown(DateTime dueUtc, DateTime nowUtc)
    {
        var span = DateTime.SpecifyKind(dueUtc, DateTimeKind.Utc) - nowUtc;
        var overdue = span < TimeSpan.Zero;
        span = span.Duration();
        var text = span.TotalDays >= 1 ? $"{(int)span.TotalDays}d {span.Hours}h {span.Minutes}m"
            : span.TotalHours >= 1 ? $"{span.Hours}h {span.Minutes}m {span.Seconds}s" : $"{span.Minutes}m {span.Seconds}s";
        return overdue ? "Overdue by " + text : "In " + text;
    }

    private void Render()
    {
        _rows.Children.Clear();
        if (_items.Length == 0) { _rows.Children.Add(Ui.Text("No upcoming to-dos with a due time.", 13, Ui.Muted)); return; }
        var now = DateTime.UtcNow;
        foreach (var item in _items)
        {
            var due = item.StartAt!.Value;
            var overdue = DateTime.SpecifyKind(due, DateTimeKind.Utc) < now;
            _rows.Children.Add(new Border
            {
                CornerRadius = new(10), Padding = new(14, 10), Background = Brush.Parse(overdue ? "#33FF453A" : "#1AFFFFFF"),
                Child = Ui.Stack(Ui.Text(item.Name, 15), Ui.Text(Countdown(due, now), 20, overdue ? Brush.Parse("#FF9F99") : Brushes.White),
                    Ui.Text("Due " + ItemForms.FormatLocalDue(due) + " · " + ToDoStatus.Normalize(item.Status), 12, Ui.Muted))
            });
        }
    }
}

/// <summary>Web Service item: send the request and read the response (status, headers, body).</summary>
public sealed class WebServiceWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly Link _link;
    private readonly TextBlock _status = Ui.Text("", 15);
    public TextBox Body { get; } = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Menlo, monospace") };
    private readonly TextBox _headers = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 140 };

    public WebServiceWindow(MacWorkspace workspace, Link link)
    {
        _workspace = workspace; _link = link;
        var config = WebServiceConfig.FromJson(link.WebServiceConfigJson) ?? new WebServiceConfig();
        Title = "WorkOps · " + link.Name; Width = 760; Height = 700;
        ShowResult(config);
        var content = new Grid { RowDefinitions = new("Auto,Auto,*"), RowSpacing = 12 };
        content.Children.Add(_status);
        Grid.SetRow(_headers, 1); content.Children.Add(_headers);
        Grid.SetRow(Body, 2); content.Children.Add(Body);
        Content = Frame(link.Name, $"{config.Method} {config.Url}", content,
            TodoWindow.Actions(Ui.Button("Send request", () => _ = Run(SendAsync), true),
                Ui.Button("Copy response", () => _ = Run(async () =>
                {
                    if (Clipboard is { } board) { await board.SetTextAsync(Body.Text ?? ""); Status.Text = "Response copied."; }
                }))));
    }

    private void ShowResult(WebServiceConfig config)
    {
        _status.Text = config.LastExecutedAt is { } at
            ? $"{config.LastResponseStatus} · {DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime():g}" : "Not sent yet.";
        _headers.Text = config.LastResponseHeaders ?? "";
        Body.Text = config.LastResponseBody ?? "";
    }

    public async Task SendAsync()
    {
        _status.Text = "Sending…";
        ShowResult(await _workspace.RunWebServiceAsync(_link.Id));
    }
}
