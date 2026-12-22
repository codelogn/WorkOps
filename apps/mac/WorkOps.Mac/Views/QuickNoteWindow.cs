using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace WorkOps.Mac.Views;

public sealed class QuickNoteWindow : GlassWindow
{
    protected override bool IsWidget => true;
    private readonly TextBox _note = Ui.Input("An idea, a reminder, the next step…");
    private readonly Border _editor;
    private bool _expanded = true;
    private readonly Button _toggle;
    public QuickNoteWindow(MacWorkspace workspace)
    {
        Title = "Quick note"; Width = 440; Height = 380; MinHeight = 140; Topmost = true;
        _note.AcceptsReturn = true; _note.TextWrapping = TextWrapping.Wrap;
        _note.MinHeight = 100; _note.VerticalAlignment = VerticalAlignment.Stretch;
        _editor = new Border { Child = _note };
        _toggle = Ui.Button("Collapse", () => { });
        _toggle.Click += (_, _) =>
        {
            SetExpanded(!_expanded);
            _ = Run(() => workspace.SetSettingAsync("QuickNotes.Expanded", _expanded ? "true" : "false"));
        };
        var save = Ui.Button("Save new note", () => _ = Run(async () =>
        {
            if (string.IsNullOrWhiteSpace(_note.Text)) { Status.Text = "Write something before saving."; return; }
            var text = _note.Text;
            await workspace.SaveQuickNoteAsync(text);
            if (_note.Text == text) _note.Clear();
            Status.Text = "Saved to Quick Notes. Ready for the next idea.";
        }), true);
        Content = Frame("Quick note", "Every save creates a new note in Quick Notes.", _editor,
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save, _toggle } });
    }
    public void SetExpanded(bool expanded)
    {
        _expanded = expanded; _editor.IsVisible = expanded; _toggle.Content = expanded ? "Collapse" : "Expand";
        Height = expanded ? 380 : 230;
    }
    public void FocusEditor() => _note.Focus();
    public string NoteText { get => _note.Text ?? ""; set => _note.Text = value; }
}
