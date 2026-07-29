using System.Reflection;
using VtNetCore.VirtualTerminal;

namespace WinWork.UI.Controls;

/// <summary>
/// Detects whether a terminal is showing the alternate screen buffer (what vim, less and htop
/// switch to).
///
/// VtNetCore keeps that state private and seals the methods that toggle it, so there is no
/// supported way to ask. Reflection is the pragmatic option: the package is pinned to 1.0.30,
/// and a failed probe simply reports "normal buffer", which costs nothing worse than offering
/// scrollback in a screen that has none.
/// </summary>
internal static class TerminalBufferProbe
{
    private static readonly PropertyInfo? ActiveBufferProperty =
        typeof(VirtualTerminalController).GetProperty(
            "ActiveBuffer", BindingFlags.NonPublic | BindingFlags.Instance);

    public static bool IsAlternate(VirtualTerminalController? controller)
    {
        if (controller == null || ActiveBufferProperty == null)
            return false;

        try
        {
            return string.Equals(
                ActiveBufferProperty.GetValue(controller)?.ToString(),
                "Alternative",
                StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }
}
