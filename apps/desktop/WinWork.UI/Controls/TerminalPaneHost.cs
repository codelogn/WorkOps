using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using WinWork.Core.Utils;

namespace WinWork.UI.Controls;

/// <summary>
/// Renders a <see cref="PaneNode"/> split-pane tree into nested Grids with draggable
/// GridSplitters (iTerm2 Cmd+D style). The tree is immutable and rebuilt wholesale on every
/// change — there are only ever a handful of panes, so this is simpler and safer than surgical
/// mutation — but the pane visuals themselves come from the caller's own long-lived dictionary
/// and are always re-parented, never recreated: rebuilding a <c>TerminalPane</c> would kill its
/// live shell.
/// </summary>
public sealed class TerminalPaneHost : Grid
{
    private const double SplitterThickness = 6;
    private static readonly Brush SplitterBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));

    /// <summary>
    /// Fired once a splitter drag finishes, with the split whose ratio changed and its new,
    /// clamped ratio. The caller owns the tree model and decides whether/how to persist it —
    /// this class only knows how to lay panes out, not what they mean.
    /// </summary>
    public event Action<PaneSplit, double>? SplitRatioChanged;

    public void Render(PaneNode root, Func<string, FrameworkElement> resolvePaneVisual)
    {
        Children.Clear();
        Children.Add(Build(root, resolvePaneVisual));
    }

    private FrameworkElement Build(PaneNode node, Func<string, FrameworkElement> resolve)
    {
        if (node is PaneLeaf leaf)
        {
            var visual = resolve(leaf.PaneId);
            Detach(visual);
            return visual;
        }

        var split = (PaneSplit)node;
        var grid = new Grid();
        var splitter = new GridSplitter
        {
            Background = SplitterBrush,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };

        if (split.Orientation == SplitOrientation.Vertical)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(split.Ratio, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SplitterThickness) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - split.Ratio, GridUnitType.Star) });
            splitter.Width = SplitterThickness;
            splitter.ResizeDirection = GridResizeDirection.Columns;
            splitter.Cursor = Cursors.SizeWE;
        }
        else
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(split.Ratio, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(SplitterThickness) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - split.Ratio, GridUnitType.Star) });
            splitter.Height = SplitterThickness;
            splitter.ResizeDirection = GridResizeDirection.Rows;
            splitter.Cursor = Cursors.SizeNS;
        }

        var first = Build(split.First, resolve);
        var second = Build(split.Second, resolve);

        if (split.Orientation == SplitOrientation.Vertical)
        {
            SetColumn(first, 0);
            SetColumn(splitter, 1);
            SetColumn(second, 2);
        }
        else
        {
            SetRow(first, 0);
            SetRow(splitter, 1);
            SetRow(second, 2);
        }

        // GridSplitter does not expose a DragCompleted event of its own (only Thumb does, and
        // GridSplitter keeps its internal Thumb private) — LostMouseCapture fires at exactly the
        // same moment, when the drag's mouse capture is released.
        splitter.LostMouseCapture += (_, _) =>
        {
            double ratio = split.Orientation == SplitOrientation.Vertical
                ? ComputeRatio(grid.ColumnDefinitions[0].ActualWidth, grid.ColumnDefinitions[2].ActualWidth)
                : ComputeRatio(grid.RowDefinitions[0].ActualHeight, grid.RowDefinitions[2].ActualHeight);
            SplitRatioChanged?.Invoke(split, ratio);
        };

        grid.Children.Add(first);
        grid.Children.Add(splitter);
        grid.Children.Add(second);
        return grid;
    }

    private static double ComputeRatio(double firstSize, double secondSize)
    {
        double total = firstSize + secondSize;
        if (total <= 0) return 0.5;
        return Math.Clamp(firstSize / total, TerminalPaneTree.MinRatio, TerminalPaneTree.MaxRatio);
    }

    private static void Detach(FrameworkElement element)
    {
        if (element.Parent is Panel oldParent)
            oldParent.Children.Remove(element);
    }
}
