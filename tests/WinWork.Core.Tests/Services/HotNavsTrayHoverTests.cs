using System.Drawing;
using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

public class HotNavsTrayHoverTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0);

    private static bool CanOpen(
        bool enabled = true, bool busy = false, int dwellMs = 350,
        int lastMoveMs = 0, int closedMs = 300) =>
        HotNavsTrayService.ShouldOpenOnHover(enabled, busy,
            Now.AddMilliseconds(-dwellMs), Now.AddMilliseconds(-lastMoveMs),
            Now.AddMilliseconds(-closedMs), Now);

    [Theory]
    [InlineData(349, false)]
    [InlineData(350, true)]
    [InlineData(400, true)]
    public void ShouldOpenOnHover_DwellBoundary_RequiresFullDwell(int dwellMs, bool expected)
    {
        Assert.Equal(expected, CanOpen(dwellMs: dwellMs));
    }

    [Fact]
    public void ShouldOpenOnHover_Disabled_DoesNotOpen() =>
        Assert.False(CanOpen(enabled: false));

    [Fact]
    public void ShouldOpenOnHover_MenuOpenOrOpening_DoesNotOpen() =>
        Assert.False(CanOpen(busy: true));

    [Fact]
    public void ShouldOpenOnHover_NoVisit_DoesNotOpen() =>
        Assert.False(HotNavsTrayService.ShouldOpenOnHover(
            true, false, null, Now, Now.AddSeconds(-1), Now));

    [Theory]
    [InlineData(249, true)]
    [InlineData(250, false)]
    [InlineData(500, false)]
    public void ShouldOpenOnHover_MoveGapBoundary_EndsVisit(int lastMoveMs, bool expected) =>
        Assert.Equal(expected, CanOpen(lastMoveMs: lastMoveMs));

    [Theory]
    [InlineData(299, false)]
    [InlineData(300, true)]
    public void ShouldOpenOnHover_RecentlyClosed_RespectsClickReopenGuard(int closedMs, bool expected) =>
        Assert.Equal(expected, CanOpen(closedMs: closedMs));

    [Fact]
    public void ShouldOpenOnHover_RepeatedMoves_UseOriginalVisitStart()
    {
        // A recent MouseMove refreshes presence, not the original 350ms dwell.
        Assert.True(CanOpen(dwellMs: 400, lastMoveMs: 20));
    }

    [Fact]
    public void ShouldOpenOnHover_ReturnAfterLeave_RequiresNewDwell()
    {
        Assert.False(HotNavsTrayService.IsTrayHoverRecent(Now.AddSeconds(-1),
            Now.AddMilliseconds(-250), Now));
        Assert.False(CanOpen(dwellMs: 0));
    }

    [Fact]
    public void IsTrayHoverRecent_NoVisit_IsFalse() =>
        Assert.False(HotNavsTrayService.IsTrayHoverRecent(null, Now, Now));

    [Fact]
    public void ShouldCloseOnLeave_PointerReturns_StaysOpen() =>
        Assert.False(HotNavsTrayService.ShouldCloseOnLeave(true, Now.AddSeconds(-1), Now));

    [Fact]
    public void ShouldCloseOnLeave_NoOutsideTime_StaysOpen() =>
        Assert.False(HotNavsTrayService.ShouldCloseOnLeave(false, null, Now));

    [Theory]
    [InlineData(0, false)]
    [InlineData(499, false)]
    [InlineData(500, true)]
    [InlineData(501, true)]
    public void ShouldCloseOnLeave_GraceBoundary_ClosesAfterDelay(int outsideMs, bool expected) =>
        Assert.Equal(expected, HotNavsTrayService.ShouldCloseOnLeave(
            false, Now.AddMilliseconds(-outsideMs), Now));

    [Theory]
    [InlineData(10, 10, true)]    // main menu
    [InlineData(110, 10, true)]   // first submenu, outside main menu
    [InlineData(210, 10, true)]   // nested submenu
    [InlineData(300, 10, false)]  // right edge is outside
    [InlineData(10, 100, false)]  // bottom edge is outside
    [InlineData(-1, 10, false)]
    public void IsPointerInsideMenus_MainOrNestedSubmenu_KeepsMenuOpen(int x, int y, bool expected)
    {
        Rectangle[] visibleBounds =
        [
            new(0, 0, 100, 100),
            new(100, 0, 100, 100),
            new(200, 0, 100, 100)
        ];
        Assert.Equal(expected, HotNavsTrayService.IsPointerInsideMenus(new Point(x, y), visibleBounds));
    }

    [Fact]
    public void IsPointerInsideMenus_NoVisibleMenus_IsFalse() =>
        Assert.False(HotNavsTrayService.IsPointerInsideMenus(Point.Empty, []));

    [Fact]
    public void IsPointerInsideMenus_SecondaryMonitorNegativeCoordinates_IsInside() =>
        Assert.True(HotNavsTrayService.IsPointerInsideMenus(
            new Point(-500, -100), [new Rectangle(-600, -200, 200, 200)]));
}
