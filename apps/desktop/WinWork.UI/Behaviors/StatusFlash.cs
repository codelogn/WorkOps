using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinWork.UI.Behaviors;

/// <summary>
/// Attached behavior that plays a brief fade + color-flash animation on a
/// TextBlock whenever its watched status text changes to a save notification
/// (e.g. "Saved 12:00:00", "Auto-saved \"Task\" at 12:00:00"), giving the user
/// visible confirmation that an autosave just happened.
/// </summary>
public static class StatusFlash
{
    public static readonly DependencyProperty WatchProperty =
        DependencyProperty.RegisterAttached(
            "Watch", typeof(string), typeof(StatusFlash), new PropertyMetadata(null, OnWatchChanged));

    public static void SetWatch(TextBlock element, string? value) => element.SetValue(WatchProperty, value);
    public static string? GetWatch(TextBlock element) => (string?)element.GetValue(WatchProperty);

    // Caches the TextBlock's true resting color so repeated flashes always
    // animate back to it, even while a previous ColorAnimation is still running.
    private static readonly DependencyProperty BaseColorProperty =
        DependencyProperty.RegisterAttached("BaseColor", typeof(Color), typeof(StatusFlash));

    private static void OnWatchChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb) return;
        if (e.NewValue is not string text || string.IsNullOrEmpty(text)) return;
        if (Equals(e.OldValue, e.NewValue)) return;

        // Animating Opacity/Color needs a local, non-frozen brush.
        if (tb.Foreground is not SolidColorBrush { IsFrozen: false } brush)
        {
            var initialColor = tb.Foreground is SolidColorBrush existing ? existing.Color : Colors.White;
            brush = new SolidColorBrush(initialColor);
            tb.Foreground = brush;
            tb.SetValue(BaseColorProperty, initialColor);
        }

        var baseColor = (Color)tb.GetValue(BaseColorProperty);

        var opacityAnim = new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(350))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        tb.BeginAnimation(UIElement.OpacityProperty, opacityAnim);

        var isSaveEvent = text.StartsWith("Saved", StringComparison.OrdinalIgnoreCase)
                       || text.StartsWith("Auto-saved", StringComparison.OrdinalIgnoreCase);
        if (isSaveEvent)
        {
            var flashColor = (Color)ColorConverter.ConvertFromString("#FF28A745")!; // SuccessColor
            var colorAnim = new ColorAnimation(flashColor, baseColor, TimeSpan.FromMilliseconds(700))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            brush.BeginAnimation(SolidColorBrush.ColorProperty, colorAnim);
        }
    }
}
