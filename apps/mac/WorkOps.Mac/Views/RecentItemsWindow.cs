using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using WinWork.Core.Services;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Views;

public sealed class RecentItemsWindow : GlassWindow
{
    protected override bool IsWidget => true;
    private readonly MacWorkspace _workspace;
    private readonly RecentItemsService _recent;
    private readonly IMacProcess _process;
    private readonly ListBox _items = new() { Background = Brushes.Transparent };
    public RecentItemsWindow(MacWorkspace workspace, RecentItemsService recent, IMacProcess process)
    {
        _workspace = workspace; _recent = recent; _process = process;
        Title = "Recent items"; Width = 560; Height = 550;
        _items.ItemTemplate = new FuncDataTemplate<RecentItem>((item, _) => item == null ? new Border() :
            new Border { Padding = new Thickness(0, 10), Child = Ui.Stack(
                Ui.Text(item.Name, 15),
                Ui.Text($"{item.Kind} · {RecentItemsService.RelativeTime(item.AccessedAt, DateTimeOffset.UtcNow)}", 12, Ui.Muted),
                Ui.Text(item.Target, 12, Ui.Muted)) });
        _items.DoubleTapped += (_, _) => _ = Run(async () =>
        {
            if (_items.SelectedItem is not RecentItem item) return;
            var type = item.Kind == RecentItemKind.Site ? WinWork.Models.LinkType.WebUrl :
                item.Target.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
                    ? WinWork.Models.LinkType.Application : WinWork.Models.LinkType.FilePath;
            await new MacLinkOpener(_process).OpenAsync(item.Target, type);
        });
        Content = Frame("Pick up where you left off", "Recent files and apps · websites only when you opt in.", _items,
            Ui.Button("Refresh recent items", () => _ = Run(RefreshAsync)));
    }
    public async Task RefreshAsync()
    {
        Status.Text = "Reading local recent items…";
        var preferences = await _workspace.ReadPreferencesAsync();
        var items = await Task.Run(() => _recent.Read(preferences.IncludeWebsites));
        DisplayItems(items);
        Status.Text = items.Count == 0 ? "No recent items found. Spotlight may be disabled or still indexing."
            : "Local only · nothing is sent or stored in WorkOps.";
    }
    public void DisplayItems(IReadOnlyList<RecentItem> items) => _items.ItemsSource = items;
}
