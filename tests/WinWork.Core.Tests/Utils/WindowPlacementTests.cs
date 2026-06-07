using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class WindowPlacementTests
{
    private static WindowPlacement Make(
        double left = 100, double top = 100,
        double width = 800, double height = 600,
        int state = WindowPlacement.StateNormal,
        bool wasOpen = true) =>
        new(left, top, width, height, state, wasOpen);

    // --- Serialize / TryParse round-trip ---

    [Fact]
    public void Serialize_TryParse_RoundTrip()
    {
        var p = Make(left: 200, top: 150, width: 1024, height: 768, state: WindowPlacement.StateMaximized, wasOpen: true);
        var json = p.Serialize();
        var parsed = WindowPlacement.TryParse(json);

        Assert.NotNull(parsed);
        Assert.Equal(p.Left,    parsed!.Left);
        Assert.Equal(p.Top,     parsed.Top);
        Assert.Equal(p.Width,   parsed.Width);
        Assert.Equal(p.Height,  parsed.Height);
        Assert.Equal(p.State,   parsed.State);
        Assert.Equal(p.WasOpen, parsed.WasOpen);
    }

    [Fact]
    public void Serialize_ProducesValidJson()
    {
        var json = Make().Serialize();
        Assert.False(string.IsNullOrWhiteSpace(json));
        Assert.StartsWith("{", json);
    }

    // --- TryParse: invalid inputs ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("{}")]
    public void TryParse_InvalidInput_ReturnsNull(string? input)
    {
        Assert.Null(WindowPlacement.TryParse(input));
    }

    [Fact]
    public void TryParse_MissingField_ReturnsNull()
    {
        // Missing 'wasOpen'
        var json = """{"left":0,"top":0,"width":800,"height":600,"state":0}""";
        Assert.Null(WindowPlacement.TryParse(json));
    }

    // --- ClampToScreen ---

    [Fact]
    public void ClampToScreen_WindowFullyOnScreen_Unchanged()
    {
        var p = Make(left: 200, top: 100);
        var clamped = p.ClampToScreen(0, 0, 1920, 1080);
        Assert.Equal(200, clamped.Left);
        Assert.Equal(100, clamped.Top);
    }

    [Fact]
    public void ClampToScreen_WindowOffLeftEdge_ClampsToScreenLeft()
    {
        var p = Make(left: -500, top: 100);
        var clamped = p.ClampToScreen(0, 0, 1920, 1080);
        Assert.Equal(0, clamped.Left);
        Assert.Equal(100, clamped.Top);
    }

    [Fact]
    public void ClampToScreen_WindowOffTopEdge_ClampsToScreenTop()
    {
        var p = Make(left: 100, top: -300);
        var clamped = p.ClampToScreen(0, 0, 1920, 1080);
        Assert.Equal(100, clamped.Left);
        Assert.Equal(0, clamped.Top);
    }

    [Fact]
    public void ClampToScreen_WindowFarOffRight_ClampsToMinVisible()
    {
        // left = 1900 on a 1920-wide screen; minVisible = 80, so max left = 1920 - 80 = 1840
        var p = Make(left: 1900, top: 100);
        var clamped = p.ClampToScreen(0, 0, 1920, 1080);
        Assert.Equal(1920 - 80, clamped.Left);
    }

    [Fact]
    public void ClampToScreen_WindowFarOffBottom_ClampsToMinVisible()
    {
        var p = Make(left: 100, top: 1050);
        var clamped = p.ClampToScreen(0, 0, 1920, 1080);
        Assert.Equal(1080 - 80, clamped.Top);
    }

    [Fact]
    public void ClampToScreen_PreservesWidthHeightStateWasOpen()
    {
        var p = Make(left: -100, top: -100, width: 800, height: 600, state: WindowPlacement.StateMaximized, wasOpen: false);
        var clamped = p.ClampToScreen(0, 0, 1920, 1080);
        Assert.Equal(800, clamped.Width);
        Assert.Equal(600, clamped.Height);
        Assert.Equal(WindowPlacement.StateMaximized, clamped.State);
        Assert.False(clamped.WasOpen);
    }

    [Fact]
    public void ClampToScreen_NonZeroScreenOrigin_ClampsRelatively()
    {
        // Virtual screen starts at (100, 50) — multi-monitor scenario
        var p = Make(left: 50, top: 30);
        var clamped = p.ClampToScreen(100, 50, 2020, 1130);
        Assert.Equal(100, clamped.Left);
        Assert.Equal(50, clamped.Top);
    }

    // --- IsReasonable ---

    [Theory]
    [InlineData(800, 600, true)]
    [InlineData(100, 60, true)]
    [InlineData(99, 600, false)]
    [InlineData(800, 59, false)]
    [InlineData(0, 0, false)]
    public void IsReasonable_ReturnExpected(double w, double h, bool expected)
    {
        var p = Make(width: w, height: h);
        Assert.Equal(expected, p.IsReasonable());
    }

    // --- State constants ---

    [Fact]
    public void StateConstants_HaveExpectedValues()
    {
        Assert.Equal(0, WindowPlacement.StateNormal);
        Assert.Equal(1, WindowPlacement.StateMinimized);
        Assert.Equal(2, WindowPlacement.StateMaximized);
    }

    // --- Record equality ---

    [Fact]
    public void Record_WithExpression_CreatesNewInstance()
    {
        var original = Make(wasOpen: true);
        var updated  = original with { WasOpen = false };
        Assert.True(original.WasOpen);
        Assert.False(updated.WasOpen);
        // Same position
        Assert.Equal(original.Left, updated.Left);
    }
}
