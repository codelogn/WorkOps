using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class ComboFilterTests
{
    [Fact]
    public void Matches_EmptyQuery_MatchesEverything()
    {
        Assert.True(ComboFilter.Matches("Python OOP", ""));
        Assert.True(ComboFilter.Matches("Python OOP", null));
        Assert.True(ComboFilter.Matches(null, ""));
    }

    [Fact]
    public void Matches_WhitespaceQuery_MatchesEverything()
    {
        Assert.True(ComboFilter.Matches("Python OOP", "   "));
    }

    [Fact]
    public void Matches_Contains_CaseInsensitive()
    {
        Assert.True(ComboFilter.Matches("Python Classes/Objects", "obj"));
        Assert.True(ComboFilter.Matches("Python Classes/Objects", "OBJ"));
        Assert.True(ComboFilter.Matches("Python Classes/Objects", "classes"));
    }

    [Fact]
    public void Matches_MatchesAnywhere_NotJustPrefix()
    {
        Assert.True(ComboFilter.Matches("   ├─ 🐍 Python Classes/Objects", "python"));
    }

    [Fact]
    public void Matches_NoMatch_ReturnsFalse()
    {
        Assert.False(ComboFilter.Matches("Python OOP", "java"));
    }

    [Fact]
    public void Matches_QueryTrimmedBeforeCompare()
    {
        Assert.True(ComboFilter.Matches("Python OOP", "  oop  "));
    }

    [Fact]
    public void Matches_NullItemWithNonEmptyQuery_ReturnsFalse()
    {
        Assert.False(ComboFilter.Matches(null, "obj"));
        Assert.False(ComboFilter.Matches("", "obj"));
    }
}
