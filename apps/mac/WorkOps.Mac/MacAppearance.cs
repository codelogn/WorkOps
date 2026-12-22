using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Media;
using WinWork.Core.Utils;

namespace WorkOps.Mac;

/// <summary>A named background colour offered as a one-click preset in Settings.</summary>
public sealed record AppearancePreset(string Name, string Color);

/// <summary>
/// Window colour and transparency rules shared by Settings and every open window. Values are the same
/// shared settings Windows uses: <c>BackgroundOpacity</c> (percent, 10–100) and <c>BackgroundColor</c>
/// (#RRGGBB or #AARRGGBB), so LAN sync and the Windows app read them unchanged.
/// </summary>
public static partial class MacAppearance
{
    public const int MinOpacity = 10;
    public const int MaxOpacity = 100;
    /// <summary>Shared SettingsService default opacity for Pro; Free builds start at 80%.</summary>
    public const int DefaultOpacity = 95;
    public const int FreeDefaultOpacity = 80;
    public const string DefaultColor = "#FF2B2D30";

    public static readonly IReadOnlyList<AppearancePreset> Presets =
    [
        new("Graphite", DefaultColor),
        new("Midnight", "#FF16181D"),
        new("Slate", "#FF2E3440"),
        new("Navy", "#FF1B2838"),
        new("Forest", "#FF1E3329"),
        new("Plum", "#FF332238"),
        new("Wine", "#FF3B1F27"),
        new("Black", "#FF000000"),
    ];

    [GeneratedRegex("^#?([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")]
    private static partial Regex HexPattern();

    /// <summary>Same rule as the shared SettingsService: 6 or 8 hex digits, optional '#'.</summary>
    public static bool IsValidColor(string? value) =>
        !string.IsNullOrWhiteSpace(value) && HexPattern().IsMatch(value.Trim());

    /// <summary>Trims, adds '#', upper-cases and expands #RRGGBB to opaque #FFRRGGBB (the form Windows' picker saves).</summary>
    public static bool TryNormalizeColor(string? value, out string normalized)
    {
        normalized = DefaultColor;
        if (!IsValidColor(value)) return false;
        var digits = value!.Trim().TrimStart('#').ToUpperInvariant();
        normalized = "#" + (digits.Length == 6 ? "FF" + digits : digits);
        return true;
    }

    public static Color ParseColor(string? value) =>
        TryNormalizeColor(value, out var hex)
            ? Color.FromUInt32(uint.Parse(hex[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            : Color.Parse(DefaultColor);

    public static string ToHex(Color color) => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>Rounds a slider value to a whole percent inside 10–100.</summary>
    public static int ClampOpacity(double value) =>
        double.IsNaN(value) ? DefaultOpacity : (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), MinOpacity, MaxOpacity);

    /// <summary>
    /// The window material brush: colour channels from the setting, alpha = opacity × the colour's own alpha.
    /// Only the background fades; text and controls stay fully opaque (unlike WPF Window.Opacity).
    /// </summary>
    public static Color BackgroundFor(int opacity, string? color)
    {
        var parsed = ParseColor(color);
        var alpha = ClampOpacity(opacity) / 100.0 * (parsed.A / 255.0);
        return Color.FromArgb((byte)Math.Round(alpha * 255), parsed.R, parsed.G, parsed.B);
    }

    /// <summary>
    /// The Windows app's rule for a window, so both look the same. Ordinary windows show the background colour
    /// as saved (its own alpha) and fade as a whole, text included, like WPF <c>Window.Opacity</c>. Desktop
    /// widgets (Quick Notes, Weather, Recent items) keep text solid and set only the background's alpha to the
    /// opacity. Either way the desktop shows through clearly, without the blur macOS adds by default.
    /// </summary>
    public static (Color Background, double WindowOpacity) StyleFor(int opacity, string? color, bool widget)
    {
        var parsed = ParseColor(color);
        var percent = ClampOpacity(opacity);
        return widget
            ? (Color.FromArgb((byte)(255 * percent / 100), parsed.R, parsed.G, parsed.B), 1.0) // Windows' integer maths.
            : (parsed, percent / 100.0);
    }

    /// <summary>Mirrors SettingsService's edition-specific BackgroundOpacity default.</summary>
    public static int DefaultOpacityFor(FeatureEdition edition) =>
        edition == FeatureEdition.Free ? FreeDefaultOpacity : DefaultOpacity;

    /// <summary>The default this build's shared SettingsService reports, used by "Reset to default".</summary>
    public static int CurrentDefaultOpacity => DefaultOpacityFor(FeatureGateResolver.DetermineCurrentEdition());

    public static string FormatOpacity(double value) => $"{ClampOpacity(value)}%";
}

/// <summary>
/// Persists the latest appearance value after a quiet period, like the Windows transparency slider
/// (400 ms debounce, then save; Flush saves immediately). Older pending values are dropped.
/// </summary>
public sealed class DebouncedAppearanceSaver : IAsyncDisposable
{
    private readonly Func<int, string, Task> _save;
    private readonly TimeSpan _delay;
    private readonly object _lock = new();
    private CancellationTokenSource? _pending;
    private (int Opacity, string Color)? _latest;
    private Task _last = Task.CompletedTask;
    public Exception? LastError { get; private set; }
    public event Action<Exception?>? Saved;

    public DebouncedAppearanceSaver(Func<int, string, Task> save, TimeSpan? delay = null)
    {
        _save = save;
        _delay = delay ?? TimeSpan.FromMilliseconds(400);
    }

    public void Schedule(int opacity, string color)
    {
        CancellationTokenSource cts;
        lock (_lock)
        {
            _pending?.Cancel();
            _pending = cts = new CancellationTokenSource();
            _latest = (opacity, color);
        }
        _last = RunAsync(cts.Token);
    }

    private async Task RunAsync(CancellationToken token)
    {
        try { await Task.Delay(_delay, token); }
        catch (OperationCanceledException) { return; }
        await SaveLatestAsync();
    }

    /// <summary>Saves the pending value now (window close, Save button).</summary>
    public async Task FlushAsync()
    {
        lock (_lock) { _pending?.Cancel(); }
        await SaveLatestAsync();
        try { await _last; } catch { }
    }

    private async Task SaveLatestAsync()
    {
        (int Opacity, string Color)? value;
        lock (_lock) { value = _latest; _latest = null; }
        if (value is not { } v) return;
        try { await _save(v.Opacity, v.Color); LastError = null; }
        catch (Exception ex) { LastError = ex; }
        Saved?.Invoke(LastError);
    }

    public async ValueTask DisposeAsync() => await FlushAsync();
}
