using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalScrollMathTests
{
    // ── ClampViewTop ───────────────────────────────────────────────────────

    [Fact]
    public void ClampViewTop_WithinRange_ReturnsUnchanged()
    {
        Assert.Equal(50, TerminalScrollMath.ClampViewTop(50, 100));
    }

    [Fact]
    public void ClampViewTop_Negative_ClampsToZero()
    {
        // GetPageSpans throws on a negative starting row, so this floor is load-bearing.
        Assert.Equal(0, TerminalScrollMath.ClampViewTop(-5, 100));
    }

    [Fact]
    public void ClampViewTop_PastLiveTop_ClampsToLiveTop()
    {
        Assert.Equal(100, TerminalScrollMath.ClampViewTop(250, 100));
    }

    [Fact]
    public void ClampViewTop_NegativeLiveTop_ClampsToZero()
    {
        Assert.Equal(0, TerminalScrollMath.ClampViewTop(10, -3));
    }

    // ── IsAtBottom ─────────────────────────────────────────────────────────

    [Fact]
    public void IsAtBottom_AtLiveTop_ReturnsTrue()
    {
        Assert.True(TerminalScrollMath.IsAtBottom(100, 100));
    }

    [Fact]
    public void IsAtBottom_ScrolledBack_ReturnsFalse()
    {
        Assert.False(TerminalScrollMath.IsAtBottom(40, 100));
    }

    [Fact]
    public void IsAtBottom_PastLiveTop_ReturnsTrue()
    {
        // A stale view top beyond the live bottom still counts as following.
        Assert.True(TerminalScrollMath.IsAtBottom(500, 100));
    }

    // ── ApplyWheel ─────────────────────────────────────────────────────────

    [Fact]
    public void ApplyWheel_PositiveDelta_ScrollsBackIntoHistory()
    {
        // WPF: positive delta = wheel away from user = scroll up = lower view top.
        Assert.Equal(47, TerminalScrollMath.ApplyWheel(50, 120, 3, 100));
    }

    [Fact]
    public void ApplyWheel_NegativeDelta_ScrollsTowardLive()
    {
        Assert.Equal(53, TerminalScrollMath.ApplyWheel(50, -120, 3, 100));
    }

    [Fact]
    public void ApplyWheel_MultipleNotches_MultipliesMovement()
    {
        Assert.Equal(44, TerminalScrollMath.ApplyWheel(50, 240, 3, 100));
    }

    [Fact]
    public void ApplyWheel_SubDetentDelta_StillMovesOneNotch()
    {
        // Precision touchpads emit deltas under 120; those must not be swallowed.
        Assert.Equal(47, TerminalScrollMath.ApplyWheel(50, 30, 3, 100));
        Assert.Equal(53, TerminalScrollMath.ApplyWheel(50, -30, 3, 100));
    }

    [Fact]
    public void ApplyWheel_ZeroDelta_DoesNotMove()
    {
        Assert.Equal(50, TerminalScrollMath.ApplyWheel(50, 0, 3, 100));
    }

    [Fact]
    public void ApplyWheel_ScrollingUpPastTop_ClampsToZero()
    {
        Assert.Equal(0, TerminalScrollMath.ApplyWheel(2, 1200, 3, 100));
    }

    [Fact]
    public void ApplyWheel_ScrollingDownPastLive_ClampsToLiveTop()
    {
        Assert.Equal(100, TerminalScrollMath.ApplyWheel(98, -1200, 3, 100));
    }

    [Fact]
    public void ApplyWheel_ZeroLinesPerNotch_TreatedAsOne()
    {
        Assert.Equal(49, TerminalScrollMath.ApplyWheel(50, 120, 0, 100));
    }

    // ── ScrollIntoView ─────────────────────────────────────────────────────

    [Fact]
    public void ScrollIntoView_TargetAlreadyVisible_DoesNotMove()
    {
        // View shows rows 50-69; target 60 sits comfortably inside the margin.
        Assert.Equal(50, TerminalScrollMath.ScrollIntoView(50, 60, 20, 100));
    }

    [Fact]
    public void ScrollIntoView_TargetAboveViewport_ScrollsUpWithMargin()
    {
        Assert.Equal(28, TerminalScrollMath.ScrollIntoView(50, 30, 20, 100, margin: 2));
    }

    [Fact]
    public void ScrollIntoView_TargetBelowViewport_ScrollsDownWithMargin()
    {
        // Target 80 with a 20-row page and margin 2 → top = 80 - 20 + 1 + 2.
        Assert.Equal(63, TerminalScrollMath.ScrollIntoView(50, 80, 20, 100, margin: 2));
    }

    [Fact]
    public void ScrollIntoView_TargetJustInsideTopMargin_ScrollsToGiveContext()
    {
        // Target 51 is visible but flush against the top; margin should pull the view up.
        Assert.Equal(49, TerminalScrollMath.ScrollIntoView(50, 51, 20, 100, margin: 2));
    }

    [Fact]
    public void ScrollIntoView_ShortPage_CentersInsteadOfHonoringMargin()
    {
        // A 4-row page cannot honour a 2-row margin on both sides, so centre instead.
        Assert.Equal(58, TerminalScrollMath.ScrollIntoView(50, 60, 4, 100, margin: 2));
    }

    [Fact]
    public void ScrollIntoView_TargetNearBufferStart_ClampsToZero()
    {
        Assert.Equal(0, TerminalScrollMath.ScrollIntoView(50, 1, 20, 100, margin: 2));
    }

    [Fact]
    public void ScrollIntoView_ZeroMargin_ScrollsExactlyToTarget()
    {
        Assert.Equal(30, TerminalScrollMath.ScrollIntoView(50, 30, 20, 100, margin: 0));
    }

    [Fact]
    public void ScrollIntoView_NegativeMargin_TreatedAsZero()
    {
        Assert.Equal(30, TerminalScrollMath.ScrollIntoView(50, 30, 20, 100, margin: -5));
    }

    [Fact]
    public void ScrollIntoView_ZeroVisibleRows_TreatedAsOne()
    {
        Assert.Equal(30, TerminalScrollMath.ScrollIntoView(50, 30, 0, 100, margin: 0));
    }

    // ── ApplyPage ──────────────────────────────────────────────────────────

    [Fact]
    public void ApplyPage_PageUp_MovesBackOneScreen()
    {
        Assert.Equal(30, TerminalScrollMath.ApplyPage(50, -1, 20, 100));
    }

    [Fact]
    public void ApplyPage_PageDown_MovesForwardOneScreen()
    {
        Assert.Equal(70, TerminalScrollMath.ApplyPage(50, 1, 20, 100));
    }

    [Fact]
    public void ApplyPage_PastBounds_Clamps()
    {
        Assert.Equal(0, TerminalScrollMath.ApplyPage(5, -10, 20, 100));
        Assert.Equal(100, TerminalScrollMath.ApplyPage(95, 10, 20, 100));
    }

    [Fact]
    public void ApplyPage_ZeroVisibleRows_TreatedAsOne()
    {
        Assert.Equal(49, TerminalScrollMath.ApplyPage(50, -1, 0, 100));
    }
}
