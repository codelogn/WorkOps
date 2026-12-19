using System.Windows.Documents;

namespace WinWork.UI.Utils;

/// <summary>
/// Detects and normalizes the two formats that can live in a Link's <c>Notes</c> column: plain
/// Markdown text (written by the quick add/edit dialog's <see cref="Controls.MarkdownTextBox"/>)
/// or a Base64 <c>XamlPackage</c>-serialized FlowDocument (written by the dedicated Notes/Sticky
/// Note rich-text windows via <see cref="FlowDocumentSerializer"/>). Both editors are kept, per
/// design — this exists so they can coexist safely: the quick editor never shows/overwrites raw
/// Base64 as garbled text, and global search can match rich-text content too (see
/// <c>NotesSearchText</c> on <c>Link</c>).
/// </summary>
public static class NotesContentFormat
{
    public static bool IsRichText(string? notes) =>
        FlowDocumentSerializer.DeserializeFromXaml(notes) != null;

    /// <summary>
    /// Plain-text extraction for search indexing, regardless of which format <paramref name="notes"/>
    /// is currently in — mirrors the WhiteboardSearchText/SpreadsheetSearchText pattern used
    /// elsewhere for the same "keep rich content searchable" problem.
    /// </summary>
    public static string ExtractSearchText(string? notes)
    {
        if (string.IsNullOrEmpty(notes))
            return string.Empty;

        var doc = FlowDocumentSerializer.DeserializeFromXaml(notes);
        if (doc == null)
            return notes; // already plain/Markdown text - searchable as-is

        var range = new TextRange(doc.ContentStart, doc.ContentEnd);
        return range.Text ?? string.Empty;
    }
}
