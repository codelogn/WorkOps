namespace WinWork.Core.Services;

/// <summary>
/// Non-printable keys a terminal control needs to translate into byte sequences.
/// Printable characters are sent as-is (UTF-8) and don't go through this encoder.
/// </summary>
public enum TerminalKey
{
    Up, Down, Left, Right,
    Home, End, PageUp, PageDown,
    Tab, Enter, Backspace, Delete, Escape,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12
}

/// <summary>
/// Encodes terminal key presses into the raw xterm/VT100 byte sequences a remote shell expects.
/// Pure mapping logic with no UI or ConPTY dependency, so it can be unit tested directly.
/// </summary>
public static class TerminalKeyEncoder
{
    private static readonly char Esc = (char)0x1B;

    /// <summary>
    /// Encodes a non-printable key into its byte sequence. Returns null for keys with no
    /// special encoding (the caller should fall back to normal text input for those).
    /// </summary>
    /// <param name="applicationCursorKeys">
    /// True when the terminal is in DECCKM "application cursor keys" mode, which changes the
    /// arrow-key escape sequence prefix from CSI (ESC + "[") to SS3 (ESC + "O").
    /// </param>
    public static byte[]? Encode(TerminalKey key, bool applicationCursorKeys = false)
    {
        var arrowPrefix = Esc + (applicationCursorKeys ? "O" : "[");
        return key switch
        {
            TerminalKey.Up => Bytes(arrowPrefix + "A"),
            TerminalKey.Down => Bytes(arrowPrefix + "B"),
            TerminalKey.Right => Bytes(arrowPrefix + "C"),
            TerminalKey.Left => Bytes(arrowPrefix + "D"),
            TerminalKey.Home => Bytes(Esc + "[H"),
            TerminalKey.End => Bytes(Esc + "[F"),
            TerminalKey.PageUp => Bytes(Esc + "[5~"),
            TerminalKey.PageDown => Bytes(Esc + "[6~"),
            TerminalKey.Tab => Bytes("\t"),
            TerminalKey.Enter => Bytes("\r"),
            TerminalKey.Backspace => new[] { (byte)0x7F },
            TerminalKey.Delete => Bytes(Esc + "[3~"),
            TerminalKey.Escape => new[] { (byte)Esc },
            TerminalKey.F1 => Bytes(Esc + "OP"),
            TerminalKey.F2 => Bytes(Esc + "OQ"),
            TerminalKey.F3 => Bytes(Esc + "OR"),
            TerminalKey.F4 => Bytes(Esc + "OS"),
            TerminalKey.F5 => Bytes(Esc + "[15~"),
            TerminalKey.F6 => Bytes(Esc + "[17~"),
            TerminalKey.F7 => Bytes(Esc + "[18~"),
            TerminalKey.F8 => Bytes(Esc + "[19~"),
            TerminalKey.F9 => Bytes(Esc + "[20~"),
            TerminalKey.F10 => Bytes(Esc + "[21~"),
            TerminalKey.F11 => Bytes(Esc + "[23~"),
            TerminalKey.F12 => Bytes(Esc + "[24~"),
            _ => null
        };
    }

    /// <summary>
    /// Encodes Ctrl+&lt;letter&gt; (e.g. Ctrl+C -&gt; 0x03) into its single control-character byte.
    /// Returns null for letters outside A-Z.
    /// </summary>
    public static byte[]? EncodeControlChar(char letter)
    {
        var upper = char.ToUpperInvariant(letter);
        if (upper < 'A' || upper > 'Z') return null;
        return new[] { (byte)(upper - 'A' + 1) };
    }

    private static byte[] Bytes(string s) => System.Text.Encoding.ASCII.GetBytes(s);
}
