using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using WinWork.Models;

namespace WorkOps.Mac.Views;

/// <summary>
/// Spotlight-style search over the whole library, opened by the global search shortcut from any app.
/// Type to filter, Up/Down to move, Return to open, Esc (or clicking elsewhere) to dismiss.
/// </summary>
public sealed class SearchWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly Func<Link, Task> _open;
    private IReadOnlyList<Link> _library = [];
    public TextBox Query { get; } = Ui.Search("Search WorkOps…");
    public ListBox Results { get; } = new() { MaxHeight = 420, Name = "SearchResults", Background = Brushes.Transparent };
    public IReadOnlyList<Link> Shown { get; private set; } = [];

    public SearchWindow(MacWorkspace workspace, Func<Link, Task> open)
    {
        _workspace = workspace; _open = open;
        Title = "Search WorkOps"; Width = 640; SizeToContent = SizeToContent.Height; MinHeight = 0;
        SystemDecorations = SystemDecorations.BorderOnly; CanResize = false; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; Topmost = true;
        Query.FontSize = 20; Query.Name = "GlobalSearchQuery";
        Query.TextChanged += (_, _) => Filter();
        Query.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Results.DoubleTapped += (_, _) => _ = OpenSelectedAsync();
        Results.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        var hint = Ui.Text("Return opens · Esc closes", 11, Ui.Muted);
        Content = new StackPanel { Margin = new Thickness(14), Spacing = 10, Children = { Query, Results, Status, hint } };
        Deactivated += (_, _) => Hide(); // Like Spotlight: clicking another app dismisses it.
        Closing += (_, e) => { e.Cancel = true; Hide(); }; // Reused, so it opens instantly next time.
    }

    /// <summary>Reloads the library, clears the box and focuses it.</summary>
    public async Task PrepareAsync()
    {
        _library = await _workspace.ReadLibraryAsync();
        Query.Text = "";
        Filter();
        Query.Focus();
    }

    private void Filter()
    {
        Shown = QuickSearch.Rank(_library, Query.Text);
        Results.ItemsSource = Shown.Select(Row).ToArray();
        Results.SelectedIndex = Shown.Count > 0 ? 0 : -1;
        Results.IsVisible = Shown.Count > 0;
        Status.Text = Shown.Count == 0 && !string.IsNullOrWhiteSpace(Query.Text) ? "No matching items." : "";
    }

    private static ListBoxItem Row(Link link) => new()
    {
        Tag = link,
        Content = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = link.Name, FontSize = 15, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = QuickSearch.Detail(link), FontSize = 12, Foreground = Ui.Muted, TextTrimming = TextTrimming.CharacterEllipsis }
            }
        }
    };

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: e.Handled = true; Hide(); break;
            case Key.Enter: e.Handled = true; _ = OpenSelectedAsync(); break;
            case Key.Down when Shown.Count > 0:
                e.Handled = true; Results.SelectedIndex = Math.Min(Results.SelectedIndex + 1, Shown.Count - 1);
                Results.ScrollIntoView(Results.SelectedIndex); break;
            case Key.Up when Shown.Count > 0:
                e.Handled = true; Results.SelectedIndex = Math.Max(Results.SelectedIndex - 1, 0);
                Results.ScrollIntoView(Results.SelectedIndex); break;
        }
    }

    public async Task OpenSelectedAsync()
    {
        if (Results.SelectedIndex < 0 || Results.SelectedIndex >= Shown.Count) return;
        var link = Shown[Results.SelectedIndex];
        Hide();
        try { await _open(link); }
        catch (Exception ex) { _workspace.Toasts.ShowReminder("Unable to open “" + link.Name + "”", ex.Message); }
    }
}
