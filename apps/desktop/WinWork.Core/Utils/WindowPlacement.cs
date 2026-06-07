using System.Text.Json;

namespace WinWork.Core.Utils;

/// <summary>
/// Pure, serializable record of a window's position, size, and state.
/// Has no WPF or Win32 dependencies — safe to test without a UI thread.
/// </summary>
public sealed record WindowPlacement(
    double Left,
    double Top,
    double Width,
    double Height,
    int State,   // 0 = Normal, 1 = Minimized, 2 = Maximized
    bool WasOpen)
{
    public const int StateNormal = 0;
    public const int StateMinimized = 1;
    public const int StateMaximized = 2;

    /// <summary>
    /// Clamps Left/Top so the window title-bar stays within <paramref name="screenRect"/>.
    /// Width/Height are preserved; State and WasOpen are unchanged.
    /// <paramref name="screenRect"/> is (left, top, right, bottom).
    /// </summary>
    public WindowPlacement ClampToScreen(double screenLeft, double screenTop, double screenRight, double screenBottom)
    {
        const double minVisible = 80; // minimum pixels that must remain on-screen

        var clampedLeft = Math.Max(screenLeft, Math.Min(Left, screenRight - minVisible));
        var clampedTop  = Math.Max(screenTop,  Math.Min(Top,  screenBottom - minVisible));

        return this with { Left = clampedLeft, Top = clampedTop };
    }

    /// <summary>Serializes to a compact JSON string for storage.</summary>
    public string Serialize()
    {
        return JsonSerializer.Serialize(new
        {
            left    = Left,
            top     = Top,
            width   = Width,
            height  = Height,
            state   = State,
            wasOpen = WasOpen
        });
    }

    /// <summary>
    /// Parses the JSON produced by <see cref="Serialize"/>.
    /// Returns null if <paramref name="json"/> is null/empty or cannot be parsed.
    /// </summary>
    public static WindowPlacement? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty("left",    out var left)    ||
                !root.TryGetProperty("top",     out var top)     ||
                !root.TryGetProperty("width",   out var width)   ||
                !root.TryGetProperty("height",  out var height)  ||
                !root.TryGetProperty("state",   out var state)   ||
                !root.TryGetProperty("wasOpen", out var wasOpen))
            {
                return null;
            }

            return new WindowPlacement(
                left.GetDouble(),
                top.GetDouble(),
                width.GetDouble(),
                height.GetDouble(),
                state.GetInt32(),
                wasOpen.GetBoolean());
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Validates that Width/Height are within reasonable minimums.
    /// </summary>
    public bool IsReasonable(double minWidth = 100, double minHeight = 60) =>
        Width >= minWidth && Height >= minHeight;
}
