using WinWork.Core.Utils;
using WinWork.Models;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalAppearanceResolverTests
{
    [Fact]
    public void Resolve_NoConfigAnywhere_UsesBuiltInDefaults()
    {
        var resolved = TerminalAppearanceResolver.Resolve(null, null);

        var pro = TerminalColorSchemes.Default;
        Assert.Equal(pro.Background, resolved.Background);
        Assert.Equal(pro.Foreground, resolved.Foreground);
        Assert.Equal(TerminalAppearanceResolver.DefaultFontFamily, resolved.FontFamily);
        Assert.Equal(TerminalAppearanceResolver.DefaultFontSize, resolved.FontSize);
        Assert.Equal(TerminalAppearanceResolver.DefaultLineHeight, resolved.LineHeight);
        Assert.Equal(TerminalAppearanceResolver.DefaultOpacity, resolved.Opacity);
        Assert.Equal(TerminalCursorStyle.Block, resolved.CursorStyle);
        Assert.True(resolved.CursorBlink);
    }

    [Fact]
    public void Resolve_ProfileScheme_TakesPrecedenceOverWorkspaceDefault()
    {
        var profile = new TerminalAppearanceConfig { Scheme = "Dracula" };
        var workspace = new TerminalAppearanceConfig { Scheme = "Nord" };

        var resolved = TerminalAppearanceResolver.Resolve(profile, workspace);

        Assert.Equal(TerminalColorSchemes.TryGet("Dracula")!.Background, resolved.Background);
    }

    [Fact]
    public void Resolve_NoProfileScheme_FallsBackToWorkspaceScheme()
    {
        var workspace = new TerminalAppearanceConfig { Scheme = "Nord" };

        var resolved = TerminalAppearanceResolver.Resolve(null, workspace);

        Assert.Equal(TerminalColorSchemes.TryGet("Nord")!.Background, resolved.Background);
    }

    [Fact]
    public void Resolve_UnknownSchemeName_FallsBackToDefault()
    {
        var profile = new TerminalAppearanceConfig { Scheme = "Not A Real Scheme" };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal(TerminalColorSchemes.Default.Background, resolved.Background);
    }

    [Fact]
    public void Resolve_ProfileBackgroundOverride_WinsOverScheme()
    {
        var profile = new TerminalAppearanceConfig { Scheme = "Dracula", Background = "#123456" };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal("#123456", resolved.Background);
    }

    [Fact]
    public void Resolve_MalformedBackgroundHex_FallsBackToScheme()
    {
        var profile = new TerminalAppearanceConfig { Scheme = "Dracula", Background = "not-a-color" };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal(TerminalColorSchemes.TryGet("Dracula")!.Background, resolved.Background);
    }

    [Fact]
    public void Resolve_BackgroundOverride_FallsThroughToWorkspaceWhenProfileInvalid()
    {
        var profile = new TerminalAppearanceConfig { Background = "nope" };
        var workspace = new TerminalAppearanceConfig { Background = "#AABBCC" };

        var resolved = TerminalAppearanceResolver.Resolve(profile, workspace);

        Assert.Equal("#AABBCC", resolved.Background);
    }

    [Theory]
    [InlineData("#123456", true)]
    [InlineData("#12345678", true)]
    [InlineData("#ABCDEF", true)]
    [InlineData("123456", false)]
    [InlineData("#12345", false)]
    [InlineData("#1234567", false)]
    [InlineData("#GGGGGG", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidHex_ValidatesFormat(string? value, bool expected)
    {
        Assert.Equal(expected, TerminalAppearanceResolver.IsValidHex(value));
    }

    [Fact]
    public void Resolve_FontSizeBelowMinimum_Clamps()
    {
        var profile = new TerminalAppearanceConfig { FontSize = 2 };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal(TerminalAppearanceResolver.MinFontSize, resolved.FontSize);
    }

    [Fact]
    public void Resolve_FontSizeAboveMaximum_Clamps()
    {
        var profile = new TerminalAppearanceConfig { FontSize = 999 };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal(TerminalAppearanceResolver.MaxFontSize, resolved.FontSize);
    }

    [Fact]
    public void Resolve_OpacityBelowMinimum_Clamps()
    {
        var profile = new TerminalAppearanceConfig { Opacity = 0.0 };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal(TerminalAppearanceResolver.MinOpacity, resolved.Opacity);
    }

    [Fact]
    public void Resolve_OpacityAboveMaximum_Clamps()
    {
        var profile = new TerminalAppearanceConfig { Opacity = 5.0 };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal(TerminalAppearanceResolver.MaxOpacity, resolved.Opacity);
    }

    [Fact]
    public void Resolve_LineHeightOutOfRange_Clamps()
    {
        Assert.Equal(TerminalAppearanceResolver.MinLineHeight,
            TerminalAppearanceResolver.Resolve(new TerminalAppearanceConfig { LineHeight = 0.1 }, null).LineHeight);
        Assert.Equal(TerminalAppearanceResolver.MaxLineHeight,
            TerminalAppearanceResolver.Resolve(new TerminalAppearanceConfig { LineHeight = 10 }, null).LineHeight);
    }

    [Fact]
    public void Resolve_ProfileFontFamily_WinsOverWorkspace()
    {
        var profile = new TerminalAppearanceConfig { FontFamily = "Cascadia Code" };
        var workspace = new TerminalAppearanceConfig { FontFamily = "Fira Code" };

        var resolved = TerminalAppearanceResolver.Resolve(profile, workspace);

        Assert.Equal("Cascadia Code", resolved.FontFamily);
    }

    [Fact]
    public void Resolve_EmptyFontFamily_FallsBackToDefault()
    {
        var profile = new TerminalAppearanceConfig { FontFamily = "   " };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal(TerminalAppearanceResolver.DefaultFontFamily, resolved.FontFamily);
    }

    [Fact]
    public void Resolve_CursorStyle_ProfileWinsOverWorkspace()
    {
        var profile = new TerminalAppearanceConfig { CursorStyle = TerminalCursorStyle.Bar };
        var workspace = new TerminalAppearanceConfig { CursorStyle = TerminalCursorStyle.Underline };

        var resolved = TerminalAppearanceResolver.Resolve(profile, workspace);

        Assert.Equal(TerminalCursorStyle.Bar, resolved.CursorStyle);
    }

    [Fact]
    public void Resolve_CursorBlinkFalse_IsRespected()
    {
        var profile = new TerminalAppearanceConfig { CursorBlink = false };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.False(resolved.CursorBlink);
    }

    [Fact]
    public void Resolve_CursorColorComesFromScheme_NotOverridable()
    {
        // Cursor colour is intentionally scheme-derived only; there is no override field for it.
        var profile = new TerminalAppearanceConfig { Scheme = "Nord" };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal(TerminalColorSchemes.TryGet("Nord")!.Cursor, resolved.Cursor);
    }

    [Fact]
    public void Resolve_PaletteComesFromResolvedScheme()
    {
        var profile = new TerminalAppearanceConfig { Scheme = "Solarized Dark" };

        var resolved = TerminalAppearanceResolver.Resolve(profile, null);

        Assert.Equal(TerminalColorSchemes.TryGet("Solarized Dark")!.Palette, resolved.Palette);
    }
}
