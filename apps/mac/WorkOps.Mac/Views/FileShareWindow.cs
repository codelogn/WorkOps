using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WinWork.Core.FileSharing;

namespace WorkOps.Mac.Views;

/// <summary>
/// Share files: send to a device, the shelf and the shared folder. The same three parts and words as the Windows window;
/// <see cref="FileShareService"/> does the work and this only draws it.
/// </summary>
public sealed class FileShareWindow : GlassWindow
{
    private static readonly IBrush Good = Brush.Parse("#64DC78");
    private static readonly IBrush Bad = Brush.Parse("#FF8278");
    private readonly FileShareService _files;
    private readonly Func<string, Task> _reveal;
    // Changes come many times a second while a file moves; drawing a few times a second is enough.
    private readonly DispatcherTimer _redraw = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private volatile bool _changed = true;
    private bool _drawing;

    private readonly TextBlock _status = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Name = "FileShareStatus" };
    private readonly CheckBox _on = new() { Content = FileShareText.TurnOn, Name = "FileShareOn" };
    private readonly ComboBox _to = new() { Name = "SendTo", MinWidth = 220 };
    private readonly Rows<TransferLine> _transfers;
    private readonly Rows<ShelfItem> _mine;
    private readonly Rows<ShelfEntry> _others;
    private readonly TextBlock _receive = Ui.Text("", 13, Ui.Muted), _folderPath = Ui.Text("", 13, Ui.Muted), _folderStatus = Ui.Text("", 14), _skipped = Ui.Text("", 13, Ui.Muted);
    private readonly TextBlock _mineTitle = Ui.Text("On this Mac's shelf", 13, Ui.Muted), _othersTitle = Ui.Text("On your other computers' shelves", 13, Ui.Muted);
    private readonly CheckBox _folderOn = new() { Content = FileShareText.FolderTurnOn, Name = "SharedFolderOn" };
    private readonly Button _clear, _deleteHeld, _keepHeld, _trash;
    private readonly Border _send, _shelf, _folder;
    private IReadOnlyList<FilePeer> _peers = [];

    /// <param name="reveal">Shows a file or folder in Finder. Nothing received is ever opened by itself.</param>
    public FileShareWindow(FileShareService files, Func<string, Task> reveal)
    {
        _files = files; _reveal = reveal;
        Title = "WorkOps · " + FileShareText.Title; Width = 720; Height = 780; MinWidth = 520; MinHeight = 420;
        Button Act(string label, Func<Task> action, bool primary = false) => Ui.Button(label, () => _ = Run(action), primary);

        _transfers = new((line, row) =>
        {
            row.Set(line.Title, line.Detail, line.State is FileJobState.Moving ? line.Progress : null,
                line.State switch { FileJobState.Done => Good, FileJobState.Failed => Bad, _ => null });
            row.Buttons(line.CanStop ? ("Stop", () => { Each(line.Key, _files.Engine.Stop); return Task.CompletedTask; }) : null,
                line.CanRetry ? ("Send again", () => { Each(line.Key, _files.Engine.Retry); return Task.CompletedTask; }) : null,
                line.CanShow ? ("Show in Finder", () => _reveal(line.Path!)) : null);
        }, this);
        _mine = new((item, row) =>
        {
            row.Set(item.Name, (item.IsFolder ? "Folder, " : "") + FileShareText.Size(item.Size), null, null);
            row.Buttons(("Take off", () => { _files.Engine.Unshelve(item.Id); return Task.CompletedTask; }));
        }, this);
        _others = new((item, row) =>
        {
            row.Set(item.Name, $"{(item.IsFolder ? "Folder, " : "")}{FileShareText.Size(item.Size)} on {item.OwnerName}", null, null);
            row.Buttons(("Get it", async () => { await _files.TakeAsync(item); Status.Text = $"Asked {item.OwnerName} for {item.Name}."; }));
        }, this);

        _clear = Ui.Button("Clear finished", _files.Engine.ClearFinished);
        _send = Card(FileShareText.SendTitle, Ui.Text(FileShareText.DropHint, 13, Ui.Muted),
            Row(_to, Act("Choose files…", async () => await SendAsync(await PickFilesAsync()), true), Act("Choose a folder…", async () => await SendAsync(await PickFolderAsync("Send a folder")))),
            _transfers, Row(_clear), _receive, Row(Act("Open folder", async () => { Directory.CreateDirectory(_files.Engine.ReceiveFolder); await _reveal(_files.Engine.ReceiveFolder); }),
                Act("Change…", async () => { if ((await PickFolderAsync("Save received files in")).FirstOrDefault() is { } folder) await _files.SetReceiveFolderAsync(folder); })));
        _shelf = Card(FileShareText.ShelfTitle, Ui.Text(FileShareText.ShelfHint, 13, Ui.Muted),
            Row(Act("Add files…", async () => await ShelveAsync(await PickFilesAsync())), Act("Add a folder…", async () => await ShelveAsync(await PickFolderAsync("Put a folder on the shelf")))),
            _mineTitle, _mine, _othersTitle, _others);
        _deleteHeld = Act("Delete them", () => { _files.AnswerHeldDeletes(true); return Task.CompletedTask; });
        _keepHeld = Act("Bring them back", () => { _files.AnswerHeldDeletes(false); return Task.CompletedTask; }, true);
        _trash = Act("Show deleted files", async () =>
        {
            if (_files.FolderTrash is { } trash && Directory.Exists(trash)) await _reveal(trash); else Status.Text = "Nothing was deleted or replaced yet.";
        });
        _folder = Card(FileShareText.FolderTitle, Ui.Text(FileShareText.FolderHint, 13, Ui.Muted), _folderOn, _folderPath,
            Row(Act("Open folder", async () => { if (Directory.Exists(_files.FolderPath)) await _reveal(_files.FolderPath); else Status.Text = "Turn the shared folder on first."; }),
                Act("Change…", async () => { if ((await PickFolderAsync("Choose the shared folder")).FirstOrDefault() is { } folder) await _files.SetFolderAsync(_files.FolderEnabled, folder); }), _trash),
            _folderStatus, Row(_keepHeld, _deleteHeld), _skipped);

        var all = Ui.Stack(_status, _on, Ui.Text(FileShareText.TurnOnHint, 13, Ui.Muted), _send, _shelf, _folder);
        all.Margin = new Thickness(0, 0, 16, 0);
        Content = Frame(FileShareText.Title, FileShareText.Intro, new ScrollViewer { Content = all });

        // Off the UI thread: closing the connection can take a moment. A failure puts the tick back.
        _on.IsCheckedChanged += (_, _) => { if (!_drawing) { var on = _on.IsChecked == true; _ = Run(async () => { try { await Task.Run(() => _files.SetEnabledAsync(on)); } finally { _changed = true; } }); } };
        _folderOn.IsCheckedChanged += (_, _) => { if (!_drawing) { var on = _folderOn.IsChecked == true; _ = Run(async () => { try { await Task.Run(() => _files.SetFolderAsync(on)); } finally { _changed = true; } }); } };
        Drop(_send, SendAsync); Drop(_shelf, ShelveAsync);
        _files.Changed += OnChanged;
        _redraw.Tick += (_, _) => { if (_changed) { _changed = false; Draw(); } };
        Opened += (_, _) => { Draw(); _redraw.Start(); };
        Closed += (_, _) => { _redraw.Stop(); _files.Changed -= OnChanged; };
        Draw();
    }
    private void OnChanged() => _changed = true;

    /// <summary>The device picked above the file list.</summary>
    private FilePeer Target => _peers.ElementAtOrDefault(_to.SelectedIndex) ?? throw new InvalidOperationException(_files.Enabled ? "Pair your other computer first, in Settings → LAN sync." : FileShareText.TurnOnFirst);

    public async Task SendAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        var to = Target; var count = await _files.SendAsync(paths, to);
        Status.Text = to.Online ? $"Sending {FileShareText.Files(count)} to {to.Name}." : $"{FileShareText.Files(count)} will go to {to.Name} when it connects.";
    }

    private async Task ShelveAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        if (!_files.Enabled) throw new InvalidOperationException(FileShareText.TurnOnFirst);
        await _files.Engine.ShelveAsync(paths);
    }

    private void Each(string key, Action<string> action)
    {
        foreach (var job in _files.Engine.Jobs().Where(j => (j.Batch ?? j.Id) == key)) action(job.Id);
    }

    private async Task<IReadOnlyList<string>> PickFilesAsync() =>
        (await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose files", AllowMultiple = true })).Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();
    private async Task<IReadOnlyList<string>> PickFolderAsync(string title) =>
        (await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title })).Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();

    private void Drop(Border card, Func<IReadOnlyList<string>, Task> action)
    {
        DragDrop.SetAllowDrop(card, true);
#pragma warning disable CS0618 // IDataObject is the drag payload API on Avalonia 11.
        card.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            var files = _files.Enabled && e.Data.Contains(DataFormats.Files);
            e.DragEffects = files ? DragDropEffects.Copy : DragDropEffects.None;
            card.BorderBrush = files ? Ui.Accent : CardLine;
        });
        card.AddHandler(DragDrop.DragLeaveEvent, (_, _) => card.BorderBrush = CardLine);
        card.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            card.BorderBrush = CardLine;
            var paths = e.Data.GetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray() ?? [];
            _ = Run(() => action(paths));
        });
#pragma warning restore CS0618
    }

    /// <summary>Shows the present state. Rows stay the same controls, so a button can be pressed while a file moves.</summary>
    public void Draw()
    {
        _drawing = true;
        try
        {
            var enabled = _files.Enabled;
            _peers = _files.Peers();
            _status.Text = _files.StatusText;
            _status.Foreground = _peers.Any(p => p.Online) ? Good : Brushes.White;
            _on.IsChecked = enabled;
            _send.IsVisible = _shelf.IsVisible = _folder.IsVisible = enabled;
            var names = _peers.Select(p => p.Online ? p.Name : p.Name + " (not connected)").ToArray();
            if (_to.ItemsSource is not string[] shown || !shown.SequenceEqual(names))
            {
                var index = _to.SelectedIndex; _to.ItemsSource = names;
                _to.SelectedIndex = names.Length == 0 ? -1 : Math.Clamp(index, 0, names.Length - 1);
            }
            var lines = FileShareText.Lines(_files.Engine.Jobs(), _peers);
            _transfers.Show(lines, l => l.Key); _clear.IsVisible = lines.Any(l => !l.CanStop);
            _receive.Text = "Received files are saved in " + _files.Engine.ReceiveFolder;
            var mine = _files.Engine.Shelf(); var others = _files.OthersShelves();
            _mine.Show(mine, s => s.Id); _others.Show(others, s => s.Id);
            _mineTitle.IsVisible = mine.Count > 0; _othersTitle.IsVisible = others.Count > 0;
            _folderOn.IsChecked = _files.FolderEnabled;
            _folderPath.Text = _files.FolderPath;
            _folderStatus.Text = _files.FolderText; _folderStatus.IsVisible = _folderStatus.Text.Length > 0;
            var report = _files.FolderEnabled ? _files.LastFolderReport : null;
            _keepHeld.IsVisible = _deleteHeld.IsVisible = report?.HeldDeletes > 0;
            _trash.IsVisible = _files.FolderEnabled;
            var skipped = report?.Skipped ?? [];
            _skipped.Text = string.Join("\n", skipped.Take(5).Select(FileShareText.Skipped)) + (skipped.Count > 5 ? $"\nAnd {skipped.Count - 5} more." : "");
            _skipped.IsVisible = skipped.Count > 0;
        }
        finally { _drawing = false; }
    }

    private static readonly IBrush CardLine = Brush.Parse("#33FFFFFF");
    private static Border Card(string title, params Control[] controls)
    {
        var inside = new StackPanel { Spacing = 8 };
        inside.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold });
        inside.Children.AddRange(controls);
        return new() { Child = inside, CornerRadius = new CornerRadius(10), Padding = new Thickness(16), BorderThickness = new Thickness(1), BorderBrush = CardLine, Background = Brush.Parse("#14FFFFFF") };
    }

    private static WrapPanel Row(params Control[] controls)
    {
        var panel = new WrapPanel();
        foreach (var control in controls) { control.Margin = new Thickness(0, 0, 8, 4); panel.Children.Add(control); }
        return panel;
    }

    /// <summary>A list whose rows are updated in place and only rebuilt when the entries change.</summary>
    private sealed class Rows<T>(Action<T, Line> draw, GlassWindow window) : StackPanel
    {
        private readonly Dictionary<string, Line> _lines = new(StringComparer.Ordinal);
        public void Show(IReadOnlyList<T> items, Func<T, string> key)
        {
            Spacing = 6;
            var keys = items.Select(key).ToArray();
            foreach (var gone in _lines.Keys.Except(keys).ToArray()) _lines.Remove(gone);
            foreach (var item in items)
            {
                if (!_lines.TryGetValue(key(item), out var line)) _lines[key(item)] = line = new(window);
                draw(item, line);
            }
            if (Children.SequenceEqual(keys.Select(k => (Control)_lines[k]))) return;
            Children.Clear(); Children.AddRange(keys.Select(k => _lines[k]));
        }
    }

    private sealed class Line : DockPanel
    {
        private readonly GlassWindow _window;
        private readonly TextBlock _title = new() { FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis }, _detail = Ui.Text("", 12, Ui.Muted);
        private readonly ProgressBar _bar = new() { Maximum = 1, Height = 4, Margin = new Thickness(0, 4, 0, 0) };
        private readonly StackPanel _buttons = new() { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        private string _shown = "";
        private readonly Dictionary<string, Func<Task>> _actions = [];
        public Line(GlassWindow window)
        {
            _window = window;
            SetDock(_buttons, Dock.Right); Children.Add(_buttons);
            Children.Add(new StackPanel { Children = { _title, _detail, _bar } });
        }
        public void Set(string title, string detail, double? progress, IBrush? color)
        {
            _title.Text = title; ToolTip.SetTip(_title, title); _detail.Text = detail; _detail.Foreground = color ?? Ui.Muted;
            _bar.IsVisible = progress != null; _bar.Value = progress ?? 0;
        }
        public void Buttons(params (string Label, Func<Task> Action)?[] buttons)
        {
            var wanted = buttons.OfType<(string Label, Func<Task> Action)>().ToArray();
            foreach (var (label, action) in wanted) _actions[label] = action;
            var shown = string.Join('|', wanted.Select(b => b.Label));
            if (shown == _shown) return;
            _shown = shown; _buttons.Children.Clear();
            foreach (var (label, _) in wanted) _buttons.Children.Add(Ui.Button(label, () => _ = _window.Run(() => _actions[label]())));
        }
    }
}
