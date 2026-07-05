namespace WinWork.Core.Utils;

/// <summary>
/// A parsed global hotkey gesture: modifier flags plus a normalized key token
/// ("W", "D0", "F5"). Framework-agnostic so it is testable in Core; the UI layer
/// maps <see cref="Key"/> onto WPF's Key enum (the "D0".."D9" digit names match it).
/// </summary>
public sealed record HotkeyGesture(bool Control, bool Shift, bool Alt, bool Windows, string Key)
{
    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Control) parts.Add("Ctrl");
        if (Shift) parts.Add("Shift");
        if (Alt) parts.Add("Alt");
        if (Windows) parts.Add("Win");
        parts.Add(Key);
        return string.Join("+", parts);
    }
}

/// <summary>
/// Parses user-entered hotkey strings like "Ctrl+Shift+W" or "alt + f5".
/// Accepted modifiers: Ctrl/Control, Shift, Alt, Win/Windows (any order, any case).
/// Accepted keys: a single letter, a single digit, or F1–F24.
/// At least one modifier is required (a bare key would swallow normal typing system-wide).
/// </summary>
public static class HotkeyGestureParser
{
    public static bool TryParse(string? text, out HotkeyGesture? gesture)
    {
        gesture = null;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        bool ctrl = false, shift = false, alt = false, win = false;
        string? key = null;

        foreach (var raw in text.Split('+'))
        {
            var token = raw.Trim();
            if (token.Length == 0)
                return false;

            switch (token.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    ctrl = true;
                    continue;
                case "SHIFT":
                    shift = true;
                    continue;
                case "ALT":
                    alt = true;
                    continue;
                case "WIN":
                case "WINDOWS":
                    win = true;
                    continue;
            }

            if (key != null)
                return false; // more than one non-modifier token

            key = NormalizeKey(token);
            if (key == null)
                return false;
        }

        if (key == null || !(ctrl || shift || alt || win))
            return false;

        gesture = new HotkeyGesture(ctrl, shift, alt, win, key);
        return true;
    }

    private static string? NormalizeKey(string token)
    {
        if (token.Length == 1 && char.IsAsciiLetter(token[0]))
            return char.ToUpperInvariant(token[0]).ToString();

        // WPF's Key enum names digits "D0".."D9"
        if (token.Length == 1 && char.IsAsciiDigit(token[0]))
            return "D" + token;

        if (token.Length >= 2 && (token[0] == 'F' || token[0] == 'f')
            && int.TryParse(token.AsSpan(1), out var f) && f >= 1 && f <= 24)
            return "F" + f;

        return null;
    }
}
