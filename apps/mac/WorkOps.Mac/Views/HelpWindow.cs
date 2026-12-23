using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace WorkOps.Mac.Views;

/// <summary>Shows one of the help topics shared with the Windows app, with a button for each topic.</summary>
public sealed class HelpWindow : GlassWindow
{
    private static readonly (string Id, string Label)[] Topics =
        [(HelpTopics.LanSync, "LAN sync"), (HelpTopics.RemoteSync, "Remote server")];
    private readonly StackPanel _body = new() { Spacing = 8, Margin = new Thickness(0, 0, 14, 0), Name = "HelpBody" };
    private readonly ScrollViewer _scroll;
    public string Topic { get; private set; } = "";

    public HelpWindow(string topic)
    {
        Title = "WorkOps Help"; Width = 720; Height = 760;
        _scroll = new ScrollViewer { Content = _body };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var (id, label) in Topics) buttons.Children.Add(Ui.Button(label, () => Show(id)));
        buttons.Children.Add(Ui.Button("Close", Close, true));
        Content = Frame("Help", "Leave this window open next to Settings while you follow the steps.", _scroll, buttons);
        Show(topic);
    }

    public void Show(string topic)
    {
        Topic = topic;
        _body.Children.Clear();
        foreach (var block in HelpTopics.Load(topic)) _body.Children.Add(Render(block));
        _scroll.Offset = default;
    }

    private Control Render(HelpBlock block)
    {
        // Links to other topics become buttons, because the text itself can be selected and copied.
        if (block.Runs is [{ Topic: { } link } only]) return Ui.Button(only.Text, () => Show(link));
        var (size, weight, top) = block.Kind switch
        {
            HelpBlockKind.Title => (20d, FontWeight.SemiBold, 0d),
            HelpBlockKind.Heading => (16d, FontWeight.SemiBold, 14d),
            _ => (14d, FontWeight.Normal, 0d)
        };
        var text = new SelectableTextBlock { FontSize = size, FontWeight = weight, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
        foreach (var run in block.Runs)
        {
            var inline = new Run(run.Text);
            if (run.Bold) inline.FontWeight = FontWeight.SemiBold;
            if (run.Code) { inline.FontFamily = new FontFamily("Menlo, Consolas, monospace"); inline.Foreground = Brushes.LightGreen; }
            text.Inlines!.Add(inline);
        }
        if (block.Kind is not (HelpBlockKind.Bullet or HelpBlockKind.Number))
        {
            text.Margin = new Thickness(0, top, 0, 0);
            return text;
        }
        var row = new Grid { ColumnDefinitions = new("26,*") };
        row.Children.Add(Ui.Text(block.Kind == HelpBlockKind.Number ? block.Number + "." : "•", 14, Ui.Muted));
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }
}
