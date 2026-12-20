using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

public class WidgetPlacementTests
{
    [Theory]
    [InlineData(20, 30, 20, 30)]
    [InlineData(-50, -60, 0, 0)]
    [InlineData(990, 790, 800, 700)]
    [InlineData(500, 790, 500, 700)]
    [InlineData(990, 500, 800, 500)]
    [InlineData(double.NaN, double.PositiveInfinity, 0, 0)]
    [InlineData(double.NegativeInfinity, 20, 0, 20)]
    public void Clamp_SingleMonitor_ContainsWholeWidget(double x, double y, double expectedX, double expectedY)
        => Assert.Equal(new WidgetPosition(expectedX, expectedY),
            WidgetPlacement.Clamp(x, y, 200, 100, [new(0, 0, 1000, 800)]));

    [Fact]
    public void Clamp_NoScreens_PreservesPosition()
        => Assert.Equal(new WidgetPosition(-123, 45), WidgetPlacement.Clamp(-123, 45, 200, 100, []));

    [Theory]
    [InlineData(-1500, -500, -1500, -500)]
    [InlineData(-3000, -1500, -1920, -1080)]
    [InlineData(-100, -50, -200, -100)]
    public void Clamp_NegativeMonitor_UsesRealWorkingArea(double x, double y, double expectedX, double expectedY)
        => Assert.Equal(new WidgetPosition(expectedX, expectedY),
            WidgetPlacement.Clamp(x, y, 200, 100, [new(-1920, -1080, 1920, 1080)]));

    [Fact]
    public void Clamp_OversizedWidget_KeepsTopLeftAccessible()
        => Assert.Equal(new WidgetPosition(-500, 200),
            WidgetPlacement.Clamp(20, 900, 1000, 900, [new(-500, 200, 400, 300)]));

    [Theory]
    [InlineData(1200, 100, 1400, 400)]
    [InlineData(1050, 100, 800, 100)]
    [InlineData(2000, 1400, 2000, 1100)]
    public void Clamp_MonitorGaps_SelectsNearestActualMonitor(double x, double y, double expectedX, double expectedY)
        => Assert.Equal(new WidgetPosition(expectedX, expectedY),
            WidgetPlacement.Clamp(x, y, 200, 100, [new(0, 0, 1000, 800), new(1400, 400, 1000, 800)]));

    [Fact]
    public void Clamp_Tie_PrefersFirstMonitor()
        => Assert.Equal(new WidgetPosition(800, 0),
            WidgetPlacement.Clamp(1100, 0, 200, 100, [new(0, 0, 1000, 800), new(1400, 0, 1000, 800)]));

    [Fact]
    public void Clamp_NearestFirst_DoesNotReplaceWithFurtherMonitor()
        => Assert.Equal(new WidgetPosition(50, 50),
            WidgetPlacement.Clamp(50, 50, 200, 100, [new(0, 0, 1000, 800), new(-2000, 0, 1000, 800)]));
}
