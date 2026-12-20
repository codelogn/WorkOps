using WinWork.Core.Interfaces;

namespace WorkOps.Mac.Platform;

public sealed record MacShortcut(HotkeyKey Key, ModifierKeys Modifiers)
{
    public static bool TryParse(string? text, out MacShortcut? shortcut)
    {
        shortcut = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts.Any(string.IsNullOrEmpty)) return false;
        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            var modifier = part.ToLowerInvariant() switch
            {
                "cmd" or "command" or "win" or "meta" => ModifierKeys.Windows,
                "ctrl" or "control" => ModifierKeys.Control,
                "alt" or "option" => ModifierKeys.Alt,
                "shift" => ModifierKeys.Shift,
                _ => ModifierKeys.None
            };
            if (modifier == ModifierKeys.None || modifiers.HasFlag(modifier)) return false;
            modifiers |= modifier;
        }
        var keyText = parts[^1];
        if (keyText.Length == 1 && char.IsAsciiDigit(keyText[0])) keyText = "D" + keyText;
        if (!Enum.TryParse<HotkeyKey>(keyText, true, out var key) ||
            !Enum.IsDefined(key) || !KeyCodes.ContainsKey(key) ||
            (modifiers & ~ModifierKeys.Shift) == ModifierKeys.None) return false;
        shortcut = new(key, modifiers);
        return true;
    }

    // Carbon physical ANSI key positions. Non-US layouts may show different glyphs.
    public static readonly IReadOnlyDictionary<HotkeyKey, uint> KeyCodes = new Dictionary<HotkeyKey, uint>
    {
        [HotkeyKey.A]=0, [HotkeyKey.S]=1, [HotkeyKey.D]=2, [HotkeyKey.F]=3,
        [HotkeyKey.H]=4, [HotkeyKey.G]=5, [HotkeyKey.Z]=6, [HotkeyKey.X]=7,
        [HotkeyKey.C]=8, [HotkeyKey.V]=9, [HotkeyKey.B]=11, [HotkeyKey.Q]=12,
        [HotkeyKey.W]=13, [HotkeyKey.E]=14, [HotkeyKey.R]=15, [HotkeyKey.Y]=16,
        [HotkeyKey.T]=17, [HotkeyKey.D1]=18, [HotkeyKey.D2]=19, [HotkeyKey.D3]=20,
        [HotkeyKey.D4]=21, [HotkeyKey.D6]=22, [HotkeyKey.D5]=23, [HotkeyKey.D9]=25,
        [HotkeyKey.D7]=26, [HotkeyKey.D8]=28, [HotkeyKey.D0]=29, [HotkeyKey.O]=31,
        [HotkeyKey.U]=32, [HotkeyKey.I]=34, [HotkeyKey.P]=35, [HotkeyKey.L]=37,
        [HotkeyKey.J]=38, [HotkeyKey.K]=40, [HotkeyKey.N]=45, [HotkeyKey.M]=46,
        [HotkeyKey.Space]=49, [HotkeyKey.F1]=122, [HotkeyKey.F2]=120,
        [HotkeyKey.F3]=99, [HotkeyKey.F4]=118, [HotkeyKey.F5]=96, [HotkeyKey.F6]=97,
        [HotkeyKey.F7]=98, [HotkeyKey.F8]=100, [HotkeyKey.F9]=101,
        [HotkeyKey.F10]=109, [HotkeyKey.F11]=103, [HotkeyKey.F12]=111
    };

    public static uint CarbonModifiers(ModifierKeys modifiers) =>
        (modifiers.HasFlag(ModifierKeys.Windows) ? 256u : 0) |
        (modifiers.HasFlag(ModifierKeys.Shift) ? 512u : 0) |
        (modifiers.HasFlag(ModifierKeys.Alt) ? 2048u : 0) |
        (modifiers.HasFlag(ModifierKeys.Control) ? 4096u : 0);
}
