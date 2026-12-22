using WinWork.Models;

namespace WorkOps.Mac;

/// <summary>A sticky note's look, as the note's own toolbar edits it (the same fields Windows saves).</summary>
public sealed record StickyNoteState(string Name, string Color, string FontColor, string FontFamily, double FontSize, bool Pinned);

/// <summary>
/// Shared sticky-note choices and the checklist editing that the Windows note window offers. Pure, so it is
/// tested without a Mac. Checklist items are the same "☐ " / "☑ " glyph at the start of a line that Windows
/// uses, so a checklist made on one device toggles on the other.
/// </summary>
public static class StickyNotes
{
    public const string DefaultColor = "#FFFACD";
    public const string DefaultFontColor = "#333311";
    public const string DefaultFontFamily = "Segoe UI";
    public const double DefaultFontSize = 14;
    public const string Unchecked = "☐ ";
    public const string Checked = "☑ ";

    /// <summary>Same swatches, in the same order, as the Windows sticky note.</summary>
    public static readonly IReadOnlyList<(string Name, string Hex)> PaperColors =
    [
        ("Yellow", "#FFFACD"), ("Pink", "#FFD1DC"), ("Green", "#C1F0C1"), ("Blue", "#ADD8E6"),
        ("Purple", "#E6C1F0"), ("Orange", "#FFD4A3"), ("White", "#FFFFFF")
    ];
    public static readonly IReadOnlyList<(string Name, string Hex)> InkColors =
    [
        ("Dark", "#333311"), ("Black", "#000000"), ("White", "#FFFFFF"), ("Dark red", "#8B0000"), ("Dark blue", "#00008B")
    ];
    /// <summary>The Windows font names are what is saved, so both apps keep the same choice.</summary>
    public static readonly IReadOnlyList<string> Fonts =
        ["Segoe UI", "Consolas", "Arial", "Times New Roman", "Verdana", "Georgia", "Comic Sans MS"];
    public static readonly IReadOnlyList<double> FontSizes = [10, 12, 14, 16, 18, 20, 24];

    /// <summary>The Mac font that stands in for a saved (Windows) font name.</summary>
    public static string MacFont(string? saved) => (saved ?? "").Trim() switch
    {
        "" or "Segoe UI" => "Helvetica Neue",
        "Consolas" => "Menlo",
        var other => other // Arial, Times New Roman, Verdana, Georgia and Comic Sans MS ship with macOS.
    };

    public static StickyNoteState StateOf(Link link) => new(link.Name,
        MacAppearance.IsValidColor(link.StickyNoteColor) ? link.StickyNoteColor!.Trim() : DefaultColor,
        MacAppearance.IsValidColor(link.StickyNoteFontColor) ? link.StickyNoteFontColor!.Trim() : DefaultFontColor,
        string.IsNullOrWhiteSpace(link.StickyNoteFontFamily) ? DefaultFontFamily : link.StickyNoteFontFamily.Trim(),
        link.StickyNoteFontSize is > 0 and <= 96 ? link.StickyNoteFontSize.Value : DefaultFontSize,
        link.StickyNotePinned);

    /// <summary>Checks a state before it is saved; throws a message the note shows in its status line.</summary>
    public static StickyNoteState Validate(StickyNoteState state)
    {
        var name = state.Name.Trim();
        if (name.Length == 0) throw new ArgumentException("Give the sticky note a name.");
        if (name.Length > 200) throw new ArgumentException("Keep the name to 200 characters.");
        if (!MacAppearance.TryNormalizeColor(state.Color, out var paper) || !MacAppearance.TryNormalizeColor(state.FontColor, out var ink))
            throw new ArgumentException("Use #RRGGBB colours.");
        if (state.FontSize is <= 0 or > 96) throw new ArgumentException("Text size must be 1 to 96.");
        var font = string.IsNullOrWhiteSpace(state.FontFamily) ? DefaultFontFamily : state.FontFamily.Trim();
        if (font.Length > 100) throw new ArgumentException("Choose a font from the list.");
        return state with { Name = name, Color = paper, FontColor = ink, FontFamily = font };
    }

    /// <summary>Bounds of the line that holds <paramref name="caret"/>: start index and length (without the line break).</summary>
    public static (int Start, int Length) LineAt(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        var start = caret == 0 ? 0 : text.LastIndexOf('\n', caret - 1) + 1;
        var end = text.IndexOf('\n', caret);
        if (end < 0) end = text.Length;
        return (start, end - start);
    }

    /// <summary>
    /// The checklist button: a checklist line flips between ☐ and ☑; any other line becomes an unchecked item,
    /// dropping a leading "-", "*" or "•" bullet so existing dash lists convert cleanly (as on Windows).
    /// Returns the new text and where the caret goes.
    /// </summary>
    public static (string Text, int Caret) ToggleChecklist(string text, int caret)
    {
        var (start, length) = LineAt(text, caret);
        var line = text.Substring(start, length);
        string replaced;
        if (line.StartsWith(Unchecked, StringComparison.Ordinal)) replaced = Checked + line[Unchecked.Length..];
        else if (line.StartsWith(Checked, StringComparison.Ordinal)) replaced = Unchecked + line[Checked.Length..];
        else
        {
            var body = line.TrimStart();
            if (body.Length > 0 && body[0] is '-' or '*' or '•') body = body[1..].TrimStart();
            replaced = Unchecked + body;
        }
        var result = text[..start] + replaced + text[(start + length)..];
        return (result, start + replaced.Length);
    }

    /// <summary>
    /// Enter at the end of a checklist line starts a new unchecked item, like Windows. Returns null when
    /// Enter should behave normally. Enter on an empty item ends the list (the glyph is removed).
    /// </summary>
    public static (string Text, int Caret)? ContinueChecklist(string text, int caret)
    {
        var (start, length) = LineAt(text, caret);
        var line = text.Substring(start, length);
        if (!IsChecklistLine(line)) return null;
        if (line.Length <= Unchecked.Length)
            return (text[..start] + text[(start + length)..], start);
        caret = Math.Clamp(caret, 0, text.Length);
        var insert = "\n" + Unchecked;
        return (text[..caret] + insert + text[caret..], caret + insert.Length);
    }

    public static bool IsChecklistLine(string line) =>
        line.StartsWith(Unchecked, StringComparison.Ordinal) || line.StartsWith(Checked, StringComparison.Ordinal);
}
