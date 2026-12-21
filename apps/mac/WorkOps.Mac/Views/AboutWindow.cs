using Avalonia.Controls;
using Avalonia.Layout;

namespace WorkOps.Mac.Views;

public sealed class AboutWindow : GlassWindow
{
    public AboutWindow()
    {
        Title = "About " + App.ProductName; Width = 380; Height = 240; CanResize = false;
        var version = typeof(AboutWindow).Assembly.GetName().Version?.ToString(3) ?? "";
        Content = Frame(App.ProductName, "Your everyday workspace · version " + version,
            Ui.Text("Links, notes, to-dos and hot folders, one click away from the menu bar.", 13, Ui.Muted),
            new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Button("Close", Close, true) } });
    }
}
