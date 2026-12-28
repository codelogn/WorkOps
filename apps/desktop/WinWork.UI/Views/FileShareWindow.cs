using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinWork.Core.FileSharing;
using WinWork.UI.Utils;
using Path = System.IO.Path;

namespace WinWork.UI.Views;

/// <summary>
/// Share files: send to a device, the shelf and the shared folder. The same three parts and words as the Mac window;
/// <see cref="FileShareService"/> does the work and this only draws it.
/// </summary>
public sealed class FileShareWindow : Window
{
    private static readonly Brush Soft = ThemedFrame.Brush("#CCFFFFFF"), Good = ThemedFrame.Brush("#64DC78"), Bad = ThemedFrame.Brush("#FF8278"),
        CardLine = ThemedFrame.Brush("#33FFFFFF"), CardFill = ThemedFrame.Brush("#19FFFFFF"), Accent = ThemedFrame.Brush("#0A84FF");

    private static FileShareWindow? _open;
    private readonly FileShareService _files;
    // Changes come many times a second while a file moves; drawing a few times a second is enough.
    private readonly DispatcherTimer _redraw = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private volatile bool _changed = true;
    private bool _drawing;
    private IReadOnlyList<FilePeer> _peers = [];

    private readonly TextBlock _status = Text("", 16, bold: true), _message = Text("", 13, Soft), _receive = Text("", 13, Soft), _folderPath = Text("", 13, Soft),
        _folderStatus = Text("", 14), _skipped = Text("", 13, Soft), _mineTitle = Text("On this PC's shelf", 13, Soft), _othersTitle = Text("On your other computers' shelves", 13, Soft);
    private readonly CheckBox _on = Check(FileShareText.TurnOn), _folderOn = Check(FileShareText.FolderTurnOn);
    private readonly ComboBox _to = new() { MinWidth = 220, FontSize = 14, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 8, 8) };
    private readonly Rows<TransferLine> _transfers;
    private readonly Rows<ShelfItem> _mine;
    private readonly Rows<ShelfEntry> _others;
    private readonly Button _clear, _deleteHeld, _keepHeld, _trash;
    private readonly Border _send, _shelf, _folder;

    /// <summary>File sharing belongs to LAN sync, so it is in the same edition.</summary>
    public static bool IsAvailable => (Application.Current as App)?.Services?.GetService(typeof(WinWork.Core.Interfaces.IFeatureGateService))
        is not WinWork.Core.Interfaces.IFeatureGateService gate || gate.IsEnabled(WinWork.Core.Services.FeatureFlags.RemoteApiSync);
    public static FileShareService? Service => IsAvailable ? (Application.Current as App)?.Services?.GetService(typeof(FileShareService)) as FileShareService : null;

    /// <summary>Opens the window, or brings it to the front.</summary>
    public static void Open()
    {
        if (Service is not { } files) return;
        if (_open == null) { _open = new(files); _open.Closed += (_, _) => _open = null; _open.Show(); }
        if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
        _open.Activate();
    }

    private FileShareWindow(FileShareService files)
    {
        _files = files;
        Title = "WorkOps - " + FileShareText.Title; Width = 720; Height = 800; MinWidth = 520; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite); AutomationProperties.SetLiveSetting(_message, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(_to, "Send to");
        ToolTipService.SetToolTip(_to, "Which device to send to");

        _transfers = new((line, row) =>
        {
            row.Set(line.Title, line.Detail, line.State is FileJobState.Moving ? line.Progress : null,
                line.State switch { FileJobState.Done => Good, FileJobState.Failed => Bad, _ => null });
            row.Buttons(line.CanStop ? ("Stop", () => { Each(line.Key, _files.Engine.Stop); return Task.CompletedTask; }) : null,
                line.CanRetry ? ("Send again", () => { Each(line.Key, _files.Engine.Retry); return Task.CompletedTask; }) : null,
                line.CanShow ? ("Show in Explorer", () => { Reveal(line.Path!); return Task.CompletedTask; }) : null);
        }, this);
        _mine = new((item, row) =>
        {
            row.Set(item.Name, (item.IsFolder ? "Folder, " : "") + FileShareText.Size(item.Size), null, null);
            row.Buttons(("Take off", () => { _files.Engine.Unshelve(item.Id); return Task.CompletedTask; }));
        }, this);
        _others = new((item, row) =>
        {
            row.Set(item.Name, $"{(item.IsFolder ? "Folder, " : "")}{FileShareText.Size(item.Size)} on {item.OwnerName}", null, null);
            row.Buttons(("Get it", async () => { await _files.TakeAsync(item); Say($"Asked {item.OwnerName} for {item.Name}."); }));
        }, this);

        _clear = Act("Clear finished", () => { _files.Engine.ClearFinished(); return Task.CompletedTask; });
        _send = Card(FileShareText.SendTitle, Text(FileShareText.DropHint, 13, Soft),
            Row(_to, Act("Choose files…", () => SendAsync(PickFiles()), primary: true), Act("Choose a folder…", () => SendAsync(PickFolder("Send a folder")))),
            _transfers, Row(_clear), _receive,
            Row(Act("Open folder", () => { Directory.CreateDirectory(_files.Engine.ReceiveFolder); OpenFolder(_files.Engine.ReceiveFolder); return Task.CompletedTask; }),
                Act("Change…", async () => { if (PickFolder("Save received files in").FirstOrDefault() is { } folder) await _files.SetReceiveFolderAsync(folder); })));
        _shelf = Card(FileShareText.ShelfTitle, Text(FileShareText.ShelfHint, 13, Soft),
            Row(Act("Add files…", () => ShelveAsync(PickFiles())), Act("Add a folder…", () => ShelveAsync(PickFolder("Put a folder on the shelf")))),
            _mineTitle, _mine, _othersTitle, _others);
        _deleteHeld = Act("Delete them", () => { _files.AnswerHeldDeletes(true); return Task.CompletedTask; });
        _keepHeld = Act("Bring them back", () => { _files.AnswerHeldDeletes(false); return Task.CompletedTask; }, primary: true);
        _trash = Act("Show deleted files", () =>
        {
            if (_files.FolderTrash is { } trash && Directory.Exists(trash)) OpenFolder(trash); else Say("Nothing was deleted or replaced yet.");
            return Task.CompletedTask;
        });
        _folder = Card(FileShareText.FolderTitle, Text(FileShareText.FolderHint, 13, Soft), _folderOn, _folderPath,
            Row(Act("Open folder", () => { if (Directory.Exists(_files.FolderPath)) OpenFolder(_files.FolderPath); else Say("Turn the shared folder on first."); return Task.CompletedTask; }),
                Act("Change…", async () => { if (PickFolder("Choose the shared folder").FirstOrDefault() is { } folder) await Task.Run(() => _files.SetFolderAsync(_files.FolderEnabled, folder)); }), _trash),
            _folderStatus, Row(_keepHeld, _deleteHeld), _skipped);

        var all = new StackPanel { Margin = new Thickness(24, 20, 16, 20) };
        foreach (var part in new UIElement[] { Text(FileShareText.Title, 24, bold: true), Text(FileShareText.Intro, 13, Soft), _status, _on, Text(FileShareText.TurnOnHint, 13, Soft), _message, _send, _shelf, _folder })
            all.Children.Add(part);
        ThemedFrame.Apply(this, "📁 " + FileShareText.Title, new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 4, 6) }, "ShareFiles");

        // Off the UI thread: closing the connection can take a moment. A failure puts the tick back.
        _on.Click += async (_, _) => { var on = _on.IsChecked == true; await Run(() => Task.Run(() => _files.SetEnabledAsync(on))); _changed = true; };
        _folderOn.Click += async (_, _) => { var on = _folderOn.IsChecked == true; await Run(() => Task.Run(() => _files.SetFolderAsync(on))); _changed = true; };
        AllowDropOn(_send, SendAsync); AllowDropOn(_shelf, ShelveAsync);
        _files.Changed += OnChanged;
        _redraw.Tick += (_, _) => { if (_changed) { _changed = false; Draw(); } };
        Loaded += (_, _) => _redraw.Start();
        Closed += (_, _) => { _redraw.Stop(); _files.Changed -= OnChanged; };
        Draw();
    }
    private void OnChanged() => _changed = true;

    private FilePeer Target => _peers.ElementAtOrDefault(_to.SelectedIndex) ??
        throw new InvalidOperationException(_files.Enabled ? "Pair your other computer first, in Settings → LAN sync." : FileShareText.TurnOnFirst);

    private async Task SendAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        var to = Target; var count = await _files.SendAsync(paths, to);
        Say(to.Online ? $"Sending {FileShareText.Files(count)} to {to.Name}." : $"{FileShareText.Files(count)} will go to {to.Name} when it connects.");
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

    private string[] PickFiles()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose files", Multiselect = true, CheckFileExists = true };
        return dialog.ShowDialog(this) == true ? dialog.FileNames : [];
    }
    private string[] PickFolder(string title)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return dialog.ShowDialog(this) == true ? [dialog.FolderName] : [];
    }

    /// <summary>Shows where a file is, without opening it.</summary>
    private static void Reveal(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) throw new IOException("It isn't there any more. It may have been moved.");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose();
    }
    private static void OpenFolder(string folder) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();

    private void AllowDropOn(Border card, Func<IReadOnlyList<string>, Task> action)
    {
        card.AllowDrop = true;
        card.DragOver += (_, e) =>
        {
            var files = _files.Enabled && e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effects = files ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true;
            card.BorderBrush = files ? Accent : CardLine;
        };
        card.DragLeave += (_, _) => card.BorderBrush = CardLine;
        card.Drop += async (_, e) =>
        {
            card.BorderBrush = CardLine; e.Handled = true;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) await Run(() => action(paths));
        };
    }

    private void Say(string text, Brush? color = null) { _message.Text = text; _message.Foreground = color ?? Soft; _message.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible; }
    private async Task Run(Func<Task> action)
    {
        try { Say(""); await action(); }
        catch (Exception ex) { Say(ex.Message, Bad); }
        _changed = true;
    }

    /// <summary>Shows the present state. Rows stay the same controls, so a button can be pressed while a file moves.</summary>
    private void Draw()
    {
        if (_drawing) return;
        _drawing = true;
        try
        {
            static void Show(UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            var enabled = _files.Enabled;
            _peers = _files.Peers();
            if (_status.Text != _files.StatusText) _status.Text = _files.StatusText;
            _status.Foreground = _peers.Any(p => p.Online) ? Good : Brushes.White;
            _on.IsChecked = enabled;
            Show(_send, enabled); Show(_shelf, enabled); Show(_folder, enabled); Show(_message, _message.Text.Length > 0);
            var names = _peers.Select(p => p.Online ? p.Name : p.Name + " (not connected)").ToArray();
            if (_to.ItemsSource is not string[] shown || !shown.SequenceEqual(names))
            {
                var index = _to.SelectedIndex; _to.ItemsSource = names;
                _to.SelectedIndex = names.Length == 0 ? -1 : Math.Clamp(index, 0, names.Length - 1);
            }
            var lines = FileShareText.Lines(_files.Engine.Jobs(), _peers);
            _transfers.Show(lines, l => l.Key); Show(_clear, lines.Any(l => !l.CanStop));
            _receive.Text = "Received files are saved in " + _files.Engine.ReceiveFolder;
            var mine = _files.Engine.Shelf(); var others = _files.OthersShelves();
            _mine.Show(mine, s => s.Id); _others.Show(others, s => s.Id);
            Show(_mineTitle, mine.Count > 0); Show(_othersTitle, others.Count > 0);
            _folderOn.IsChecked = _files.FolderEnabled;
            _folderPath.Text = _files.FolderPath;
            _folderStatus.Text = _files.FolderText; Show(_folderStatus, _folderStatus.Text.Length > 0);
            var report = _files.FolderEnabled ? _files.LastFolderReport : null;
            Show(_keepHeld, report?.HeldDeletes > 0); Show(_deleteHeld, report?.HeldDeletes > 0); Show(_trash, _files.FolderEnabled);
            var skipped = report?.Skipped ?? [];
            _skipped.Text = string.Join("\n", skipped.Take(5).Select(FileShareText.Skipped)) + (skipped.Count > 5 ? $"\nAnd {skipped.Count - 5} more." : "");
            Show(_skipped, skipped.Count > 0);
        }
        finally { _drawing = false; }
    }

    // ---- Small builders -------------------------------------------------------------------------------

    private static TextBlock Text(string text, double size, Brush? color = null, bool bold = false) => new()
    { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = color ?? Brushes.White, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 0, 0, 8) };
    private static CheckBox Check(string label) => new() { Content = label, Foreground = Brushes.White, FontSize = 14, Margin = new Thickness(0, 4, 0, 6) };

    private Button Act(string label, Func<Task> action, bool primary = false)
    {
        var button = new Button { Content = label, FontSize = 14, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 8) };
        if (Application.Current?.TryFindResource(primary ? "SuccessButtonStyle" : "ModernButtonStyle") is Style style) button.Style = style;
        button.Click += async (_, _) => await Run(action);
        return button;
    }

    private static WrapPanel Row(params UIElement[] items) { var row = new WrapPanel(); foreach (var item in items) row.Children.Add(item); return row; }

    private static Border Card(string title, params UIElement[] items)
    {
        var inside = new StackPanel();
        inside.Children.Add(Text(title, 16, bold: true));
        foreach (var item in items) inside.Children.Add(item);
        return new() { Child = inside, CornerRadius = new CornerRadius(8), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12), BorderThickness = new Thickness(1), BorderBrush = CardLine, Background = CardFill };
    }

    /// <summary>A list whose rows are updated in place and only rebuilt when the entries change.</summary>
    private sealed class Rows<T>(Action<T, Line> draw, FileShareWindow window) : StackPanel
    {
        private readonly Dictionary<string, Line> _lines = new(StringComparer.Ordinal);
        public void Show(IReadOnlyList<T> items, Func<T, string> key)
        {
            var keys = items.Select(key).ToArray();
            foreach (var gone in _lines.Keys.Except(keys).ToArray()) _lines.Remove(gone);
            foreach (var item in items)
            {
                if (!_lines.TryGetValue(key(item), out var line)) _lines[key(item)] = line = new(window);
                draw(item, line);
            }
            if (Children.Cast<UIElement>().SequenceEqual(keys.Select(k => (UIElement)_lines[k]))) return;
            Children.Clear();
            foreach (var k in keys) Children.Add(_lines[k]);
        }
    }

    private sealed class Line : DockPanel
    {
        private readonly FileShareWindow _window;
        private readonly TextBlock _title = new() { FontSize = 14, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }, _detail = Text("", 12, Soft);
        private readonly ProgressBar _bar = new() { Maximum = 1, Margin = new Thickness(0, 0, 0, 8) };
        private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        private readonly Dictionary<string, Func<Task>> _actions = [];
        private string _shown = "";
        public Line(FileShareWindow window)
        {
            _window = window; _bar.SetResourceReference(StyleProperty, "ModernProgressBarStyle");
            SetDock(_buttons, Dock.Right); Children.Add(_buttons);
            var text = new StackPanel(); text.Children.Add(_title); text.Children.Add(_detail); text.Children.Add(_bar);
            Children.Add(text);
        }
        public void Set(string title, string detail, double? progress, Brush? color)
        {
            _title.Text = title; _title.ToolTip = title; _detail.Text = detail; _detail.Foreground = color ?? Soft;
            _bar.Visibility = progress == null ? Visibility.Collapsed : Visibility.Visible; _bar.Value = progress ?? 0;
        }
        public void Buttons(params (string Label, Func<Task> Action)?[] buttons)
        {
            var wanted = buttons.OfType<(string Label, Func<Task> Action)>().ToArray();
            foreach (var (label, action) in wanted) _actions[label] = action;
            var shown = string.Join('|', wanted.Select(b => b.Label));
            if (shown == _shown) return;
            _shown = shown; _buttons.Children.Clear();
            foreach (var (label, _) in wanted)
            {
                var button = _window.Act(label, () => _actions[label]());
                AutomationProperties.SetName(button, label + " " + _title.Text);
                _buttons.Children.Add(button);
            }
        }
    }
}
