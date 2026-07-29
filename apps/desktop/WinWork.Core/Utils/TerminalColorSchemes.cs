namespace WinWork.Core.Utils;

/// <summary>The 16 ANSI colours a terminal scheme provides, as 6-digit hex strings.</summary>
public sealed record TerminalAnsiPalette(
    string Black, string Red, string Green, string Yellow, string Blue, string Magenta, string Cyan, string White,
    string BrightBlack, string BrightRed, string BrightGreen, string BrightYellow,
    string BrightBlue, string BrightMagenta, string BrightCyan, string BrightWhite);

/// <summary>A named terminal colour scheme: background, foreground, cursor, and the ANSI palette.</summary>
public sealed record TerminalColorScheme(
    string Name, string Background, string Foreground, string Cursor, TerminalAnsiPalette Palette);

/// <summary>
/// Built-in terminal colour schemes. The macOS Terminal.app-style entries (Basic, Pro, Homebrew,
/// Novel, Man Page, Ocean, Red Sands, Grass) are close approximations of Apple's built-in
/// profiles of the same name, not byte-for-byte extractions. Solarized, Dracula, Nord and
/// Campbell reproduce their well-known, widely published palettes.
/// </summary>
public static class TerminalColorSchemes
{
    public const string DefaultSchemeName = "Pro";

    public static IReadOnlyList<TerminalColorScheme> All { get; } = BuildAll();

    public static TerminalColorScheme Default { get; } = All.First(s => s.Name == DefaultSchemeName);

    public static TerminalColorScheme? TryGet(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        foreach (var scheme in All)
            if (string.Equals(scheme.Name, name, StringComparison.OrdinalIgnoreCase))
                return scheme;
        return null;
    }

    private static List<TerminalColorScheme> BuildAll()
    {
        var xterm = new TerminalAnsiPalette(
            Black: "#000000", Red: "#CD0000", Green: "#00CD00", Yellow: "#CDCD00",
            Blue: "#0000CD", Magenta: "#CD00CD", Cyan: "#00CDCD", White: "#CDCDCD",
            BrightBlack: "#7F7F7F", BrightRed: "#FF0000", BrightGreen: "#00FF00", BrightYellow: "#FFFF00",
            BrightBlue: "#5C5CFF", BrightMagenta: "#FF00FF", BrightCyan: "#00FFFF", BrightWhite: "#FFFFFF");

        var campbell = new TerminalAnsiPalette(
            Black: "#0C0C0C", Red: "#C50F1F", Green: "#13A10E", Yellow: "#C19C00",
            Blue: "#0037DA", Magenta: "#881798", Cyan: "#3A96DD", White: "#CCCCCC",
            BrightBlack: "#767676", BrightRed: "#E74856", BrightGreen: "#16C60C", BrightYellow: "#F9F1A5",
            BrightBlue: "#3B78FF", BrightMagenta: "#B4009E", BrightCyan: "#61D6D6", BrightWhite: "#F2F2F2");

        var solarized = new TerminalAnsiPalette(
            Black: "#073642", Red: "#DC322F", Green: "#859900", Yellow: "#B58900",
            Blue: "#268BD2", Magenta: "#D33682", Cyan: "#2AA198", White: "#EEE8D5",
            BrightBlack: "#002B36", BrightRed: "#CB4B16", BrightGreen: "#586E75", BrightYellow: "#657B83",
            BrightBlue: "#839496", BrightMagenta: "#6C71C4", BrightCyan: "#93A1A1", BrightWhite: "#FDF6E3");

        var dracula = new TerminalAnsiPalette(
            Black: "#21222C", Red: "#FF5555", Green: "#50FA7B", Yellow: "#F1FA8C",
            Blue: "#BD93F9", Magenta: "#FF79C6", Cyan: "#8BE9FD", White: "#F8F8F2",
            BrightBlack: "#6272A4", BrightRed: "#FF6E6E", BrightGreen: "#69FF94", BrightYellow: "#FFFFA5",
            BrightBlue: "#D6ACFF", BrightMagenta: "#FF92DF", BrightCyan: "#A4FFFF", BrightWhite: "#FFFFFF");

        var nord = new TerminalAnsiPalette(
            Black: "#3B4252", Red: "#BF616A", Green: "#A3BE8C", Yellow: "#EBCB8B",
            Blue: "#81A1C1", Magenta: "#B48EAD", Cyan: "#88C0D0", White: "#E5E9F0",
            BrightBlack: "#4C566A", BrightRed: "#BF616A", BrightGreen: "#A3BE8C", BrightYellow: "#EBCB8B",
            BrightBlue: "#81A1C1", BrightMagenta: "#B48EAD", BrightCyan: "#8FBCBB", BrightWhite: "#ECEFF4");

        return new List<TerminalColorScheme>
        {
            new("Basic", Background: "#FFFFFF", Foreground: "#000000", Cursor: "#000000", xterm),
            new("Pro", Background: "#000000", Foreground: "#F2F2F2", Cursor: "#B0B0B0", xterm),
            new("Homebrew", Background: "#000000", Foreground: "#00FF00", Cursor: "#00FF00", xterm),
            new("Novel", Background: "#DCD5C3", Foreground: "#37241C", Cursor: "#37241C", xterm),
            new("Man Page", Background: "#FFFFCC", Foreground: "#000000", Cursor: "#000000", xterm),
            new("Ocean", Background: "#1F3B57", Foreground: "#E0F0FF", Cursor: "#E0F0FF", xterm),
            new("Red Sands", Background: "#4B0F0F", Foreground: "#FFE4C4", Cursor: "#FFE4C4", xterm),
            new("Grass", Background: "#295E38", Foreground: "#E0FFE0", Cursor: "#E0FFE0", xterm),
            new("Campbell", Background: "#0C0C0C", Foreground: "#CCCCCC", Cursor: "#CCCCCC", campbell),
            new("Solarized Dark", Background: "#002B36", Foreground: "#839496", Cursor: "#839496", solarized),
            new("Solarized Light", Background: "#FDF6E3", Foreground: "#657B83", Cursor: "#657B83", solarized),
            new("Dracula", Background: "#282A36", Foreground: "#F8F8F2", Cursor: "#F8F8F2", dracula),
            new("Nord", Background: "#2E3440", Foreground: "#D8DEE9", Cursor: "#D8DEE9", nord),
        };
    }
}
