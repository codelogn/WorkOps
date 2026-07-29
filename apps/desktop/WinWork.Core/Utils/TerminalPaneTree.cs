namespace WinWork.Core.Utils;

public enum SplitOrientation { Vertical, Horizontal }   // Vertical = side by side

/// <summary>A node in a terminal split-pane layout: either a single pane, or a split of two.</summary>
public abstract record PaneNode;

/// <summary>A single terminal pane, identified by an opaque id the UI assigns.</summary>
public sealed record PaneLeaf(string PaneId) : PaneNode;

/// <summary>Two panes divided by a draggable splitter. <see cref="Ratio"/> is First's share.</summary>
public sealed record PaneSplit(SplitOrientation Orientation, PaneNode First, PaneNode Second, double Ratio) : PaneNode;

/// <summary>
/// Pure operations on a split-pane tree (iTerm2 Cmd+D style). The tree is immutable — every
/// operation returns a new root — which is what makes rebuilding the UI wholesale on each change
/// both simple and safe: the UI diffs the old and new leaf sets rather than mutating in place.
/// </summary>
public static class TerminalPaneTree
{
    public const double MinRatio = 0.05, MaxRatio = 0.95;

    public static PaneNode CreateSingle(string paneId) => new PaneLeaf(paneId);

    /// <summary>Splits the leaf identified by <paramref name="targetPaneId"/> in two.</summary>
    public static PaneNode Split(PaneNode root, string targetPaneId, string newPaneId, SplitOrientation orientation, double ratio = 0.5)
    {
        double clamped = Math.Clamp(ratio, MinRatio, MaxRatio);
        return Rewrite(root, node =>
            node is PaneLeaf leaf && leaf.PaneId == targetPaneId
                ? new PaneSplit(orientation, leaf, new PaneLeaf(newPaneId), clamped)
                : null);
    }

    /// <summary>
    /// Removes the pane identified by <paramref name="paneId"/>, promoting its sibling in place.
    /// Returns null once the last pane is closed — the caller closes the whole tab at that point.
    /// </summary>
    public static PaneNode? Close(PaneNode root, string paneId)
    {
        if (root is PaneLeaf only)
            return only.PaneId == paneId ? null : root;

        return CloseRecursive(root, paneId);
    }

    private static PaneNode? CloseRecursive(PaneNode node, string paneId)
    {
        switch (node)
        {
            case PaneLeaf leaf:
                return leaf.PaneId == paneId ? null : leaf;

            case PaneSplit split:
                var first = CloseRecursive(split.First, paneId);
                var second = CloseRecursive(split.Second, paneId);

                if (first == null) return second;
                if (second == null) return first;
                if (ReferenceEquals(first, split.First) && ReferenceEquals(second, split.Second))
                    return split;
                return split with { First = first, Second = second };

            default:
                return node;
        }
    }

    /// <summary>Every pane id in the tree, in visual (first-to-last) order.</summary>
    public static IReadOnlyList<string> Leaves(PaneNode root)
    {
        var result = new List<string>();
        Collect(root, result);
        return result;
    }

    private static void Collect(PaneNode node, List<string> into)
    {
        switch (node)
        {
            case PaneLeaf leaf: into.Add(leaf.PaneId); break;
            case PaneSplit split: Collect(split.First, into); Collect(split.Second, into); break;
        }
    }

    /// <summary>The pane after <paramref name="currentId"/> in visual order, wrapping at the end.</summary>
    public static string? NextLeaf(PaneNode root, string currentId)
    {
        var leaves = new List<string>(Leaves(root));
        if (leaves.Count == 0) return null;
        int index = leaves.IndexOf(currentId);
        return leaves[index < 0 ? 0 : (index + 1) % leaves.Count];
    }

    /// <summary>The pane before <paramref name="currentId"/> in visual order, wrapping at the start.</summary>
    public static string? PreviousLeaf(PaneNode root, string currentId)
    {
        var leaves = new List<string>(Leaves(root));
        if (leaves.Count == 0) return null;
        int index = leaves.IndexOf(currentId);
        return leaves[index < 0 ? leaves.Count - 1 : (index - 1 + leaves.Count) % leaves.Count];
    }

    /// <summary>
    /// Updates one split's ratio (a splitter drag). <paramref name="target"/> must be a node
    /// reference obtained from <paramref name="root"/> — identity, not structural equality, is
    /// what locates it, since two splits can otherwise never be structurally equal (leaf ids are
    /// unique throughout a tree).
    /// </summary>
    public static PaneNode SetRatio(PaneNode root, PaneSplit target, double ratio)
    {
        double clamped = Math.Clamp(ratio, MinRatio, MaxRatio);
        return Rewrite(root, node => ReferenceEquals(node, target) ? target with { Ratio = clamped } : null);
    }

    /// <summary>Replaces the first node for which <paramref name="replacer"/> returns non-null.</summary>
    private static PaneNode Rewrite(PaneNode node, Func<PaneNode, PaneNode?> replacer)
    {
        var replacement = replacer(node);
        if (replacement != null) return replacement;

        if (node is PaneSplit split)
        {
            var first = Rewrite(split.First, replacer);
            var second = Rewrite(split.Second, replacer);
            if (ReferenceEquals(first, split.First) && ReferenceEquals(second, split.Second))
                return split;
            return split with { First = first, Second = second };
        }

        return node;
    }
}
