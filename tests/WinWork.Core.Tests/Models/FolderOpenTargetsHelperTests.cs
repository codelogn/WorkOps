using WinWork.Models;

namespace WinWork.Core.Tests.Models;

public class FolderOpenTargetsHelperTests
{
    [Fact]
    public void Parse_NullOrWhitespace_ReturnsEmpty()
    {
        Assert.Empty(FolderOpenTargetsHelper.Parse(null));
        Assert.Empty(FolderOpenTargetsHelper.Parse(""));
        Assert.Empty(FolderOpenTargetsHelper.Parse("   "));
    }

    [Fact]
    public void Parse_KnownTokens_ReturnsCanonicalOrderedDistinct()
    {
        var parsed = FolderOpenTargetsHelper.Parse("CMD, explorer, PowerShell, GitBash, Explorer, unknown");
        Assert.Equal(new[]
        {
            FolderOpenTargetsHelper.Explorer,
            FolderOpenTargetsHelper.PowerShell,
            FolderOpenTargetsHelper.GitBash,
            FolderOpenTargetsHelper.Cmd
        }, parsed);
    }

    [Fact]
    public void Parse_GitBashVariants_MapToCanonical()
    {
        Assert.Equal(new[] { FolderOpenTargetsHelper.GitBash }, FolderOpenTargetsHelper.Parse("Git Bash"));
        Assert.Equal(new[] { FolderOpenTargetsHelper.GitBash }, FolderOpenTargetsHelper.Parse("gitbash"));
    }

    [Fact]
    public void Parse_CommandPrompt_MapsToCmd()
    {
        Assert.Equal(new[] { FolderOpenTargetsHelper.Cmd }, FolderOpenTargetsHelper.Parse("Command Prompt"));
    }

    [Fact]
    public void Normalize_Empty_DefaultsToExplorer()
    {
        Assert.Equal(FolderOpenTargetsHelper.Explorer, FolderOpenTargetsHelper.Normalize(null));
        Assert.Equal(FolderOpenTargetsHelper.Explorer, FolderOpenTargetsHelper.Normalize(Array.Empty<string>()));
        Assert.Equal(FolderOpenTargetsHelper.Explorer, FolderOpenTargetsHelper.Normalize(new[] { "unknown" }));
    }

    [Fact]
    public void Normalize_SelectedTargets_ReturnsCanonicalCsv()
    {
        var csv = FolderOpenTargetsHelper.Normalize(new[] { "CMD", "PowerShell", "Explorer" });
        Assert.Equal("Explorer,PowerShell,CMD", csv);
    }

    [Fact]
    public void ResolveForOpen_NullOrEmpty_ExplorerOnly()
    {
        Assert.Equal(new[] { FolderOpenTargetsHelper.Explorer }, FolderOpenTargetsHelper.ResolveForOpen(null));
        Assert.Equal(new[] { FolderOpenTargetsHelper.Explorer }, FolderOpenTargetsHelper.ResolveForOpen(""));
    }

    [Fact]
    public void ResolveForOpen_StoredValue_ReturnsParsed()
    {
        Assert.Equal(
            new[] { FolderOpenTargetsHelper.Explorer, FolderOpenTargetsHelper.PowerShell },
            FolderOpenTargetsHelper.ResolveForOpen("Explorer,PowerShell"));
    }

    [Fact]
    public void TryCanonicalize_Unknown_ReturnsFalse()
    {
        Assert.False(FolderOpenTargetsHelper.TryCanonicalize("Windows Terminal", out _));
        Assert.True(FolderOpenTargetsHelper.TryCanonicalize("powershell", out var c));
        Assert.Equal(FolderOpenTargetsHelper.PowerShell, c);
    }
}
