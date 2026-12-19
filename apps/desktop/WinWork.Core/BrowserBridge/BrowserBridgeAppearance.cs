using System.Globalization;

namespace WinWork.Core.BrowserBridge;

/// <summary>
/// Maps WorkOps appearance settings (Theme, BackgroundColor) to what the browser extension's
/// "Match WorkOps" theme needs: the tint colour as #RRGGBB, and which text palette ("dark" =
/// light text, "light" = dark text) stays readable on it. Pure, so every branch is testable.
/// </summary>
public static class BrowserBridgeAppearance
{
    /// <summary>WorkOps theme setting → "dark" | "light" | "auto" (unknown values fall back to dark, the app default).</summary>
    public static string NormalizeTheme(string? theme) => (theme ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "light" => "light",
        "auto" or "system" => "auto",
        _ => "dark",
    };

    /// <summary>
    /// Parses #RGB, #RRGGBB or WPF-style #AARRGGBB (the '#' is optional). Alpha is ignored: the
    /// opacity is supplied separately from the WorkOps BackgroundOpacity setting.
    /// </summary>
    public static bool TryParseColor(string? value, out (byte R, byte G, byte B) rgb)
    {
        rgb = default;
        var hex = (value ?? string.Empty).Trim().TrimStart('#');
        if (hex.Length == 3)
            hex = string.Concat(hex.Select(c => new string(c, 2)));
        else if (hex.Length == 8)
            hex = hex[2..];
        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n))
            return false;

        rgb = ((byte)(n >> 16), (byte)(n >> 8 & 0xFF), (byte)(n & 0xFF));
        return true;
    }

    public static string ToHex((byte R, byte G, byte B) rgb) => $"#{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}";

    /// <summary>WCAG relative luminance, 0 (black) … 1 (white).</summary>
    public static double RelativeLuminance((byte R, byte G, byte B) rgb)
    {
        static double Channel(byte c)
        {
            var s = c / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(rgb.R) + 0.7152 * Channel(rgb.G) + 0.0722 * Channel(rgb.B);
    }

    /// <summary>"light" (dark text) when black text contrasts better than white text, else "dark".</summary>
    public static string PaletteFor((byte R, byte G, byte B) rgb)
    {
        var l = RelativeLuminance(rgb);
        var contrastWithWhite = 1.05 / (l + 0.05);
        var contrastWithBlack = (l + 0.05) / 0.05;
        return contrastWithBlack > contrastWithWhite ? "light" : "dark";
    }

    /// <summary>Builds the /api/v1/appearance payload. Without a usable colour the palette follows the theme.</summary>
    public static BridgeAppearance Build(string? theme, string? backgroundColor, int opacity = 95)
    {
        var t = NormalizeTheme(theme);
        return TryParseColor(backgroundColor, out var rgb)
            ? new BridgeAppearance(t, ToHex(rgb), PaletteFor(rgb), Math.Clamp(opacity, 10, 100))
            : new BridgeAppearance(t, null, t, Math.Clamp(opacity, 10, 100));
    }
}
