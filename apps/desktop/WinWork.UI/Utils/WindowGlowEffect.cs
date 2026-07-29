using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using WinWork.Core.Services;
using WinWork.Core.Utils;

namespace WinWork.UI.Utils;

/// <summary>
/// Optional decorative animated lighting on a window's outer MainBorder. Supports
/// several styles selected in Settings:
///   • "Breathing Glow"   — a slow single-color pulse of the border stroke + soft shadow bloom.
///   • "Rotating Rainbow" — a multi-stop gradient stroke that continuously rotates around the border.
///   • "Rainbow Glow"     — the rotating-rainbow stroke plus a soft outer bloom whose color
///                          cycles through the spectrum in sync with the rotation.
///
/// The border-stroke animation is the primary signal — it renders inside the window's own
/// bounds, so unlike an outward shadow it is never clipped (several windows set
/// ClipToBounds="True" on this same border, which per WPF also clips any Effect applied to it)
/// and is never lost off-screen on a maximized window. The DropShadowEffect bloom is a
/// secondary bonus that only shows where there's room outside the window.
///
/// Applied through <see cref="ApplyAsync"/>, called from
/// <see cref="WindowStylingHelper.ApplyConsistentStylingAsync"/> for every window — so this
/// single class is the one place the effect is enabled, disabled, or refreshed app-wide.
/// </summary>
public static class WindowGlowEffect
{
    // ── Single-color breathing (Breathing Glow) ─────────────────────────────
    private const byte BorderAlphaLow = 70;    // ~27%
    private const byte BorderAlphaHigh = 235;  // ~92%
    private const byte IdleBorderAlpha = 100;  // ~39%
    private const double EnabledBorderThickness = 2.0;
    private const double BreathingBlurLow = 16;
    private const double BreathingBlurHigh = 34;
    private const double BreathingEffectOpacityLow = 0.40;
    private const double BreathingEffectOpacityHigh = 0.80;
    private const double IdleBlur = 10;
    private const double IdleEffectOpacity = 0.22;
    private static readonly Duration BreathingHalfCycle = new(TimeSpan.FromSeconds(2.2));
    private static readonly Duration DimTransition = new(TimeSpan.FromMilliseconds(350));

    // ── Rotating rainbow (Rotating Rainbow / Rainbow Glow) ──────────────────
    private const double RainbowBorderThickness = 2.5;
    private static readonly Duration RainbowRotationCycle = new(TimeSpan.FromSeconds(6));
    private static readonly Duration HueCycle = new(TimeSpan.FromSeconds(6));
    private const double RainbowGlowBlur = 34;
    private const double RainbowGlowOpacity = 0.85;
    private const double RainbowGlowIdleOpacity = 0.30;

    private const string DefaultColorHex = "#0A84FF";

    // ── Attached to the window's MainBorder ─────────────────────────────────
    private static readonly DependencyProperty AppliedStyleProperty =
        DependencyProperty.RegisterAttached("GlowAppliedStyle", typeof(string), typeof(WindowGlowEffect));
    private static readonly DependencyProperty AppliedColorProperty =
        DependencyProperty.RegisterAttached("GlowAppliedColor", typeof(string), typeof(WindowGlowEffect));
    private static readonly DependencyProperty OriginalEffectProperty =
        DependencyProperty.RegisterAttached("GlowOriginalEffect", typeof(Effect), typeof(WindowGlowEffect));
    private static readonly DependencyProperty OriginalBorderBrushProperty =
        DependencyProperty.RegisterAttached("GlowOriginalBorderBrush", typeof(Brush), typeof(WindowGlowEffect));
    private static readonly DependencyProperty OriginalBorderThicknessProperty =
        DependencyProperty.RegisterAttached("GlowOriginalBorderThickness", typeof(Thickness), typeof(WindowGlowEffect));
    private static readonly DependencyProperty ActiveStoryboardProperty =
        DependencyProperty.RegisterAttached("GlowActiveStoryboard", typeof(Storyboard), typeof(WindowGlowEffect));
    private static readonly DependencyProperty IdleStoryboardProperty =
        DependencyProperty.RegisterAttached("GlowIdleStoryboard", typeof(Storyboard), typeof(WindowGlowEffect));

    // ── Attached to the Window itself ───────────────────────────────────────
    private static readonly DependencyProperty HooksAttachedProperty =
        DependencyProperty.RegisterAttached("GlowHooksAttached", typeof(bool), typeof(WindowGlowEffect), new PropertyMetadata(false));
    private static readonly DependencyProperty DimOnUnfocusProperty =
        DependencyProperty.RegisterAttached("GlowDimOnUnfocus", typeof(bool), typeof(WindowGlowEffect), new PropertyMetadata(true));
    private static readonly DependencyProperty TargetBorderProperty =
        DependencyProperty.RegisterAttached("GlowTargetBorder", typeof(Border), typeof(WindowGlowEffect));

    /// <summary>
    /// Enables, disables, or refreshes the glow on one window based on current settings.
    /// Safe to call repeatedly (every styling pass / settings refresh) — it only rebuilds
    /// the animation when the style or color actually changed.
    /// </summary>
    public static async Task ApplyAsync(Window window, ISettingsService? settingsService)
    {
        if (window == null || settingsService == null) return;

        try
        {
            var border = FindMainBorder(window);
            if (border == null) return;

            string style;
            string colorHex;
            bool dimOnUnfocus;
            string targetsCsv;
            try
            {
                style = await settingsService.GetAnimatedLightingEffectStyleAsync();
                colorHex = await settingsService.GetAnimatedLightingEffectColorAsync();
                dimOnUnfocus = await settingsService.GetAnimatedLightingEffectDimOnUnfocusAsync();
                targetsCsv = await settingsService.GetAnimatedLightingEffectTargetsAsync();
            }
            catch
            {
                return;
            }

            window.SetValue(DimOnUnfocusProperty, dimOnUnfocus);

            // Only apply to windows the user has selected as targets.
            var targetKey = WindowGlowTargets.GetKeyForWindow(window);
            var isTargeted = targetKey != null && LightingTargets.Contains(targetsCsv, targetKey);

            if (!isTargeted || string.IsNullOrWhiteSpace(style) || string.Equals(style, "Off", StringComparison.OrdinalIgnoreCase))
                Disable(window, border);
            else
                Enable(window, border, style, colorHex);
        }
        catch { }
    }

    private static Border? FindMainBorder(Window window)
    {
        if (window.Content is Border directBorder && directBorder.Name == "MainBorder")
            return directBorder;
        if (window.Content is DependencyObject root)
            return WindowStylingHelper.FindChildByName<Border>(root, "MainBorder");
        return null;
    }

    private static void Enable(Window window, Border border, string style, string colorHex)
    {
        var appliedStyle = (string?)border.GetValue(AppliedStyleProperty);
        var appliedColor = (string?)border.GetValue(AppliedColorProperty);

        if (string.Equals(appliedStyle, style, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(appliedColor, colorHex, StringComparison.OrdinalIgnoreCase))
        {
            // Style/color unchanged; the focus-dim setting may have changed — resync.
            SyncFocusState(window, border);
            return;
        }

        // Capture the border's untouched appearance once, before the first application.
        if (appliedStyle == null)
        {
            border.SetValue(OriginalEffectProperty, border.Effect);
            border.SetValue(OriginalBorderBrushProperty, border.BorderBrush);
            border.SetValue(OriginalBorderThicknessProperty, border.BorderThickness);
        }

        StopStoryboard(border, border.GetValue(ActiveStoryboardProperty) as Storyboard);
        StopStoryboard(border, border.GetValue(IdleStoryboardProperty) as Storyboard);

        var baseColor = ParseColor(colorHex);
        Storyboard active;
        Storyboard idle;

        if (string.Equals(style, "Breathing Glow", StringComparison.OrdinalIgnoreCase))
        {
            SetupBreathing(border, baseColor, out active, out idle);
        }
        else // "Rotating Rainbow" or "Rainbow Glow"
        {
            var withGlow = string.Equals(style, "Rainbow Glow", StringComparison.OrdinalIgnoreCase);
            SetupRainbow(border, withGlow, out active, out idle);
        }

        border.SetValue(ActiveStoryboardProperty, active);
        border.SetValue(IdleStoryboardProperty, idle);
        border.SetValue(AppliedStyleProperty, style);
        border.SetValue(AppliedColorProperty, colorHex);

        AttachHooks(window, border);
        SyncFocusState(window, border);
    }

    private static void Disable(Window window, Border border)
    {
        if (border.GetValue(AppliedStyleProperty) is not string)
            return;

        StopStoryboard(border, border.GetValue(ActiveStoryboardProperty) as Storyboard);
        StopStoryboard(border, border.GetValue(IdleStoryboardProperty) as Storyboard);

        border.Effect = border.GetValue(OriginalEffectProperty) as Effect;
        border.BorderBrush = border.GetValue(OriginalBorderBrushProperty) as Brush;
        if (border.GetValue(OriginalBorderThicknessProperty) is Thickness originalThickness)
            border.BorderThickness = originalThickness;

        border.ClearValue(ActiveStoryboardProperty);
        border.ClearValue(IdleStoryboardProperty);
        border.ClearValue(AppliedStyleProperty);
        border.ClearValue(AppliedColorProperty);
        border.ClearValue(OriginalEffectProperty);
        border.ClearValue(OriginalBorderBrushProperty);
        border.ClearValue(OriginalBorderThicknessProperty);

        DetachHooks(window);
    }

    // ── Breathing Glow setup ────────────────────────────────────────────────
    private static void SetupBreathing(Border border, Color baseColor, out Storyboard active, out Storyboard idle)
    {
        border.Effect = new DropShadowEffect
        {
            Color = baseColor,
            ShadowDepth = 0,
            BlurRadius = IdleBlur,
            Opacity = IdleEffectOpacity,
            RenderingBias = RenderingBias.Performance
        };
        border.BorderBrush = new SolidColorBrush(WithAlpha(baseColor, IdleBorderAlpha));
        border.BorderThickness = new Thickness(EnabledBorderThickness);

        active = new Storyboard();
        AddColorAnim(active, WithAlpha(baseColor, BorderAlphaLow), WithAlpha(baseColor, BorderAlphaHigh),
            BreathingHalfCycle, BorderStrokePath, autoReverse: true, forever: true);
        AddDoubleAnim(active, BreathingBlurLow, BreathingBlurHigh, BreathingHalfCycle, EffectBlurPath, autoReverse: true, forever: true);
        AddDoubleAnim(active, BreathingEffectOpacityLow, BreathingEffectOpacityHigh, BreathingHalfCycle, EffectOpacityPath, autoReverse: true, forever: true);

        idle = new Storyboard();
        AddColorTo(idle, WithAlpha(baseColor, IdleBorderAlpha), DimTransition, BorderStrokePath);
        AddDoubleTo(idle, IdleBlur, DimTransition, EffectBlurPath);
        AddDoubleTo(idle, IdleEffectOpacity, DimTransition, EffectOpacityPath);
    }

    // ── Rotating Rainbow / Rainbow Glow setup ───────────────────────────────
    private static void SetupRainbow(Border border, bool withGlow, out Storyboard active, out Storyboard idle)
    {
        var brush = BuildRainbowBrush();
        border.BorderBrush = brush;
        border.BorderThickness = new Thickness(RainbowBorderThickness);

        border.Effect = withGlow
            ? new DropShadowEffect
            {
                Color = HueToColor(0),
                ShadowDepth = 0,
                BlurRadius = RainbowGlowBlur,
                Opacity = RainbowGlowIdleOpacity,
                RenderingBias = RenderingBias.Performance
            }
            : null;

        // Rotate the gradient's coordinate frame for the "conic sweep" illusion.
        var rotate = new RotateTransform(0, 0.5, 0.5);
        brush.RelativeTransform = rotate;

        active = new Storyboard();
        var spin = new DoubleAnimation(0, 360, RainbowRotationCycle) { RepeatBehavior = RepeatBehavior.Forever };
        Storyboard.SetTarget(spin, border);
        Storyboard.SetTargetProperty(spin, RainbowRotatePath);
        active.Children.Add(spin);

        if (withGlow)
        {
            // Cycle the outer bloom color through the spectrum in sync with the spin.
            var hue = new ColorAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
            for (int i = 0; i <= 6; i++)
            {
                var t = KeyTime.FromPercent(i / 6.0);
                hue.KeyFrames.Add(new LinearColorKeyFrame(HueToColor(i * 60.0 % 360.0), t));
            }
            Storyboard.SetTargetProperty(hue, EffectColorPath);
            active.Children.Add(hue);
            Storyboard.SetTarget(hue, border);
        }

        // Idle: keep the rainbow border (still spinning is fine and cheap) but calm the bloom.
        idle = new Storyboard();
        var idleSpin = new DoubleAnimation(0, 360, RainbowRotationCycle) { RepeatBehavior = RepeatBehavior.Forever };
        Storyboard.SetTarget(idleSpin, border);
        Storyboard.SetTargetProperty(idleSpin, RainbowRotatePath);
        idle.Children.Add(idleSpin);
        if (withGlow)
            AddDoubleTo(idle, RainbowGlowIdleOpacity, DimTransition, EffectOpacityPath);
    }

    private static LinearGradientBrush BuildRainbowBrush()
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        for (int i = 0; i <= 6; i++)
            brush.GradientStops.Add(new GradientStop(HueToColor(i * 60.0 % 360.0), i / 6.0));
        return brush;
    }

    private static void SyncFocusState(Window window, Border border)
    {
        var dimOnUnfocus = (bool)window.GetValue(DimOnUnfocusProperty);
        if (window.IsActive || !dimOnUnfocus)
            BeginActive(border);
        else
            BeginIdle(border);
    }

    private static void BeginActive(Border border)
    {
        if (border.GetValue(ActiveStoryboardProperty) is Storyboard sb)
            sb.Begin(border, true);
    }

    private static void BeginIdle(Border border)
    {
        if (border.GetValue(IdleStoryboardProperty) is Storyboard sb)
            sb.Begin(border, true);
    }

    private static void StopStoryboard(Border border, Storyboard? storyboard)
    {
        if (storyboard == null) return;
        try { storyboard.Stop(border); } catch { }
    }

    // ── Animation builders ──────────────────────────────────────────────────
    private static void AddColorAnim(Storyboard sb, Color from, Color to, Duration dur, PropertyPath path, bool autoReverse, bool forever)
    {
        var anim = new ColorAnimation(from, to, dur)
        {
            AutoReverse = autoReverse,
            RepeatBehavior = forever ? RepeatBehavior.Forever : new RepeatBehavior(1),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        Storyboard.SetTargetProperty(anim, path);
        sb.Children.Add(anim);
    }

    private static void AddDoubleAnim(Storyboard sb, double from, double to, Duration dur, PropertyPath path, bool autoReverse, bool forever)
    {
        var anim = new DoubleAnimation(from, to, dur)
        {
            AutoReverse = autoReverse,
            RepeatBehavior = forever ? RepeatBehavior.Forever : new RepeatBehavior(1),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        Storyboard.SetTargetProperty(anim, path);
        sb.Children.Add(anim);
    }

    private static void AddColorTo(Storyboard sb, Color to, Duration dur, PropertyPath path)
    {
        var anim = new ColorAnimation(to, dur) { FillBehavior = FillBehavior.HoldEnd };
        Storyboard.SetTargetProperty(anim, path);
        sb.Children.Add(anim);
    }

    private static void AddDoubleTo(Storyboard sb, double to, Duration dur, PropertyPath path)
    {
        var anim = new DoubleAnimation(to, dur) { FillBehavior = FillBehavior.HoldEnd };
        Storyboard.SetTargetProperty(anim, path);
        sb.Children.Add(anim);
    }

    // ── Target property paths ───────────────────────────────────────────────
    private static PropertyPath BorderStrokePath =>
        new("(0).(1)", Border.BorderBrushProperty, SolidColorBrush.ColorProperty);
    private static PropertyPath EffectBlurPath =>
        new("(0).(1)", UIElement.EffectProperty, DropShadowEffect.BlurRadiusProperty);
    private static PropertyPath EffectOpacityPath =>
        new("(0).(1)", UIElement.EffectProperty, DropShadowEffect.OpacityProperty);
    private static PropertyPath EffectColorPath =>
        new("(0).(1)", UIElement.EffectProperty, DropShadowEffect.ColorProperty);
    private static PropertyPath RainbowRotatePath =>
        new("(0).(1).(2)", Border.BorderBrushProperty, Brush.RelativeTransformProperty, RotateTransform.AngleProperty);

    // ── Color helpers ───────────────────────────────────────────────────────
    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private static Color ParseColor(string hex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex) && ColorConverter.ConvertFromString(hex) is Color color)
                return color;
        }
        catch { }
        return (Color)ColorConverter.ConvertFromString(DefaultColorHex)!;
    }

    // HSV → RGB with full saturation/value; hue in degrees [0,360).
    private static Color HueToColor(double hue)
    {
        double h = (hue % 360 + 360) % 360 / 60.0;
        double x = 1 - Math.Abs(h % 2 - 1);
        double r = 0, g = 0, b = 0;
        switch ((int)h)
        {
            case 0: r = 1; g = x; break;
            case 1: r = x; g = 1; break;
            case 2: g = 1; b = x; break;
            case 3: g = x; b = 1; break;
            case 4: r = x; b = 1; break;
            default: r = 1; b = x; break;
        }
        return Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
    }

    // ── Window focus hooks ──────────────────────────────────────────────────
    private static void AttachHooks(Window window, Border border)
    {
        window.SetValue(TargetBorderProperty, border);

        if ((bool)window.GetValue(HooksAttachedProperty))
            return;

        window.SetValue(HooksAttachedProperty, true);
        window.Activated += OnActivated;
        window.Deactivated += OnDeactivated;
        window.Closed += OnClosed;
    }

    private static void DetachHooks(Window window)
    {
        if (!(bool)window.GetValue(HooksAttachedProperty))
            return;

        window.Activated -= OnActivated;
        window.Deactivated -= OnDeactivated;
        window.Closed -= OnClosed;

        window.ClearValue(HooksAttachedProperty);
        window.ClearValue(TargetBorderProperty);
        window.ClearValue(DimOnUnfocusProperty);
    }

    private static void OnActivated(object? sender, EventArgs e)
    {
        if (sender is not Window window) return;
        if (window.GetValue(TargetBorderProperty) is not Border border) return;
        BeginActive(border);
    }

    private static void OnDeactivated(object? sender, EventArgs e)
    {
        if (sender is not Window window) return;
        if (!(bool)window.GetValue(DimOnUnfocusProperty)) return;
        if (window.GetValue(TargetBorderProperty) is not Border border) return;
        BeginIdle(border);
    }

    private static void OnClosed(object? sender, EventArgs e)
    {
        if (sender is not Window window) return;
        DetachHooks(window);
    }
}
