using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using WinWork.Models;

namespace WorkOps.Mac.Views;

/// <summary>
/// Editor window for a Notes item, or a floating Sticky note in its own colours (pinned sticky notes stay
/// on top). Text saves automatically a moment after typing stops, and when the window closes.
/// </summary>
public sealed class NoteWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromSeconds(1) };
    private string _saved;
    public Link Item { get; }
    public TextBox Editor { get; }
    public bool IsSticky => Item.Type == LinkType.StickyNote;

    public NoteWindow(MacWorkspace workspace, Link link)
    {
        _workspace = workspace; Item = link;
        var rich = MacWorkspace.IsRichNote(link.Notes);
        _saved = rich ? link.NotesSearchText ?? "" : link.Notes ?? "";
        Title = link.Name;
        Width = IsSticky ? 340 : 720; Height = IsSticky ? 320 : 620; MinWidth = 240; MinHeight = 180;
        Editor = new TextBox
        {
            Text = _saved, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, IsReadOnly = rich,
            Watermark = "Write here. Plain text or Markdown.", BorderThickness = new Thickness(0)
        };
        if (IsSticky)
        {
            var paper = MacAppearance.IsValidColor(link.StickyNoteColor) ? MacAppearance.ParseColor(link.StickyNoteColor) : Color.Parse("#FFF59D");
            var ink = MacAppearance.IsValidColor(link.StickyNoteFontColor) ? MacAppearance.ParseColor(link.StickyNoteFontColor) : Color.Parse("#1F2937");
            Background = new SolidColorBrush(paper);
            TransparencyLevelHint = [WindowTransparencyLevel.None];
            Editor.Background = Brushes.Transparent; Editor.Foreground = new SolidColorBrush(ink);
            Editor.FontSize = link.StickyNoteFontSize is > 0 ? link.StickyNoteFontSize.Value : 15;
            Editor.Resources["TextControlBackgroundFocused"] = Brushes.Transparent;
            Editor.Resources["TextControlForegroundFocused"] = new SolidColorBrush(ink);
            Topmost = link.StickyNotePinned; // The sticky note's own "keep on top" option.
            var grid = new Grid { RowDefinitions = new("*,Auto"), Margin = new Thickness(14) };
            grid.Children.Add(Editor);
            Status.Foreground = new SolidColorBrush(ink, 0.7);
            Grid.SetRow(Status, 1); grid.Children.Add(Status);
            Content = grid;
        }
        else
        {
            Editor.MinHeight = 380; Editor.FontSize = 15;
            Content = Frame(link.Name, rich ? "Windows rich-text note: text preview only, formatting is kept." : "Saved automatically.", Editor);
        }
        _save.Tick += (_, _) => { _save.Stop(); _ = Run(SaveAsync); };
        Editor.TextChanged += (_, _) => { if (!rich) { _save.Stop(); _save.Start(); } };
        Closing += (_, _) => { _save.Stop(); if (!rich && Editor.Text != _saved) _ = SaveAsync(); };
    }

    /// <summary>Overrides the glass background only for regular notes; sticky notes keep their paper colour.</summary>
    public override void ApplyAppearance(MacPreferences preferences)
    {
        if (!IsSticky) base.ApplyAppearance(preferences);
    }

    public async Task SaveAsync()
    {
        var text = Editor.Text ?? "";
        if (text == _saved) return;
        await _workspace.SaveNoteTextAsync(Item.Id, text);
        _saved = text;
        Status.Text = "Saved " + DateTime.Now.ToString("t");
    }
}
