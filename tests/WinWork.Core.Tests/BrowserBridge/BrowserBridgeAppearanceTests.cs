using WinWork.Core.BrowserBridge;
using Xunit;

namespace WinWork.Core.Tests.BrowserBridge;

public class BrowserBridgeAppearanceTests
{
    [Theory]
    [InlineData("Dark", "dark")]
    [InlineData("Light", "light")]
    [InlineData(" light ", "light")]
    [InlineData("Auto", "auto")]
    [InlineData("System", "auto")]
    [InlineData("Neon", "dark")]
    [InlineData("", "dark")]
    [InlineData(null, "dark")]
    public void NormalizeTheme_MapsKnownValues(string? input, string expected) =>
        Assert.Equal(expected, BrowserBridgeAppearance.NormalizeTheme(input));

    [Theory]
    [InlineData("#FF2B2D30", 0x2B, 0x2D, 0x30)] // WPF #AARRGGBB (WorkOps default)
    [InlineData("#802B2D30", 0x2B, 0x2D, 0x30)] // alpha ignored
    [InlineData("#2b2d30", 0x2B, 0x2D, 0x30)]
    [InlineData("2B2D30", 0x2B, 0x2D, 0x30)]
    [InlineData("#abc", 0xAA, 0xBB, 0xCC)]
    [InlineData("  #FFFFFF  ", 0xFF, 0xFF, 0xFF)]
    public void TryParseColor_AcceptsHexForms(string input, int r, int g, int b)
    {
        Assert.True(BrowserBridgeAppearance.TryParseColor(input, out var rgb));
        Assert.Equal(((byte)r, (byte)g, (byte)b), rgb);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12345")]
    [InlineData("#GGHHII")]
    [InlineData("red")]
    [InlineData("#1234567")]
    public void TryParseColor_RejectsInvalid(string? input) =>
        Assert.False(BrowserBridgeAppearance.TryParseColor(input, out _));

    [Fact]
    public void ToHex_FormatsUppercaseRgb() =>
        Assert.Equal("#0A84FF", BrowserBridgeAppearance.ToHex((0x0A, 0x84, 0xFF)));

    [Fact]
    public void RelativeLuminance_BlackAndWhiteAreExtremes()
    {
        Assert.Equal(0, BrowserBridgeAppearance.RelativeLuminance((0, 0, 0)), 6);
        Assert.Equal(1, BrowserBridgeAppearance.RelativeLuminance((255, 255, 255)), 6);
    }

    [Theory]
    [InlineData(0x2B, 0x2D, 0x30, "dark")]   // WorkOps default charcoal → light text
    [InlineData(0x00, 0x00, 0x00, "dark")]
    [InlineData(0xF5, 0xF5, 0xF7, "light")]  // near-white → dark text
    [InlineData(0xFF, 0xD6, 0x0A, "light")]  // bright yellow → dark text
    [InlineData(0x00, 0x33, 0x99, "dark")]   // navy → light text
    [InlineData(0x80, 0x80, 0x80, "light")]  // mid grey: black contrasts better
    public void PaletteFor_PicksReadableText(int r, int g, int b, string expected) =>
        Assert.Equal(expected, BrowserBridgeAppearance.PaletteFor(((byte)r, (byte)g, (byte)b)));

    [Theory]
    [InlineData(-5, 10)]
    [InlineData(10, 10)]
    [InlineData(63, 63)]
    [InlineData(100, 100)]
    [InlineData(200, 100)]
    public void Build_ClampsOpacityIndependentlyOfColorAlpha(int input, int expected)
    {
        Assert.Equal(expected, BrowserBridgeAppearance.Build("Dark", "#802B2D30", input).Opacity);
        Assert.Equal(expected, BrowserBridgeAppearance.Build("Auto", null, input).Opacity);
    }

    [Fact]
    public void Build_WithColour_UsesColourAndDerivedPalette()
    {
        var a = BrowserBridgeAppearance.Build("Light", "#FF2B2D30");
        Assert.Equal(new BridgeAppearance("light", "#2B2D30", "dark"), a);
    }

    [Fact]
    public void Build_WithoutUsableColour_PaletteFollowsTheme()
    {
        Assert.Equal(new BridgeAppearance("light", null, "light"), BrowserBridgeAppearance.Build("Light", "not-a-colour"));
        Assert.Equal(new BridgeAppearance("auto", null, "auto"), BrowserBridgeAppearance.Build("Auto", null));
    }
}
