using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalPaletteMapperTests
{
    private static readonly TerminalAnsiPalette Palette = new(
        Black: "#111111", Red: "#222222", Green: "#333333", Yellow: "#444444",
        Blue: "#555555", Magenta: "#666666", Cyan: "#777777", White: "#888888",
        BrightBlack: "#999999", BrightRed: "#AAAAAA", BrightGreen: "#BBBBBB", BrightYellow: "#CCCCCC",
        BrightBlue: "#DDDDDD", BrightMagenta: "#EEEEEE", BrightCyan: "#FFFFF0", BrightWhite: "#FFFFF1");

    // ── Foreground ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("#000000", "#111111")]
    [InlineData("#7F7F7F", "#999999")]
    [InlineData("#CD0000", "#222222")]
    [InlineData("#FF0000", "#AAAAAA")]
    [InlineData("#00CD00", "#333333")]
    [InlineData("#00FF00", "#BBBBBB")]
    [InlineData("#CDCD00", "#444444")]
    [InlineData("#FFFF00", "#CCCCCC")]
    [InlineData("#0000CD", "#555555")]
    [InlineData("#5C5CFF", "#DDDDDD")]
    [InlineData("#CD00CD", "#666666")]
    [InlineData("#FF00FF", "#EEEEEE")]
    [InlineData("#00CDCD", "#777777")]
    [InlineData("#00FFFF", "#FFFFF0")]
    [InlineData("#CDCDCD", "#888888")]
    [InlineData("#FFFFFF", "#FFFFF1")]
    public void RemapForeground_KnownXtermDefault_MapsToPaletteEntry(string xtermHex, string expected)
    {
        Assert.Equal(expected, TerminalPaletteMapper.RemapForeground(xtermHex, Palette));
    }

    [Fact]
    public void RemapForeground_IsCaseInsensitive()
    {
        Assert.Equal("#222222", TerminalPaletteMapper.RemapForeground("#cd0000", Palette));
    }

    [Fact]
    public void RemapForeground_TrueColorHex_PassesThroughUnchanged()
    {
        Assert.Equal("#123ABC", TerminalPaletteMapper.RemapForeground("#123ABC", Palette));
    }

    [Fact]
    public void RemapForeground_NullPalette_PassesThroughUnchanged()
    {
        Assert.Equal("#CD0000", TerminalPaletteMapper.RemapForeground("#CD0000", null));
    }

    [Fact]
    public void RemapForeground_NullOrEmptyHex_ReturnsUnchanged()
    {
        Assert.Null(TerminalPaletteMapper.RemapForeground(null, Palette));
        Assert.Equal(string.Empty, TerminalPaletteMapper.RemapForeground(string.Empty, Palette));
    }

    // ── Background ─────────────────────────────────────────────────────────

    [Fact]
    public void RemapBackground_DefaultBlack_ReturnsNull_SoSchemeBackgroundShowsThrough()
    {
        Assert.Null(TerminalPaletteMapper.RemapBackground("#000000", Palette));
    }

    [Fact]
    public void RemapBackground_DefaultBlack_ReturnsNullEvenWithoutPalette()
    {
        Assert.Null(TerminalPaletteMapper.RemapBackground("#000000", null));
    }

    [Fact]
    public void RemapBackground_ExplicitNonBlackAnsiColor_MapsToPaletteEntry()
    {
        // SGR 41 (set background red) must still recolour, not disappear like default black does.
        Assert.Equal("#222222", TerminalPaletteMapper.RemapBackground("#CD0000", Palette));
    }

    [Fact]
    public void RemapBackground_TrueColorHex_PassesThroughUnchanged()
    {
        Assert.Equal("#010203", TerminalPaletteMapper.RemapBackground("#010203", Palette));
    }

    [Fact]
    public void RemapBackground_NullOrEmpty_ReturnsNull()
    {
        Assert.Null(TerminalPaletteMapper.RemapBackground(null, Palette));
        Assert.Null(TerminalPaletteMapper.RemapBackground(string.Empty, Palette));
    }

    [Fact]
    public void RemapBackground_IsCaseInsensitiveForTheBlackCheck()
    {
        Assert.Null(TerminalPaletteMapper.RemapBackground("#000000", Palette));
        Assert.Null(TerminalPaletteMapper.RemapBackground("#000000".ToLowerInvariant(), Palette));
    }
}
