namespace WinWork.Core.Services;

/// <summary>A monitor's visible working area, in the caller's coordinate system.</summary>
public readonly record struct WidgetArea(double Left, double Top, double Width, double Height);
public readonly record struct WidgetPosition(double Left, double Top);

public static class WidgetPlacement
{
    /// <summary>Keep the entire widget on the nearest working area (not the virtual desktop's
    /// bounding box, which may contain gaps). Oversized widgets anchor at that area's origin.
    /// All sizes/areas must be finite and nonnegative; callers must use consistent units.
    /// No screens leaves the requested position unchanged. Ties prefer the first screen.</summary>
    public static WidgetPosition Clamp(double left, double top, double width, double height,
        IEnumerable<WidgetArea> screens)
    {
        left = double.IsFinite(left) ? left : 0;
        top = double.IsFinite(top) ? top : 0;
        var best = new WidgetPosition(left, top);
        var nearest = double.PositiveInfinity;
        foreach (var screen in screens)
        {
            var x = Math.Clamp(left, screen.Left, screen.Left + Math.Max(0, screen.Width - width));
            var y = Math.Clamp(top, screen.Top, screen.Top + Math.Max(0, screen.Height - height));
            var distance = (x - left) * (x - left) + (y - top) * (y - top);
            if (distance < nearest)
            {
                nearest = distance;
                best = new WidgetPosition(x, y);
            }
        }
        return best;
    }
}
