using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace WinWork.UI.Controls;

/// <summary>
/// A terminal plus its scrollbar.
///
/// <see cref="TerminalControl"/> deliberately owns no chrome, so this pairs it with a scrollbar
/// and keeps the two in sync. The scrollbar hides itself when there is nothing to scroll — and
/// on the alternate screen buffer (vim, less), which has no scrollback at all.
/// </summary>
public class TerminalPane : Grid
{
    private readonly ScrollBar _scrollBar;
    private bool _syncingFromTerminal;

    public TerminalControl Terminal { get; }

    public TerminalPane()
    {
        // Transparent, not a solid dark fill: TerminalControl always paints its own full-bounds
        // background (opaque or, per profile, translucent to show the window's Mica backdrop
        // through it), so anything opaque here would just hide that when opacity < 1.
        Background = Brushes.Transparent;

        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Terminal = new TerminalControl();
        SetColumn(Terminal, 0);
        Children.Add(Terminal);

        _scrollBar = new ScrollBar
        {
            Orientation = Orientation.Vertical,
            Width = 10,
            Minimum = 0,
            SmallChange = 1,
            Visibility = Visibility.Collapsed,
            Background = Brushes.Transparent,
        };
        SetColumn(_scrollBar, 1);
        Children.Add(_scrollBar);

        _scrollBar.Scroll += OnScrollBarScroll;
        Terminal.ViewChanged += (_, _) => SyncScrollBar();

        Loaded += (_, _) => SyncScrollBar();
    }

    private void OnScrollBarScroll(object sender, ScrollEventArgs e)
    {
        if (_syncingFromTerminal) return;
        Terminal.ViewTop = (int)Math.Round(_scrollBar.Value);
    }

    private void SyncScrollBar()
    {
        int liveTop = Terminal.LiveTop;
        bool scrollable = liveTop > 0 && !Terminal.IsAlternateScreen;

        _scrollBar.Visibility = scrollable ? Visibility.Visible : Visibility.Collapsed;
        if (!scrollable) return;

        _syncingFromTerminal = true;
        try
        {
            _scrollBar.Maximum = liveTop;
            _scrollBar.ViewportSize = Terminal.VisibleRows;
            _scrollBar.LargeChange = Terminal.VisibleRows;
            _scrollBar.Value = Terminal.ViewTop;
        }
        finally
        {
            _syncingFromTerminal = false;
        }
    }
}
