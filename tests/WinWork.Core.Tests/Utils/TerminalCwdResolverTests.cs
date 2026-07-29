using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalCwdResolverTests
{
    [Fact]
    public void Resolve_ProcessCwdUsable_TakesPriority()
    {
        var result = TerminalCwdResolver.Resolve(@"C:\process", @"C:\osc", @"C:\startup");

        Assert.Equal(@"C:\process", result);
    }

    [Fact]
    public void Resolve_ProcessCwdUnusable_FallsBackToOsc()
    {
        var result = TerminalCwdResolver.Resolve(null, @"C:\osc", @"C:\startup");

        Assert.Equal(@"C:\osc", result);
    }

    [Fact]
    public void Resolve_ProcessAndOscUnusable_FallsBackToStartupDirectory()
    {
        var result = TerminalCwdResolver.Resolve(null, null, @"C:\startup");

        Assert.Equal(@"C:\startup", result);
    }

    [Fact]
    public void Resolve_NothingUsable_ReturnsNull()
    {
        Assert.Null(TerminalCwdResolver.Resolve(null, null, null));
    }

    [Fact]
    public void Resolve_EmptyOrWhitespaceValues_TreatedAsUnusable()
    {
        var result = TerminalCwdResolver.Resolve("", "   ", @"C:\startup");

        Assert.Equal(@"C:\startup", result);
    }

    [Fact]
    public void Resolve_RelativePath_TreatedAsUnusable()
    {
        // A relative path is not something we can safely hand to CreateProcess as a CWD.
        var result = TerminalCwdResolver.Resolve("not-rooted", null, @"C:\startup");

        Assert.Equal(@"C:\startup", result);
    }

    [Theory]
    [InlineData(@"C:\Users\me", true)]
    [InlineData(@"\\server\share\path", true)]
    [InlineData("relative\\path", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void IsUsableDirectory_ChecksRootedness(string? path, bool expected)
    {
        Assert.Equal(expected, TerminalCwdResolver.IsUsableDirectory(path));
    }
}
