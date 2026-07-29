namespace WinWork.Core.Utils;

/// <summary>
/// Remaps the fixed default ANSI hex values VtNetCore renders onto the colours of the active
/// scheme, so a theme actually recolours program output (an error in red, a colored prompt, `ls
/// --color`) and not just the pane background.
///
/// VtNetCore resolves an SGR colour index to a hex string before the host ever sees it, using a
/// fixed classic-xterm palette (confirmed by reflecting <c>TerminalAttribute.WebColor</c>).
/// Anything outside that specific 16-value set — 24-bit true colour output — is left untouched.
///
/// Background is handled slightly differently from foreground: VtNetCore stamps an explicit
/// background hex on every span, including perfectly plain, never-colored text, and that default
/// is indistinguishable from an explicit "set background to ANSI black" (both are "#000000").
/// Mapping that value to the scheme's own <see cref="TerminalColorScheme.Background"/> — rather
/// than to <see cref="TerminalAnsiPalette.Black"/> — is what makes an untouched line show the
/// scheme's actual background colour instead of plain black.
/// </summary>
public static class TerminalPaletteMapper
{
    /// <summary>Remaps an explicit foreground colour. Unset/unknown values pass through unchanged.</summary>
    public static string? RemapForeground(string? hex, TerminalAnsiPalette? palette)
    {
        if (palette == null || string.IsNullOrEmpty(hex)) return hex;
        return LookUp(hex, palette) ?? hex;
    }

    /// <summary>
    /// Remaps an explicit background colour, treating VtNetCore's default "#000000" as "no
    /// override" (returns null, so the caller lets the scheme's own background show through)
    /// rather than as the scheme's ANSI black.
    /// </summary>
    public static string? RemapBackground(string? hex, TerminalAnsiPalette? palette)
    {
        if (string.IsNullOrEmpty(hex)) return null;
        if (string.Equals(hex, "#000000", StringComparison.OrdinalIgnoreCase)) return null;
        if (palette == null) return hex;
        return LookUp(hex, palette) ?? hex;
    }

    private static string? LookUp(string hex, TerminalAnsiPalette palette) => hex.ToUpperInvariant() switch
    {
        "#000000" => palette.Black,
        "#7F7F7F" => palette.BrightBlack,
        "#CD0000" => palette.Red,
        "#FF0000" => palette.BrightRed,
        "#00CD00" => palette.Green,
        "#00FF00" => palette.BrightGreen,
        "#CDCD00" => palette.Yellow,
        "#FFFF00" => palette.BrightYellow,
        "#0000CD" => palette.Blue,
        "#5C5CFF" => palette.BrightBlue,
        "#CD00CD" => palette.Magenta,
        "#FF00FF" => palette.BrightMagenta,
        "#00CDCD" => palette.Cyan,
        "#00FFFF" => palette.BrightCyan,
        "#CDCDCD" => palette.White,
        "#FFFFFF" => palette.BrightWhite,
        _ => null,
    };
}
