using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalColorSchemesTests
{
    [Fact]
    public void All_IsNonEmpty()
    {
        Assert.NotEmpty(TerminalColorSchemes.All);
    }

    [Fact]
    public void All_ContainsExpectedMacAndWindowsSchemes()
    {
        var names = TerminalColorSchemes.All.Select(s => s.Name).ToList();

        Assert.Contains("Pro", names);
        Assert.Contains("Homebrew", names);
        Assert.Contains("Solarized Dark", names);
        Assert.Contains("Dracula", names);
        Assert.Contains("Nord", names);
        Assert.Contains("Campbell", names);
    }

    [Fact]
    public void All_NamesAreUnique()
    {
        var names = TerminalColorSchemes.All.Select(s => s.Name).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Default_IsPro()
    {
        Assert.Equal("Pro", TerminalColorSchemes.Default.Name);
    }

    [Fact]
    public void TryGet_ExactName_ReturnsScheme()
    {
        var scheme = TerminalColorSchemes.TryGet("Dracula");

        Assert.NotNull(scheme);
        Assert.Equal("Dracula", scheme!.Name);
    }

    [Fact]
    public void TryGet_IsCaseInsensitive()
    {
        Assert.NotNull(TerminalColorSchemes.TryGet("dracula"));
        Assert.NotNull(TerminalColorSchemes.TryGet("DRACULA"));
    }

    [Fact]
    public void TryGet_UnknownName_ReturnsNull()
    {
        Assert.Null(TerminalColorSchemes.TryGet("Not A Real Scheme"));
    }

    [Fact]
    public void TryGet_NullOrEmpty_ReturnsNull()
    {
        Assert.Null(TerminalColorSchemes.TryGet(null));
        Assert.Null(TerminalColorSchemes.TryGet(""));
        Assert.Null(TerminalColorSchemes.TryGet("   "));
    }

    [Theory]
    [MemberData(nameof(AllSchemeNames))]
    public void EverySceme_HasWellFormedHexValues(string name)
    {
        var scheme = TerminalColorSchemes.TryGet(name)!;

        AssertHex(scheme.Background);
        AssertHex(scheme.Foreground);
        AssertHex(scheme.Cursor);
        AssertHex(scheme.Palette.Black);
        AssertHex(scheme.Palette.Red);
        AssertHex(scheme.Palette.Green);
        AssertHex(scheme.Palette.Yellow);
        AssertHex(scheme.Palette.Blue);
        AssertHex(scheme.Palette.Magenta);
        AssertHex(scheme.Palette.Cyan);
        AssertHex(scheme.Palette.White);
        AssertHex(scheme.Palette.BrightBlack);
        AssertHex(scheme.Palette.BrightRed);
        AssertHex(scheme.Palette.BrightGreen);
        AssertHex(scheme.Palette.BrightYellow);
        AssertHex(scheme.Palette.BrightBlue);
        AssertHex(scheme.Palette.BrightMagenta);
        AssertHex(scheme.Palette.BrightCyan);
        AssertHex(scheme.Palette.BrightWhite);
    }

    public static IEnumerable<object[]> AllSchemeNames() =>
        TerminalColorSchemes.All.Select(s => new object[] { s.Name });

    private static void AssertHex(string value)
    {
        Assert.StartsWith("#", value);
        Assert.Equal(7, value.Length);
        foreach (var c in value.AsSpan(1))
            Assert.True(Uri.IsHexDigit(c), $"'{value}' contains a non-hex character");
    }
}
