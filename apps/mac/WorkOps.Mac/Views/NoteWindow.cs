using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using WinWork.Models;

namespace WorkOps.Mac.Views;

/// <summary>
/// Editor window for a Notes item, or a floating Sticky note in its own colours. A sticky note has the
/// Windows note's own toolbar: rename in place, keep on top, colour swatches, font and size, and checklist
/// items. Text saves automatically a moment after typing stops, and when the window closes. Changes made
/// elsewhere (the editor, or another device through LAN sync) show up while the note is open.
/// </summary>
public sealed class NoteWindow : GlassWindow
{
    public const string PinIcon = "M12 17 v5 M9 10.76 a2 2 0 0 1 -1.11 1.79 l-1.78 0.9 A2 2 0 0 0 5 15.24 V16 a1 1 0 0 0 1 1 h12 a1 1 0 0 0 1 -1 v-0.76 a2 2 0 0 0 -1.11 -1.79 l-1.78 -0.9 A2 2 0 0 1 15 10.76 V7 a1 1 0 0 1 1 -1 a2 2 0 0 0 0 -4 H8 a2 2 0 0 0 0 4 a1 1 0 0 1 1 1 Z";
    private readonly MacWorkspace _workspace;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromSeconds(1) };
    private string _saved;
    private bool _rich;
    private StickyNoteState _style;
    public Link Item { get; private set; }
    public TextBox Editor { get; }
    public TextBox NameBox { get; } = new() { Name = "StickyName", BorderThickness = new Thickness(0), FontWeight = FontWeight.SemiBold };
    public Button PinButton { get; }
    public Button ChecklistButton { get; }
    public Button StyleButton { get; }
    public StackPanel StylePanel { get; } = new() { Spacing = 8, IsVisible = false, Name = "StickyStyle" };
    public ComboBox FontBox { get; } = new() { ItemsSource = StickyNotes.Fonts, MinWidth = 150 };
    public ComboBox SizeBox { get; } = new() { ItemsSource = StickyNotes.FontSizes.Select(s => s.ToString()).ToArray(), MinWidth = 70 };
    public bool IsSticky => Item.Type == LinkType.StickyNote;
    public StickyNoteState Style => _style;

    public NoteWindow(MacWorkspace workspace, Link link)
    {
        _workspace = workspace; Item = link;
        _rich = MacWorkspace.IsRichNote(link.Notes);
        _saved = _rich ? link.NotesSearchText ?? "" : link.Notes ?? "";
        _style = StickyNotes.StateOf(link);
        Title = IsSticky ? "📌 " + link.Name : link.Name;
        Width = IsSticky ? 340 : 720; Height = IsSticky ? 340 : 620; MinWidth = 240; MinHeight = 180;
        Editor = new TextBox
        {
            Text = _saved, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, IsReadOnly = _rich,
            Watermark = "Write here. Plain text or Markdown.", BorderThickness = new Thickness(0)
        };
        PinButton = ToolButton(PinIcon, "Keep this note on top", () => _ = Run(() => SaveStyleAsync(_style with { Pinned = !_style.Pinned })));
        ChecklistButton = ToolButton(Icons.Todo, "Checklist item", ToggleChecklist);
        StyleButton = ToolButton(Icons.Edit, "Edit appearance", () => StylePanel.IsVisible = !StylePanel.IsVisible);
        if (IsSticky) BuildSticky();
        else
        {
            Editor.MinHeight = 380; Editor.FontSize = 15;
            Content = Frame(link.Name, _rich ? "Windows rich-text note: text preview only, formatting is kept." : "Saved automatically.", Editor);
        }
        _save.Tick += (_, _) => { _save.Stop(); _ = Run(SaveAsync); };
        Editor.TextChanged += (_, _) => { if (!_rich) { _save.Stop(); _save.Start(); } };
        Closing += (_, _) => { _save.Stop(); if (!_rich && Editor.Text != _saved) _ = SaveAsync(); };
    }

    private static Button ToolButton(string icon, string tip, Action action)
    {
        var button = new Button { Content = Ui.Icon(icon, 14), Padding = new Thickness(6), Background = Brushes.Transparent };
        button.Classes.Add("ghost");
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => action();
        return button;
    }

    private void BuildSticky()
    {
        TransparencyLevelHint = [WindowTransparencyLevel.None];
        Editor.Background = Brushes.Transparent;
        Editor.Resources["TextControlBackgroundFocused"] = Brushes.Transparent;
        Editor.Resources["TextControlBackgroundPointerOver"] = Brushes.Transparent;
        NameBox.Background = Brushes.Transparent;
        NameBox.Resources["TextControlBackgroundFocused"] = Brushes.Transparent;
        NameBox.Resources["TextControlBackgroundPointerOver"] = Brushes.Transparent;
        NameBox.Text = Item.Name;
        NameBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Editor.Focus(); } };
        NameBox.LostFocus += (_, _) =>
        {
            var name = NameBox.Text?.Trim() ?? "";
            if (name != _style.Name) _ = Run(() => SaveStyleAsync(_style with { Name = name }));
        };
        ChecklistButton.IsEnabled = !_rich;
        // Enter on a checklist line starts the next item (tunnel: the TextBox would insert the line break first).
        Editor.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || _rich) return;
            if (StickyNotes.ContinueChecklist(Editor.Text ?? "", Editor.CaretIndex) is { } next)
            {
                e.Handled = true; Editor.Text = next.Text; Editor.CaretIndex = next.Caret;
            }
        }, RoutingStrategies.Tunnel);

        var paper = new WrapPanel();
        foreach (var (name, hex) in StickyNotes.PaperColors)
            paper.Children.Add(Swatch(name, hex, () => _ = Run(() => SaveStyleAsync(_style with { Color = hex }))));
        var ink = new WrapPanel();
        foreach (var (name, hex) in StickyNotes.InkColors)
            ink.Children.Add(Swatch(name, hex, () => _ = Run(() => SaveStyleAsync(_style with { FontColor = hex }))));
        FontBox.SelectionChanged += (_, _) =>
        {
            if (FontBox.SelectedItem is string font && font != _style.FontFamily)
                _ = Run(() => SaveStyleAsync(_style with { FontFamily = font }));
        };
        SizeBox.SelectionChanged += (_, _) =>
        {
            if (SizeBox.SelectedItem is string text && double.TryParse(text, out var size) && size != _style.FontSize)
                _ = Run(() => SaveStyleAsync(_style with { FontSize = size }));
        };
        var fonts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { FontBox, SizeBox } };
        StylePanel.Children.Add(Label("Note colour")); StylePanel.Children.Add(paper);
        StylePanel.Children.Add(Label("Text colour")); StylePanel.Children.Add(ink);
        StylePanel.Children.Add(Label("Font")); StylePanel.Children.Add(fonts);
        StylePanel.PointerExited += (_, _) => StylePanel.IsVisible = false; // Like Windows: the panel folds away.

        var bar = new Grid { ColumnDefinitions = new("*,Auto,Auto,Auto") };
        bar.Children.Add(NameBox);
        Grid.SetColumn(ChecklistButton, 1); bar.Children.Add(ChecklistButton);
        Grid.SetColumn(StyleButton, 2); bar.Children.Add(StyleButton);
        Grid.SetColumn(PinButton, 3); bar.Children.Add(PinButton);
        var grid = new Grid { RowDefinitions = new("Auto,Auto,*,Auto"), Margin = new Thickness(10, 6, 10, 10) };
        grid.Children.Add(bar);
        Grid.SetRow(StylePanel, 1); grid.Children.Add(StylePanel);
        Grid.SetRow(Editor, 2); grid.Children.Add(Editor);
        if (_rich) Status.Text = "Formatted on Windows: read-only here, so its formatting is kept.";
        Grid.SetRow(Status, 3); grid.Children.Add(Status);
        Content = grid;
        ApplyStyle(_style);
    }

    private TextBlock Label(string text) => new() { Text = text, FontSize = 11, Opacity = 0.7 };

    private static Button Swatch(string name, string hex, Action pick)
    {
        var button = new Button
        {
            Width = 22, Height = 22, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4), CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Color.Parse(hex)), BorderBrush = new SolidColorBrush(Color.Parse("#66887744")), BorderThickness = new Thickness(1)
        };
        ToolTip.SetTip(button, name);
        button.Click += (_, _) => pick();
        return button;
    }

    /// <summary>Paints the note: paper and ink colours, font, size, and keep-on-top.</summary>
    public void ApplyStyle(StickyNoteState style)
    {
        _style = style;
        if (!IsSticky) return;
        var paper = MacAppearance.ParseColor(style.Color);
        var ink = new SolidColorBrush(MacAppearance.ParseColor(style.FontColor));
        Background = new SolidColorBrush(paper);
        Foreground = ink;
        Editor.Foreground = ink; NameBox.Foreground = ink;
        Editor.Resources["TextControlForegroundFocused"] = ink; Editor.Resources["TextControlForegroundPointerOver"] = ink;
        NameBox.Resources["TextControlForegroundFocused"] = ink; NameBox.Resources["TextControlForegroundPointerOver"] = ink;
        Editor.FontFamily = new FontFamily(StickyNotes.MacFont(style.FontFamily));
        Editor.FontSize = style.FontSize;
        Status.Foreground = new SolidColorBrush(MacAppearance.ParseColor(style.FontColor), 0.7);
        Topmost = style.Pinned; // The sticky note's own "keep on top" option.
        PinButton.Opacity = style.Pinned ? 1 : 0.45;
        FontBox.SelectedItem = StickyNotes.Fonts.Contains(style.FontFamily) ? style.FontFamily : null;
        SizeBox.SelectedItem = StickyNotes.FontSizes.Contains(style.FontSize) ? style.FontSize.ToString() : null;
        Title = "📌 " + style.Name;
        if (!NameBox.IsFocused) NameBox.Text = style.Name;
    }

    private async Task SaveStyleAsync(StickyNoteState style)
    {
        var saved = await _workspace.SaveStickyAsync(Item.Id, style);
        Item = saved;
        ApplyStyle(StickyNotes.StateOf(saved));
    }

    private void ToggleChecklist()
    {
        if (_rich) return;
        var (text, caret) = StickyNotes.ToggleChecklist(Editor.Text ?? "", Editor.CaretIndex);
        Editor.Text = text; Editor.CaretIndex = caret; Editor.Focus();
    }

    /// <summary>
    /// Shows a change saved elsewhere. Text the user is still typing is never replaced; the next autosave wins.
    /// </summary>
    public void ApplyExternal(Link link)
    {
        if (link.Id != Item.Id) return;
        Item = link;
        var rich = MacWorkspace.IsRichNote(link.Notes);
        var text = rich ? link.NotesSearchText ?? "" : link.Notes ?? "";
        if ((Editor.Text ?? "") == _saved && text != _saved)
        {
            _rich = rich; Editor.IsReadOnly = rich; ChecklistButton.IsEnabled = !rich;
            _saved = text; Editor.Text = text; _save.Stop();
        }
        if (IsSticky) ApplyStyle(StickyNotes.StateOf(link));
        else Title = link.Name;
    }

    /// <summary>Overrides the glass background only for regular notes; sticky notes keep their paper colour.</summary>
    public override void ApplyAppearance(MacPreferences preferences)
    {
        if (!IsSticky) base.ApplyAppearance(preferences);
    }

    public async Task SaveAsync()
    {
        var text = Editor.Text ?? "";
        if (text == _saved || _rich) return;
        await _workspace.SaveNoteTextAsync(Item.Id, text);
        _saved = text;
        Status.Text = "Saved " + DateTime.Now.ToString("t");
    }
}
