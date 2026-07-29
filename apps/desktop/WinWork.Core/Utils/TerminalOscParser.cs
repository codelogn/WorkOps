namespace WinWork.Core.Utils;

/// <summary>The working directories found in a chunk, plus any incomplete sequence carried over.</summary>
public sealed record TerminalOscResult(IReadOnlyList<string> WorkingDirectories, string Remainder);

/// <summary>
/// Scans decoded terminal output for OSC 7 / OSC 9;9 "current working directory" shell-integration
/// reports — the same mechanism iTerm2 and Windows Terminal use to know where a shell is `cd`'d
/// to, since ConPTY itself never exposes a child's working directory.
///
/// ConPTY output can split an escape sequence across two reads, so every call returns a
/// <see cref="TerminalOscResult.Remainder"/>: any trailing partial sequence the caller should
/// prepend to the next chunk before scanning again.
/// </summary>
public static class TerminalOscParser
{
    private const char Esc = '\u001b';
    private static readonly string OscIntroducer = Esc + "]";
    private static readonly string StringTerminator = Esc + "\\";

    public static TerminalOscResult Scan(string buffer)
    {
        var found = new List<string>();
        int searchFrom = 0;

        while (true)
        {
            int oscStart = buffer.IndexOf(OscIntroducer, searchFrom, StringComparison.Ordinal);
            if (oscStart < 0)
                return new TerminalOscResult(found, string.Empty);

            int bel = buffer.IndexOf('\a', oscStart);
            int st = buffer.IndexOf(StringTerminator, oscStart, StringComparison.Ordinal);
            bool belWins = bel >= 0 && (st < 0 || bel < st);
            int terminator = belWins ? bel : st;

            if (terminator < 0)
                return new TerminalOscResult(found, buffer[oscStart..]);   // incomplete — keep for next time

            int payloadStart = oscStart + OscIntroducer.Length;
            string payload = buffer.Substring(payloadStart, terminator - payloadStart);

            var dir = ExtractDirectory(payload);
            if (dir != null) found.Add(dir);

            searchFrom = terminator + (belWins ? 1 : StringTerminator.Length);
        }
    }

    private static string? ExtractDirectory(string payload)
    {
        // OSC 9;9;"C:\path"  (ConEmu / Windows Terminal convention)
        if (payload.StartsWith("9;9;", StringComparison.Ordinal))
        {
            var path = payload["9;9;".Length..].Trim('"');
            return string.IsNullOrEmpty(path) ? null : path;
        }

        // OSC 7;file://host/C:/path  (the original xterm/iTerm2 convention)
        if (payload.StartsWith("7;", StringComparison.Ordinal))
        {
            var uriPart = payload["7;".Length..];
            if (Uri.TryCreate(uriPart, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeFile)
                return Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        }

        return null;
    }
}
