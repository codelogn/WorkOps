using WinWork.Models;

namespace WinWork.Core.Utils;

/// <summary>A fully resolved, ready-to-render terminal appearance — no nulls, everything clamped.</summary>
public sealed record ResolvedTerminalAppearance(
    string Background,
    string Foreground,
    string Cursor,
    TerminalAnsiPalette Palette,
    string FontFamily,
    double FontSize,
    double LineHeight,
    double Opacity,
    TerminalCursorStyle CursorStyle,
    bool CursorBlink);

/// <summary>
/// Resolves a profile's appearance: profile override → workspace default → built-in scheme,
/// validating everything along the way so a corrupted or hand-edited value (an unknown scheme
/// name, a malformed hex, an out-of-range font size) can never reach the renderer.
/// </summary>
public static class TerminalAppearanceResolver
{
    public const string DefaultFontFamily = "Consolas";
    public const double DefaultFontSize = 14;
    public const double DefaultLineHeight = 1.0;
    public const double DefaultOpacity = 1.0;

    public const double MinFontSize = 8, MaxFontSize = 32;
    public const double MinLineHeight = 0.8, MaxLineHeight = 2.0;
    public const double MinOpacity = 0.3, MaxOpacity = 1.0;

    public static ResolvedTerminalAppearance Resolve(
        TerminalAppearanceConfig? profileAppearance,
        TerminalAppearanceConfig? workspaceDefault)
    {
        var scheme = TerminalColorSchemes.TryGet(profileAppearance?.Scheme)
                  ?? TerminalColorSchemes.TryGet(workspaceDefault?.Scheme)
                  ?? TerminalColorSchemes.Default;

        string background = FirstValidHex(profileAppearance?.Background, workspaceDefault?.Background) ?? scheme.Background;
        string foreground = FirstValidHex(profileAppearance?.Foreground, workspaceDefault?.Foreground) ?? scheme.Foreground;

        string fontFamily = FirstNonEmpty(profileAppearance?.FontFamily, workspaceDefault?.FontFamily) ?? DefaultFontFamily;
        double fontSize = Math.Clamp(profileAppearance?.FontSize ?? workspaceDefault?.FontSize ?? DefaultFontSize, MinFontSize, MaxFontSize);
        double lineHeight = Math.Clamp(profileAppearance?.LineHeight ?? workspaceDefault?.LineHeight ?? DefaultLineHeight, MinLineHeight, MaxLineHeight);
        double opacity = Math.Clamp(profileAppearance?.Opacity ?? workspaceDefault?.Opacity ?? DefaultOpacity, MinOpacity, MaxOpacity);
        var cursorStyle = profileAppearance?.CursorStyle ?? workspaceDefault?.CursorStyle ?? TerminalCursorStyle.Block;
        bool cursorBlink = profileAppearance?.CursorBlink ?? workspaceDefault?.CursorBlink ?? true;

        return new ResolvedTerminalAppearance(
            background, foreground, scheme.Cursor, scheme.Palette,
            fontFamily, fontSize, lineHeight, opacity, cursorStyle, cursorBlink);
    }

    /// <summary>Whether a string is a well-formed <c>#RRGGBB</c> or <c>#AARRGGBB</c> hex colour.</summary>
    public static bool IsValidHex(string? value)
    {
        if (string.IsNullOrEmpty(value) || value[0] != '#') return false;
        var hex = value.AsSpan(1);
        if (hex.Length != 6 && hex.Length != 8) return false;
        foreach (var c in hex)
            if (!Uri.IsHexDigit(c)) return false;
        return true;
    }

    private static string? FirstValidHex(params string?[] candidates)
    {
        foreach (var c in candidates)
            if (IsValidHex(c)) return c;
        return null;
    }

    private static string? FirstNonEmpty(params string?[] candidates)
    {
        foreach (var c in candidates)
            if (!string.IsNullOrWhiteSpace(c)) return c;
        return null;
    }
}
