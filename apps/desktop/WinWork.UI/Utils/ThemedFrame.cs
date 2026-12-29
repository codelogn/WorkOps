using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using WinWork.Core.Services;
using WinWork.UI.Controls;

namespace WinWork.UI.Utils;

/// <summary>
/// Gives a window built in code the look the XAML windows have: the shared title bar in a rounded frame, with the
/// background colour, opacity and lighting effect from Settings.
/// </summary>
public static class ThemedFrame
{
    /// <summary>Puts <paramref name="page"/> into <paramref name="window"/>. Call from the constructor: see-through can't be set once a window was shown.</summary>
    /// <param name="key">What the window's size and place are remembered under. Null for a dialog, which only closes.</param>
    public static void Apply(Window window, string title, UIElement page, string? key)
    {
        window.WindowStyle = WindowStyle.None; window.AllowsTransparency = true; window.Background = Brushes.Transparent; window.ResizeMode = key == null ? ResizeMode.NoResize : ResizeMode.CanResize;
        if (window.TryFindResource("SlimScrollBarStyle") is Style slim) window.Resources[typeof(ScrollBar)] = slim;

        void ToggleMaximize() => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        var bar = new CommonWindowChrome { Title = title, ShowMaximizeButton = key != null, ShowMinimizeButton = key != null };
        bar.MinimizeClick += (_, _) => window.WindowState = WindowState.Minimized; bar.MaximizeClick += (_, _) => ToggleMaximize(); bar.CloseClick += (_, _) => window.Close();
        bar.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { if (key != null) ToggleMaximize(); } else if (e.ButtonState == MouseButtonState.Pressed) window.DragMove(); };
        var all = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); all.Children.Add(bar); all.Children.Add(page);
        // The styling helper finds the frame by this name.
        window.Content = new Border { Name = "MainBorder", Background = Brush("#E6000000"), CornerRadius = new CornerRadius(8), BorderBrush = Brush("#33FFFFFF"), BorderThickness = new Thickness(1), ClipToBounds = true, Child = all };
        if (key != null) WindowTracking.Track(window, key);
        WindowStylingHelper.ApplyModernChrome(window);
        WindowStylingHelper.ApplyConsistentStyling(window, (Application.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService);
    }

    /// <summary>A brush from "#AARRGGBB", for colours that never change.</summary>
    public static Brush Brush(string hex) { var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); brush.Freeze(); return brush; }
}
