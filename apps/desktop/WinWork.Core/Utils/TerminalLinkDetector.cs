using System.Text.RegularExpressions;

namespace WinWork.Core.Utils;

public enum TerminalLinkKind { Web, File }

/// <summary>A detected link within a single line of terminal text.</summary>
public readonly record struct TerminalLinkMatch(int Start, int Length, string Url, TerminalLinkKind Kind);

/// <summary>
/// Finds URLs and Windows file paths in a line of terminal output, for Ctrl+click-to-open.
/// Trailing sentence punctuation and unmatched closing brackets are trimmed off the match, which
/// is where naive "everything up to whitespace" matchers produce broken links.
/// </summary>
public static class TerminalLinkDetector
{
    private static readonly Regex UrlRegex = new(
        @"(https?://|www\.)[^\s""'<>\)\]\}]+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex WindowsPathRegex = new(
        @"[A-Za-z]:\\[^\s""'<>\)\]\}]+",
        RegexOptions.Compiled);

    /// <summary>All links found in <paramref name="line"/>, in left-to-right order.</summary>
    public static IReadOnlyList<TerminalLinkMatch> FindAll(string? line)
    {
        var results = new List<TerminalLinkMatch>();
        if (string.IsNullOrEmpty(line)) return results;

        foreach (Match m in UrlRegex.Matches(line))
        {
            var (start, length) = TrimTrailingPunctuation(line, m.Index, m.Length);
            if (length <= 0) continue;

            var text = line.Substring(start, length);
            var url = text.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + text : text;
            results.Add(new TerminalLinkMatch(start, length, url, TerminalLinkKind.Web));
        }

        foreach (Match m in WindowsPathRegex.Matches(line))
        {
            if (results.Exists(r => Overlaps(r, m.Index, m.Length))) continue;

            var (start, length) = TrimTrailingPunctuation(line, m.Index, m.Length);
            if (length <= 0) continue;

            var text = line.Substring(start, length);
            results.Add(new TerminalLinkMatch(start, length, text, TerminalLinkKind.File));
        }

        results.Sort((a, b) => a.Start.CompareTo(b.Start));
        return results;
    }

    /// <summary>The link at <paramref name="column"/>, if any — for Ctrl+hover / Ctrl+click.</summary>
    public static TerminalLinkMatch? FindAt(string? line, int column)
    {
        foreach (var match in FindAll(line))
            if (column >= match.Start && column < match.Start + match.Length)
                return match;
        return null;
    }

    private static bool Overlaps(TerminalLinkMatch existing, int start, int length) =>
        start < existing.Start + existing.Length && start + length > existing.Start;

    /// <summary>
    /// Strips sentence-final punctuation off the end of a match — the character class both
    /// regexes use already excludes ')', ']' and '}' entirely, so a URL or path is never captured
    /// with a trailing (or embedded) closing bracket in the first place. That means a wrapping
    /// bracket like "(see http://x.com)" is handled for free, at the accepted cost that a URL
    /// containing a literal parenthesis (e.g. a Wikipedia article title) loses it too — the same
    /// trade-off other terminals' link detectors make.
    /// </summary>
    private static (int Start, int Length) TrimTrailingPunctuation(string line, int start, int length)
    {
        int end = start + length;

        while (end > start && line[end - 1] is '.' or ',' or ';' or ':' or '!' or '?' or '\'' or '"')
            end--;

        return (start, end - start);
    }
}
