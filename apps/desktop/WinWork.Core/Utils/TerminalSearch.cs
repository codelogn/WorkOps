using System.Text.RegularExpressions;

namespace WinWork.Core.Utils;

/// <summary>How a terminal search interprets its pattern.</summary>
public sealed record TerminalSearchOptions(bool MatchCase = false, bool WholeWord = false, bool UseRegex = false)
{
    public static readonly TerminalSearchOptions Default = new();
}

/// <summary>
/// A hit, anchored at the physical buffer cell where it starts. <see cref="Length"/> is the
/// whole match, so it may run past the end of <see cref="Row"/> when the line was wrapped —
/// use <see cref="TerminalSearch.ToSegments"/> to split it into per-row pieces for drawing.
/// </summary>
public readonly record struct TerminalMatch(int Row, int Column, int Length, int LineIndex);

/// <summary>One row's worth of a match, safe to turn straight into a highlight rectangle.</summary>
public readonly record struct TerminalMatchSegment(int Row, int Column, int Length);

/// <summary>
/// Pure text search over terminal scrollback, with the literal / whole-word / regex semantics
/// the find bar exposes. Nothing here throws: the user types a regex one character at a time,
/// so a half-written pattern must simply yield no matches rather than blow up the UI.
/// </summary>
public static class TerminalSearch
{
    /// <summary>Caps catastrophic backtracking on user-supplied patterns.</summary>
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Whether the pattern can be searched at all. Literal patterns are always valid; a regex
    /// is valid only if it compiles. Drives the "bad pattern" affordance in the find bar.
    /// </summary>
    public static bool IsValidPattern(string? pattern, TerminalSearchOptions? options = null)
    {
        if (string.IsNullOrEmpty(pattern)) return false;
        options ??= TerminalSearchOptions.Default;
        if (!options.UseRegex) return true;
        return TryCompile(pattern, options) != null;
    }

    /// <summary>Compiles a regex pattern, or returns null if it is malformed.</summary>
    public static Regex? TryCompile(string? pattern, TerminalSearchOptions? options = null)
    {
        if (string.IsNullOrEmpty(pattern)) return null;
        options ??= TerminalSearchOptions.Default;

        var regexOptions = RegexOptions.None;
        if (!options.MatchCase) regexOptions |= RegexOptions.IgnoreCase;

        try
        {
            return new Regex(pattern, regexOptions, RegexTimeout);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds every match across <paramref name="rows"/>, rejoining wrapped rows first so a hit
    /// that straddles a wrap is found. Returned rows are indices into <paramref name="rows"/>
    /// shifted by <paramref name="firstRowIndex"/>, which callers set when their corpus does
    /// not start at buffer row 0 (the alternate screen buffer).
    /// </summary>
    public static IReadOnlyList<TerminalMatch> FindAll(
        IReadOnlyList<string>? rows,
        string? pattern,
        TerminalSearchOptions? options = null,
        int terminalWidth = 0,
        int firstRowIndex = 0)
    {
        var matches = new List<TerminalMatch>();
        if (rows == null || rows.Count == 0 || string.IsNullOrEmpty(pattern))
            return matches;

        options ??= TerminalSearchOptions.Default;

        var logicalLines = TerminalLineWrapper.Join(rows, terminalWidth);
        Regex? regex = options.UseRegex ? TryCompile(pattern, options) : null;
        if (options.UseRegex && regex == null)
            return matches;   // malformed pattern — no matches, no exception

        for (int lineIndex = 0; lineIndex < logicalLines.Count; lineIndex++)
        {
            var line = logicalLines[lineIndex];
            foreach (var (offset, length) in FindInLine(line.Text, pattern, options, regex))
            {
                var (row, column) = TerminalLineWrapper.ToBufferPosition(line, offset, terminalWidth);
                matches.Add(new TerminalMatch(row + firstRowIndex, column, length, lineIndex));
            }
        }

        return matches;
    }

    private static IEnumerable<(int Offset, int Length)> FindInLine(
        string text, string pattern, TerminalSearchOptions options, Regex? regex)
    {
        if (string.IsNullOrEmpty(text))
            yield break;

        if (regex != null)
        {
            Match match;
            try
            {
                match = regex.Match(text);
            }
            catch (RegexMatchTimeoutException)
            {
                yield break;
            }

            while (match.Success)
            {
                // A zero-width match (e.g. "a*") would match at every position; those are noise
                // in a find bar, and advancing past them needs care to avoid an infinite loop.
                if (match.Length > 0 && (!options.WholeWord || IsWholeWord(text, match.Index, match.Length)))
                    yield return (match.Index, match.Length);

                int nextStart = match.Index + Math.Max(1, match.Length);
                if (nextStart > text.Length) yield break;

                try
                {
                    match = regex.Match(text, nextStart);
                }
                catch (RegexMatchTimeoutException)
                {
                    yield break;
                }
            }
            yield break;
        }

        var comparison = options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int index = 0;
        while (index <= text.Length - pattern.Length)
        {
            int found = text.IndexOf(pattern, index, comparison);
            if (found < 0) yield break;

            if (!options.WholeWord || IsWholeWord(text, found, pattern.Length))
            {
                yield return (found, pattern.Length);
                index = found + pattern.Length;   // matches do not overlap
            }
            else
            {
                index = found + 1;                // keep looking past a rejected boundary
            }
        }
    }

    /// <summary>
    /// Splits a match into one segment per physical row. A match that never wraps yields a
    /// single segment.
    /// </summary>
    public static IReadOnlyList<TerminalMatchSegment> ToSegments(TerminalMatch match, int terminalWidth)
    {
        var segments = new List<TerminalMatchSegment>();
        if (match.Length <= 0)
            return segments;

        if (terminalWidth <= 0)
        {
            segments.Add(new TerminalMatchSegment(match.Row, match.Column, match.Length));
            return segments;
        }

        int row = match.Row;
        int column = match.Column;
        int remaining = match.Length;

        while (remaining > 0)
        {
            int take = Math.Min(remaining, terminalWidth - column);
            if (take <= 0) break;   // defensive: a column past the row width cannot advance

            segments.Add(new TerminalMatchSegment(row, column, take));
            remaining -= take;
            row++;
            column = 0;
        }

        return segments;
    }

    /// <summary>Next match index, wrapping past the end. Returns -1 when there are no matches.</summary>
    public static int NextIndex(int current, int count) =>
        count <= 0 ? -1 : (current < 0 ? 0 : (current + 1) % count);

    /// <summary>Previous match index, wrapping past the start. Returns -1 when there are no matches.</summary>
    public static int PreviousIndex(int current, int count) =>
        count <= 0 ? -1 : (current <= 0 ? count - 1 : current - 1);

    /// <summary>
    /// Index of the first match at or after <paramref name="row"/>, so opening the find bar
    /// selects a hit near what the user is already looking at rather than jumping to the top.
    /// Falls back to the first match.
    /// </summary>
    public static int FirstIndexAtOrAfter(IReadOnlyList<TerminalMatch>? matches, int row)
    {
        if (matches == null || matches.Count == 0) return -1;

        for (int i = 0; i < matches.Count; i++)
            if (matches[i].Row >= row) return i;

        return 0;
    }

    /// <summary>The "3 of 17" counter shown next to the search box.</summary>
    public static string FormatStatus(int index, int count)
    {
        if (count <= 0) return "No matches";
        if (index < 0 || index >= count) return count == 1 ? "1 match" : $"{count} matches";
        return $"{index + 1} of {count}";
    }

    /// <summary>
    /// The distinct logical lines containing matches, in buffer order — what "copy matches"
    /// puts on the clipboard. A line matched several times still appears once.
    /// </summary>
    public static IReadOnlyList<string> MatchingLines(
        IReadOnlyList<string>? rows,
        IReadOnlyList<TerminalMatch>? matches,
        int terminalWidth)
    {
        var lines = new List<string>();
        if (rows == null || rows.Count == 0 || matches == null || matches.Count == 0)
            return lines;

        var logicalLines = TerminalLineWrapper.Join(rows, terminalWidth);
        var seen = new HashSet<int>();

        foreach (var match in matches)
        {
            if (match.LineIndex < 0 || match.LineIndex >= logicalLines.Count) continue;
            if (!seen.Add(match.LineIndex)) continue;
            lines.Add(logicalLines[match.LineIndex].Text.TrimEnd());
        }

        return lines;
    }

    private static bool IsWholeWord(string text, int start, int length)
    {
        if (start > 0 && IsWordChar(text[start - 1]))
            return false;

        int end = start + length;
        if (end < text.Length && IsWordChar(text[end]))
            return false;

        return true;
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
}
