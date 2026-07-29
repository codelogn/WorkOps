using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class EnvironmentBlockSanitizerTests
{
    [Fact]
    public void StripDotnetVars_RemovesDotnetEntries_PreservingOrderOfRest()
    {
        var entries = new[]
        {
            "=C:=C:\\Users\\me",
            "ALLUSERSPROFILE=C:\\ProgramData",
            "DOTNET_ROOT=C:\\bundle",
            "PATH=C:\\Windows",
            "DOTNET_BUNDLE_EXTRACT_BASE_DIR=C:\\temp",
            "SystemRoot=C:\\Windows",
        };

        var (kept, removedAny) = EnvironmentBlockSanitizer.StripDotnetVars(entries);

        Assert.True(removedAny);
        Assert.Equal(
            new[] { "=C:=C:\\Users\\me", "ALLUSERSPROFILE=C:\\ProgramData", "PATH=C:\\Windows", "SystemRoot=C:\\Windows" },
            kept);
    }

    [Fact]
    public void StripDotnetVars_CaseInsensitivePrefix()
    {
        var (kept, removedAny) = EnvironmentBlockSanitizer.StripDotnetVars(new[] { "dotnet_root=x", "PATH=y" });
        Assert.True(removedAny);
        Assert.Equal(new[] { "PATH=y" }, kept);
    }

    [Fact]
    public void StripDotnetVars_NoDotnetVars_RemovedAnyFalse()
    {
        var entries = new[] { "PATH=C:\\Windows", "SystemRoot=C:\\Windows" };
        var (kept, removedAny) = EnvironmentBlockSanitizer.StripDotnetVars(entries);
        Assert.False(removedAny);
        Assert.Equal(entries, kept);
    }

    [Fact]
    public void StripDotnetVars_DoesNotStripVarsThatMerelyContainDotnet()
    {
        // Only a DOTNET_ prefix on the name should match, not a value mentioning dotnet.
        var (kept, removedAny) = EnvironmentBlockSanitizer.StripDotnetVars(new[] { "PATH=C:\\dotnet\\sdk" });
        Assert.False(removedAny);
        Assert.Equal(new[] { "PATH=C:\\dotnet\\sdk" }, kept);
    }

    [Fact]
    public void StripDotnetVars_NullInput_ReturnsEmpty()
    {
        var (kept, removedAny) = EnvironmentBlockSanitizer.StripDotnetVars(null);
        Assert.Empty(kept);
        Assert.False(removedAny);
    }
}
