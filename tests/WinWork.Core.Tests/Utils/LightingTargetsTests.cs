using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class LightingTargetsTests
{
    [Fact]
    public void Parse_NullOrBlank_ReturnsEmpty()
    {
        Assert.Empty(LightingTargets.Parse(null));
        Assert.Empty(LightingTargets.Parse(""));
        Assert.Empty(LightingTargets.Parse("   "));
    }

    [Fact]
    public void Parse_SplitsTrimsAndDropsEmpties()
    {
        Assert.Equal(new[] { "DockBar", "Main" }, LightingTargets.Parse(" DockBar , ,Main, "));
    }

    [Fact]
    public void Parse_DeduplicatesCaseInsensitivePreservingFirst()
    {
        // First occurrence of each key wins, including its original casing.
        Assert.Equal(new[] { "DockBar", "main" }, LightingTargets.Parse("DockBar,main,Main,dockbar"));
    }

    [Fact]
    public void Format_JoinsKeysDroppingBlanksAndDupes()
    {
        Assert.Equal("DockBar,Main", LightingTargets.Format(new[] { "DockBar", " ", "Main", "dockbar" }));
    }

    [Fact]
    public void Format_NullReturnsEmpty()
    {
        Assert.Equal("", LightingTargets.Format(null!));
    }

    [Fact]
    public void FormatParse_RoundTrips()
    {
        var keys = new[] { "DockBar", "Spreadsheet", "ToDo" };
        Assert.Equal(keys, LightingTargets.Parse(LightingTargets.Format(keys)));
    }

    [Fact]
    public void Contains_IsCaseInsensitive()
    {
        Assert.True(LightingTargets.Contains("DockBar,Main", "main"));
        Assert.True(LightingTargets.Contains("DockBar,Main", "DOCKBAR"));
    }

    [Fact]
    public void Contains_MissingKeyOrBlankInputs_ReturnsFalse()
    {
        Assert.False(LightingTargets.Contains("DockBar,Main", "Spreadsheet"));
        Assert.False(LightingTargets.Contains("", "Main"));
        Assert.False(LightingTargets.Contains(null, "Main"));
        Assert.False(LightingTargets.Contains("DockBar", null));
        Assert.False(LightingTargets.Contains("DockBar", ""));
    }
}
