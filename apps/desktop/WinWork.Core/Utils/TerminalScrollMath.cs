namespace WinWork.Core.Utils;

/// <summary>
/// Pure viewport arithmetic for terminal scrollback.
///
/// The terminal renders a page starting at some buffer row ("view top"). That value is owned
/// by the UI, never by the VT controller — writing the controller's own TopRow relocates where
/// the shell draws and destroys history. All movement therefore goes through these helpers.
///
/// "Live top" is the view top that shows the newest output (the bottom of the buffer).
/// A view top equal to live top means the user is following live output.
/// </summary>
public static class TerminalScrollMath
{
    /// <summary>Constrains a view top to the valid range [0, liveTop].</summary>
    public static int ClampViewTop(int viewTop, int liveTop)
    {
        if (liveTop < 0) liveTop = 0;
        if (viewTop < 0) return 0;
        return viewTop > liveTop ? liveTop : viewTop;
    }

    /// <summary>True when the view is following live output.</summary>
    public static bool IsAtBottom(int viewTop, int liveTop) => ClampViewTop(viewTop, liveTop) >= ClampViewTop(liveTop, liveTop);

    /// <summary>
    /// Applies a mouse wheel notch. A positive <paramref name="wheelDelta"/> (wheel away from
    /// the user, WPF's convention) scrolls back into history, decreasing the view top.
    /// </summary>
    public static int ApplyWheel(int viewTop, int wheelDelta, int linesPerNotch, int liveTop)
    {
        if (linesPerNotch < 1) linesPerNotch = 1;

        // WPF reports 120 units per detent; sub-detent deltas from precision touchpads still
        // move at least one notch so slow scrolling never feels dead.
        int notches = wheelDelta / 120;
        if (notches == 0 && wheelDelta != 0)
            notches = wheelDelta > 0 ? 1 : -1;

        return ClampViewTop(viewTop - (notches * linesPerNotch), liveTop);
    }

    /// <summary>
    /// Scrolls the smallest amount that brings <paramref name="targetRow"/> into view, keeping
    /// <paramref name="margin"/> rows of context around it where the page is tall enough.
    /// </summary>
    public static int ScrollIntoView(int viewTop, int targetRow, int visibleRows, int liveTop, int margin = 2)
    {
        if (visibleRows < 1) visibleRows = 1;
        if (margin < 0) margin = 0;

        // On a page too short to honour the margin on both sides, centre the target instead.
        if (visibleRows <= margin * 2)
            return ClampViewTop(targetRow - (visibleRows / 2), liveTop);

        if (targetRow < viewTop + margin)
            return ClampViewTop(targetRow - margin, liveTop);

        if (targetRow > viewTop + visibleRows - 1 - margin)
            return ClampViewTop(targetRow - visibleRows + 1 + margin, liveTop);

        return ClampViewTop(viewTop, liveTop);
    }

    /// <summary>Scrolls one page, as Shift+PageUp / Shift+PageDown do.</summary>
    public static int ApplyPage(int viewTop, int pages, int visibleRows, int liveTop)
    {
        if (visibleRows < 1) visibleRows = 1;
        return ClampViewTop(viewTop + (pages * visibleRows), liveTop);
    }
}
