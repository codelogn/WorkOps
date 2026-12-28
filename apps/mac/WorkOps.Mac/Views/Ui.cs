using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace WorkOps.Mac.Views;

/// <summary>Stroke icon outlines (24×24 grid, Lucide-style) so icons render without system symbol fonts.</summary>
public static class Icons
{
    public const string Link = "M10 13 a5 5 0 0 0 7.54 0.54 l3 -3 a5 5 0 0 0 -7.07 -7.07 l-1.72 1.71 M14 11 a5 5 0 0 0 -7.54 -0.54 l-3 3 a5 5 0 0 0 7.07 7.07 l1.71 -1.71";
    public const string Todo = "M9 11 l3 3 L22 4 M21 12 v7 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 V5 a2 2 0 0 1 2 -2 h11";
    public const string Bell = "M6 8 a6 6 0 0 1 12 0 c0 7 3 9 3 9 H3 s3 -2 3 -9 M10.3 21 a1.94 1.94 0 0 0 3.4 0";
    public const string Note = "M14 2 H6 a2 2 0 0 0 -2 2 v16 a2 2 0 0 0 2 2 h12 a2 2 0 0 0 2 -2 V8 Z M14 2 v6 h6 M16 13 H8 M16 17 H8";
    public const string Cloud = "M17.5 19 H9 a7 7 0 1 1 6.71 -9 h1.79 a4.5 4.5 0 1 1 0 9 Z";
    public const string Clock = "M2 12 a10 10 0 1 0 20 0 a10 10 0 1 0 -20 0 M12 6 v6 l4 2";
    public const string Settings = "M4 21 v-7 M4 10 V3 M12 21 v-9 M12 8 V3 M20 21 v-5 M20 12 V3 M1 14 h6 M9 8 h6 M17 16 h6";
    public const string Plus = "M12 5 v14 M5 12 h14";
    public const string Search = "M3 11 a8 8 0 1 0 16 0 a8 8 0 1 0 -16 0 M21 21 l-4.35 -4.35";
    public const string Folder = "M22 19 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V5 a2 2 0 0 1 2 -2 h5 l2 3 h9 a2 2 0 0 1 2 2 Z";
    public const string External = "M15 3 h6 v6 M10 14 L21 3 M18 13 v6 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 V8 a2 2 0 0 1 2 -2 h6";
    public const string Refresh = "M21 12 a9 9 0 1 1 -2.64 -6.36 L21 8 M21 3 v5 h-5";
    public const string Up = "M19 12 H5 M12 19 l-7 -7 l7 -7";
    public const string Open = "M5 12 h14 M12 5 l7 7 l-7 7";
    public const string Edit = "M12 20 h9 M16.5 3.5 a2.12 2.12 0 0 1 3 3 L7 19 l-4 1 l1 -4 Z";
    public const string Star = "M12 2 l3.09 6.26 L22 9.27 l-5 4.87 l1.18 6.88 L12 17.77 l-6.18 3.25 L7 14.14 L2 9.27 l6.91 -1.01 Z";
    public const string Timer = "M10 2 h4 M12 14 l3 -3 M4 14 a8 8 0 1 0 16 0 a8 8 0 1 0 -16 0";
    public const string Tag = "M12.59 2.59 A2 2 0 0 0 11.17 2 H4 a2 2 0 0 0 -2 2 v7.17 a2 2 0 0 0 0.59 1.42 l8.7 8.7 a2.43 2.43 0 0 0 3.42 0 l6.58 -6.58 a2.43 2.43 0 0 0 0 -3.42 Z M7.5 7.5 h0.01";
    public const string Transfer = "M17 3 l4 4 l-4 4 M3 7 h18 M7 21 l-4 -4 l4 -4 M21 17 H3";
    public const string Chat = "M21 15 a2 2 0 0 1 -2 2 H7 l-4 4 V5 a2 2 0 0 1 2 -2 h14 a2 2 0 0 1 2 2 Z";
    public const string Share = "M4 12 v7 a2 2 0 0 0 2 2 h12 a2 2 0 0 0 2 -2 v-7 M16 6 l-4 -4 l-4 4 M12 2 v13";
    public const string Trash = "M3 6 h18 M8 6 V4 a2 2 0 0 1 2 -2 h4 a2 2 0 0 1 2 2 v2 M19 6 l-1 14 a2 2 0 0 1 -2 2 H8 a2 2 0 0 1 -2 -2 L5 6";
}

public static class Ui
{
    public static readonly IBrush Muted = Brush.Parse("#A9AFBC");
    public static readonly IBrush Accent = Brush.Parse("#0A84FF");
    public static TextBlock Text(string text, double size = 14, IBrush? color = null) =>
        new() { Text = text, FontSize = size, Foreground = color ?? Brushes.White,
            TextWrapping = TextWrapping.Wrap };
    /// <summary>Text styled by a central class (title, brand, section, rowTitle, error).</summary>
    public static TextBlock Styled(string text, string cssClass, IBrush? color = null)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (color != null) block.Foreground = color;
        block.Classes.Add(cssClass);
        return block;
    }
    public static StackPanel Stack(params Control[] controls)
    {
        var panel = new StackPanel { Spacing = 12 };
        foreach (var control in controls) panel.Children.Add(control);
        return panel;
    }
    public static TextBox Input(string hint, string? value = null) => new()
    {
        Watermark = hint, Text = value ?? "", HorizontalAlignment = HorizontalAlignment.Stretch
    };
    public static TextBox Search(string hint)
    {
        var box = Input(hint);
        box.Classes.Add("search");
        var icon = Icon(Icons.Search, 15, Brush.Parse("#8A909C"));
        icon.Margin = new Thickness(12, 0, 2, 0);
        box.InnerLeftContent = icon;
        return box;
    }
    /// <summary>A stroked 24×24 outline icon. Without a colour it follows its button's foreground.</summary>
    public static Control Icon(string data, double size = 16, IBrush? stroke = null)
    {
        var path = new Path { Data = Geometry.Parse(data) };
        path.Classes.Add("icon");
        if (stroke != null) path.Stroke = stroke;
        else path[!Shape.StrokeProperty] = new Binding("Foreground")
            { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(ContentPresenter) } };
        return new Viewbox
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = 24, Height = 24, Children = { path } }
        };
    }
    public static Button Button(string label, Action action, bool primary = false)
    {
        var button = new Button { Content = label };
        if (primary) button.Classes.Add("accent");
        button.Click += (_, _) => action();
        return button;
    }
    /// <summary>Button with a leading outline icon; classes: accent, danger, ghost, nav.</summary>
    public static Button IconButton(string icon, string label, Action action, params string[] classes)
    {
        var button = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = classes.Contains("nav") ? 10 : 7,
                Children = { Icon(icon, classes.Contains("nav") ? 16 : 14), new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } }
            }
        };
        ToolTip.SetTip(button, label);
        foreach (var c in classes) button.Classes.Add(c);
        button.Click += (_, _) => action();
        return button;
    }
    public static Control Field(string label, Control input) => Stack(Text(label, 13, Muted), input);
    public static Border Rule() => new() { Height = 1, Background = Brush.Parse("#2A2E36"), Margin = new Thickness(0, 6) };
}

public class GlassWindow : Window
{
    public TextBlock Status { get; } = Ui.Styled("", "status");
    public GlassWindow()
    {
        FontSize = 14;
        FontFamily = new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter");
        Foreground = Brushes.White;
        Background = Brush.Parse("#F22B2D30");
        // Plain transparency, like Windows' AllowsTransparency windows: what is behind shows through unblurred.
        // (Acrylic made low opacity look frosted instead of see-through.) Solid fallback if unsupported.
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        TransparencyBackgroundFallback = Brush.Parse("#2B2D30");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MinWidth = 340;
        MinHeight = 220;
    }
    /// <summary>Desktop widgets fade only their background (text stays solid), as on Windows.</summary>
    protected virtual bool IsWidget => false;
    public virtual void ApplyAppearance(MacPreferences preferences)
    {
        var (background, opacity) = MacAppearance.StyleFor(preferences.Opacity, preferences.BackgroundColor, IsWidget);
        Background = new SolidColorBrush(background);
        Opacity = opacity;
        var solid = MacAppearance.ParseColor(preferences.BackgroundColor);
        TransparencyBackgroundFallback = new SolidColorBrush(Color.FromRgb(solid.R, solid.G, solid.B));
    }
    /// <summary>Live preview: applies one appearance to every open WorkOps window.</summary>
    public static int ApplyAppearanceTo(IEnumerable<Window> windows, MacPreferences preferences)
    {
        var count = 0;
        foreach (var window in windows.OfType<GlassWindow>().ToList()) { window.ApplyAppearance(preferences); count++; }
        return count;
    }
    public async Task Run(Func<Task> action)
    {
        try { Status.Text = ""; Status.Classes.Remove("error"); await action(); }
        catch (Exception ex) { Status.Text = ex.Message; Status.Classes.Add("error"); }
    }
    protected Control Frame(string title, string subtitle, Control content, Control? footer = null)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(24) };
        var header = Ui.Stack(Ui.Styled(title, "title"), Ui.Text(subtitle, 13, Ui.Muted));
        header.Spacing = 6;
        header.Margin = new Thickness(0, 0, 0, 24);
        grid.Children.Add(header);
        Grid.SetRow(content, 1);
        grid.Children.Add(content);
        var bottom = Ui.Stack(Status, footer ?? new Border());
        bottom.Margin = new Thickness(0, 16, 0, 0);
        Grid.SetRow(bottom, 2);
        grid.Children.Add(bottom);
        return grid;
    }
}
