using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace WorkOps.Mac.Views;

public static class Ui
{
    public static readonly IBrush Muted = Brush.Parse("#A9AFBC");
    public static TextBlock Text(string text, double size = 14, IBrush? color = null) =>
        new() { Text = text, FontSize = size, Foreground = color ?? Brushes.White,
            TextWrapping = TextWrapping.Wrap };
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
    public static Button Button(string label, Action action, bool primary = false)
    {
        var button = new Button { Content = label, Padding = new Thickness(14, 9) };
        if (primary) button.Classes.Add("accent");
        button.Click += (_, _) => action();
        return button;
    }
    public static Control Field(string label, Control input) => Stack(Text(label, 13, Muted), input);
    public static Border Rule() => new() { Height = 1, Background = Brush.Parse("#353941"), Margin = new Thickness(0, 6) };
}

public class GlassWindow : Window
{
    public TextBlock Status { get; } = Ui.Text("", 13, Ui.Muted);
    public GlassWindow()
    {
        FontSize = 14;
        FontFamily = new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter");
        Foreground = Brushes.White;
        Background = Brush.Parse("#F22B2D30");
        TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur,
            WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent];
        TransparencyBackgroundFallback = Brush.Parse("#2B2D30");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MinWidth = 340;
        MinHeight = 220;
    }
    public void ApplyAppearance(MacPreferences preferences)
    {
        if (!Color.TryParse(preferences.BackgroundColor, out var color)) color = Color.Parse("#2B2D30");
        Background = new SolidColorBrush(Color.FromArgb(
            (byte)Math.Round(Math.Clamp(preferences.Opacity, 10, 100) / 100.0 * 255), color.R, color.G, color.B));
        // Do not fade controls/text with Window.Opacity; only the material background.
    }
    public async Task Run(Func<Task> action)
    {
        try { Status.Text = ""; await action(); }
        catch (Exception ex) { Status.Text = ex.Message; }
    }
    protected Control Frame(string title, string subtitle, Control content, Control? footer = null)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(24) };
        var header = Ui.Stack(Ui.Text(title, 24), Ui.Text(subtitle, 13, Ui.Muted));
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
