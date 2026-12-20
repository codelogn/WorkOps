using Avalonia.Controls;
using WinWork.Core.Interfaces;
using WorkOps.Mac.Sync;
using System.Text.Json;

namespace WorkOps.Mac.Views;

public sealed class SyncConflictWindow : GlassWindow
{
    private readonly MacPeerSync _sync;
    private readonly StackPanel _rows = Ui.Stack();
    private bool _busy;
    public SyncConflictWindow(MacPeerSync sync)
    {
        _sync = sync; Title = "WorkOps · Sync conflicts"; Width = 900; Height = 680; MinWidth = 700;
        Content = Frame("Sync conflicts", "Compare both versions before choosing. No changes are made until you accept a version.",
            new ScrollViewer { Content = _rows },
            TodoWindow.Actions(Ui.Button("Refresh", () => _ = Run(RefreshAsync)), Ui.Button("Close", Close)));
    }
    public async Task RefreshAsync()
    {
        if (_busy) return;
        var conflicts = await _sync.ReadConflictsAsync();
        DisplayConflicts(conflicts);
        Status.Text = conflicts.Count == 0 ? "No pending conflicts." : $"{conflicts.Count} pending · local changes need another sync after resolution";
    }
    public void DisplayConflicts(IReadOnlyList<SyncConflict> conflicts)
    {
        _rows.Children.Clear();
        if (conflicts.Count == 0) _rows.Children.Add(Ui.Text("All caught up. There are no conflicts to resolve.", 17));
        foreach (var conflict in conflicts)
        {
            var comparison = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 16 };
            Control Version(string label, string? data) => Ui.Stack(Ui.Text(label, 14),
                new TextBox { Text = FormatData(data), IsReadOnly = true, AcceptsReturn = true,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 150, MaxHeight = 260 });
            comparison.Children.Add(Version("Host version", conflict.ServerData));
            var local = Version("Local version", conflict.ClientData); Grid.SetColumn(local, 1); comparison.Children.Add(local);
            _rows.Children.Add(Ui.Stack(Ui.Text($"{conflict.EntityType} #{conflict.LocalId} · {conflict.ConflictAction ?? "update"}", 17),
                comparison,
                Ui.Text("Accept host replaces the local item (or accepts its deletion). Keep local queues your version for the next sync. LAN sync does not support Save as Copy.", 12, Ui.Muted),
                TodoWindow.Actions(Ui.Button("Accept host", () => _ = Run(() => Resolve(conflict, ConflictResolution.KeepServer))),
                    Ui.Button("Keep local", () => _ = Run(() => Resolve(conflict, ConflictResolution.KeepClient)))),
                Ui.Rule()));
        }
    }
    private static string FormatData(string? data)
    {
        if (string.IsNullOrWhiteSpace(data)) return "(no data captured)";
        try
        {
            using var document = JsonDocument.Parse(data);
            return JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (JsonException) { return data; }
    }
    private async Task Resolve(SyncConflict conflict, ConflictResolution resolution)
    {
        if (_busy) return;
        if (!await new ConfirmWindow(resolution == ConflictResolution.KeepServer ? "Replace local with host version?" : "Keep local version?",
            "Review the comparison first. This choice cannot be undone here.").ShowDialog<bool>(this)) return;
        _busy = true; _rows.IsEnabled = false;
        try { await _sync.ResolveConflictAsync(conflict, resolution); }
        finally { _busy = false; _rows.IsEnabled = true; }
        await RefreshAsync();
    }
}
