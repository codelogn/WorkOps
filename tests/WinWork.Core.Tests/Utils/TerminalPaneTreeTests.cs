using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalPaneTreeTests
{
    // ── CreateSingle / Leaves ────────────────────────────────────────────────

    [Fact]
    public void CreateSingle_ProducesOneLeaf()
    {
        var root = TerminalPaneTree.CreateSingle("a");

        Assert.Equal(new[] { "a" }, TerminalPaneTree.Leaves(root));
    }

    // ── Split ──────────────────────────────────────────────────────────────

    [Fact]
    public void Split_SingleLeaf_ProducesTwoLeavesInVisualOrder()
    {
        var root = TerminalPaneTree.CreateSingle("a");

        var split = TerminalPaneTree.Split(root, "a", "b", SplitOrientation.Vertical);

        Assert.Equal(new[] { "a", "b" }, TerminalPaneTree.Leaves(split));
        var node = Assert.IsType<PaneSplit>(split);
        Assert.Equal(SplitOrientation.Vertical, node.Orientation);
        Assert.Equal(0.5, node.Ratio);
    }

    [Fact]
    public void Split_NestedLeaf_OnlyAffectsThatLeaf()
    {
        var root = TerminalPaneTree.CreateSingle("a");
        root = TerminalPaneTree.Split(root, "a", "b", SplitOrientation.Vertical);   // [a | b]

        // Split b further, into [a | [b | c]]
        var result = TerminalPaneTree.Split(root, "b", "c", SplitOrientation.Horizontal);

        Assert.Equal(new[] { "a", "b", "c" }, TerminalPaneTree.Leaves(result));
        var top = Assert.IsType<PaneSplit>(result);
        Assert.IsType<PaneLeaf>(top.First);   // "a" untouched
        var nested = Assert.IsType<PaneSplit>(top.Second);
        Assert.Equal(SplitOrientation.Horizontal, nested.Orientation);
    }

    [Fact]
    public void Split_CustomRatio_IsClampedWithinBounds()
    {
        var root = TerminalPaneTree.CreateSingle("a");

        var tooHigh = (PaneSplit)TerminalPaneTree.Split(root, "a", "b", SplitOrientation.Vertical, ratio: 5.0);
        var tooLow = (PaneSplit)TerminalPaneTree.Split(root, "a", "b", SplitOrientation.Vertical, ratio: -5.0);

        Assert.Equal(TerminalPaneTree.MaxRatio, tooHigh.Ratio);
        Assert.Equal(TerminalPaneTree.MinRatio, tooLow.Ratio);
    }

    [Fact]
    public void Split_UnknownTargetId_ReturnsTreeUnchanged()
    {
        var root = TerminalPaneTree.CreateSingle("a");

        var result = TerminalPaneTree.Split(root, "does-not-exist", "b", SplitOrientation.Vertical);

        Assert.Equal(new[] { "a" }, TerminalPaneTree.Leaves(result));
    }

    // ── Close ──────────────────────────────────────────────────────────────

    [Fact]
    public void Close_LastRemainingLeaf_ReturnsNull()
    {
        var root = TerminalPaneTree.CreateSingle("a");

        Assert.Null(TerminalPaneTree.Close(root, "a"));
    }

    [Fact]
    public void Close_OneOfTwoLeaves_PromotesSiblingToRoot()
    {
        var root = TerminalPaneTree.CreateSingle("a");
        root = TerminalPaneTree.Split(root, "a", "b", SplitOrientation.Vertical);

        var result = TerminalPaneTree.Close(root, "a");

        Assert.IsType<PaneLeaf>(result);
        Assert.Equal(new[] { "b" }, TerminalPaneTree.Leaves(result!));
    }

    [Fact]
    public void Close_NestedLeaf_OnlyRemovesThatLeaf()
    {
        // [a | [b | c]]
        var root = TerminalPaneTree.CreateSingle("a");
        root = TerminalPaneTree.Split(root, "a", "b", SplitOrientation.Vertical);
        root = TerminalPaneTree.Split(root, "b", "c", SplitOrientation.Horizontal);

        var result = TerminalPaneTree.Close(root, "b");

        // b's sibling (c) is promoted, giving [a | c]
        Assert.Equal(new[] { "a", "c" }, TerminalPaneTree.Leaves(result!));
    }

    [Fact]
    public void Close_UnknownId_LeavesTreeUnchanged()
    {
        var root = TerminalPaneTree.CreateSingle("a");
        root = TerminalPaneTree.Split(root, "a", "b", SplitOrientation.Vertical);

        var result = TerminalPaneTree.Close(root, "does-not-exist");

        Assert.Equal(new[] { "a", "b" }, TerminalPaneTree.Leaves(result!));
    }

    [Fact]
    public void Close_ThreePanes_ClosingEachInTurnEndsAtNull()
    {
        var root = TerminalPaneTree.CreateSingle("a");
        root = TerminalPaneTree.Split(root, "a", "b", SplitOrientation.Vertical);
        root = TerminalPaneTree.Split(root, "b", "c", SplitOrientation.Horizontal);

        var afterA = TerminalPaneTree.Close(root, "a");
        Assert.Equal(new[] { "b", "c" }, TerminalPaneTree.Leaves(afterA!));

        var afterB = TerminalPaneTree.Close(afterA!, "b");
        Assert.Equal(new[] { "c" }, TerminalPaneTree.Leaves(afterB!));

        var afterC = TerminalPaneTree.Close(afterB!, "c");
        Assert.Null(afterC);
    }

    // ── Leaves ordering ────────────────────────────────────────────────────

    [Fact]
    public void Leaves_DeeplyNestedTree_ReturnsDepthFirstVisualOrder()
    {
        // [[a | b] | [c | d]]
        var left = new PaneSplit(SplitOrientation.Vertical, new PaneLeaf("a"), new PaneLeaf("b"), 0.5);
        var right = new PaneSplit(SplitOrientation.Vertical, new PaneLeaf("c"), new PaneLeaf("d"), 0.5);
        var root = new PaneSplit(SplitOrientation.Horizontal, left, right, 0.5);

        Assert.Equal(new[] { "a", "b", "c", "d" }, TerminalPaneTree.Leaves(root));
    }

    // ── Next / Previous ─────────────────────────────────────────────────────

    [Fact]
    public void NextLeaf_MiddlePane_ReturnsFollowing()
    {
        var root = new PaneSplit(SplitOrientation.Vertical, new PaneLeaf("a"),
            new PaneSplit(SplitOrientation.Vertical, new PaneLeaf("b"), new PaneLeaf("c"), 0.5), 0.5);

        Assert.Equal("c", TerminalPaneTree.NextLeaf(root, "b"));
    }

    [Fact]
    public void NextLeaf_LastPane_WrapsToFirst()
    {
        var root = TerminalPaneTree.Split(TerminalPaneTree.CreateSingle("a"), "a", "b", SplitOrientation.Vertical);

        Assert.Equal("a", TerminalPaneTree.NextLeaf(root, "b"));
    }

    [Fact]
    public void PreviousLeaf_FirstPane_WrapsToLast()
    {
        var root = TerminalPaneTree.Split(TerminalPaneTree.CreateSingle("a"), "a", "b", SplitOrientation.Vertical);

        Assert.Equal("b", TerminalPaneTree.PreviousLeaf(root, "a"));
    }

    [Fact]
    public void PreviousLeaf_MiddlePane_ReturnsPreceding()
    {
        var root = new PaneSplit(SplitOrientation.Vertical, new PaneLeaf("a"),
            new PaneSplit(SplitOrientation.Vertical, new PaneLeaf("b"), new PaneLeaf("c"), 0.5), 0.5);

        Assert.Equal("b", TerminalPaneTree.PreviousLeaf(root, "c"));
    }

    [Fact]
    public void NextPreviousLeaf_SinglePane_ReturnsItself()
    {
        var root = TerminalPaneTree.CreateSingle("a");

        Assert.Equal("a", TerminalPaneTree.NextLeaf(root, "a"));
        Assert.Equal("a", TerminalPaneTree.PreviousLeaf(root, "a"));
    }

    [Fact]
    public void NextLeaf_UnknownCurrentId_ReturnsFirstLeaf()
    {
        var root = TerminalPaneTree.Split(TerminalPaneTree.CreateSingle("a"), "a", "b", SplitOrientation.Vertical);

        Assert.Equal("a", TerminalPaneTree.NextLeaf(root, "does-not-exist"));
    }

    // ── SetRatio ───────────────────────────────────────────────────────────

    [Fact]
    public void SetRatio_UpdatesTargetSplitOnly()
    {
        var root = (PaneSplit)TerminalPaneTree.Split(TerminalPaneTree.CreateSingle("a"), "a", "b", SplitOrientation.Vertical);

        var result = (PaneSplit)TerminalPaneTree.SetRatio(root, root, 0.75);

        Assert.Equal(0.75, result.Ratio);
        Assert.Equal(new[] { "a", "b" }, TerminalPaneTree.Leaves(result));
    }

    [Fact]
    public void SetRatio_ClampsOutOfRangeValues()
    {
        var root = (PaneSplit)TerminalPaneTree.Split(TerminalPaneTree.CreateSingle("a"), "a", "b", SplitOrientation.Vertical);

        var tooHigh = (PaneSplit)TerminalPaneTree.SetRatio(root, root, 2.0);
        var tooLow = (PaneSplit)TerminalPaneTree.SetRatio(root, root, -2.0);

        Assert.Equal(TerminalPaneTree.MaxRatio, tooHigh.Ratio);
        Assert.Equal(TerminalPaneTree.MinRatio, tooLow.Ratio);
    }

    [Fact]
    public void SetRatio_NestedTarget_OnlyThatSplitChanges()
    {
        var root = TerminalPaneTree.CreateSingle("a");
        root = TerminalPaneTree.Split(root, "a", "b", SplitOrientation.Vertical);
        var outer = (PaneSplit)root;
        root = TerminalPaneTree.Split(root, "b", "c", SplitOrientation.Horizontal);
        var inner = (PaneSplit)((PaneSplit)root).Second;

        var result = (PaneSplit)TerminalPaneTree.SetRatio(root, inner, 0.3);

        var resultInner = (PaneSplit)result.Second;
        Assert.Equal(0.3, resultInner.Ratio);
        Assert.Equal(outer.Ratio, result.Ratio);   // outer split untouched
    }
}
