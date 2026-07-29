using System;
using System.Collections.Generic;
using System.Linq;
using WinWork.Core.Utils;
using WinWork.Models;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class ShellPathResolverTests
{
    private static Func<string, string?> Env(Dictionary<string, string?> map) =>
        key => map.TryGetValue(key, out var v) ? v : null;

    private static readonly Dictionary<string, string?> WindowsEnv = new()
    {
        ["ProgramFiles"] = @"C:\Program Files",
        ["ProgramFiles(x86)"] = @"C:\Program Files (x86)",
        ["LOCALAPPDATA"] = @"C:\Users\me\AppData\Local",
        ["SystemRoot"] = @"C:\Windows",
        ["ComSpec"] = @"C:\Windows\System32\cmd.exe",
    };

    [Theory]
    [InlineData(@"C:\Users\me\AppData\Local\Microsoft\WindowsApps\pwsh.exe", true)]
    [InlineData(@"C:/Users/me/AppData/Local/Microsoft/WindowsApps/pwsh.exe", true)]
    [InlineData(@"C:\Program Files\PowerShell\7\pwsh.exe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsAppExecutionAlias_DetectsWindowsAppsStubs(string? path, bool expected)
    {
        Assert.Equal(expected, ShellPathResolver.IsAppExecutionAlias(path));
    }

    [Fact]
    public void CandidatePaths_Pwsh_PrefersRealInstallLocations()
    {
        var paths = ShellPathResolver.CandidatePaths(LocalShell.Pwsh, Env(WindowsEnv));
        Assert.Equal(@"C:\Program Files\PowerShell\7\pwsh.exe", paths[0]);
        Assert.Contains(@"C:\Program Files (x86)\PowerShell\7\pwsh.exe", paths);
        Assert.DoesNotContain(paths, p => ShellPathResolver.IsAppExecutionAlias(p));
    }

    [Fact]
    public void CandidatePaths_PowerShell_UsesSystem32()
    {
        var paths = ShellPathResolver.CandidatePaths(LocalShell.PowerShell, Env(WindowsEnv));
        Assert.Equal(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", paths[0]);
    }

    [Fact]
    public void PickExisting_SkipsAliasEvenIfItExists()
    {
        var candidates = new[]
        {
            @"C:\Users\me\AppData\Local\Microsoft\WindowsApps\pwsh.exe",
            @"C:\Program Files\PowerShell\7\pwsh.exe",
        };
        // Both "exist", but the alias must be skipped.
        var picked = ShellPathResolver.PickExisting(candidates, _ => true);
        Assert.Equal(@"C:\Program Files\PowerShell\7\pwsh.exe", picked);
    }

    [Fact]
    public void PickExisting_NoneExist_ReturnsNull()
    {
        var candidates = new[] { @"C:\a\pwsh.exe", @"C:\b\pwsh.exe" };
        Assert.Null(ShellPathResolver.PickExisting(candidates, _ => false));
    }

    [Fact]
    public void Resolve_Pwsh_WhenInstalled_ReturnsRealPath()
    {
        var real = @"C:\Program Files\PowerShell\7\pwsh.exe";
        var exe = ShellPathResolver.Resolve(LocalShell.Pwsh, Env(WindowsEnv), p => p == real);
        Assert.Equal(real, exe);
    }

    [Fact]
    public void Resolve_Pwsh_WhenOnlyStoreAlias_FallsBackToWindowsPowerShell()
    {
        var alias = @"C:\Users\me\AppData\Local\Microsoft\WindowsApps\pwsh.exe";
        var winPs = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";
        // Only the alias and Windows PowerShell exist on disk.
        var exe = ShellPathResolver.Resolve(LocalShell.Pwsh, Env(WindowsEnv), p => p == alias || p == winPs);
        Assert.Equal(winPs, exe);
    }

    [Fact]
    public void Resolve_Pwsh_NothingInstalled_FallsBackToBareName()
    {
        var exe = ShellPathResolver.Resolve(LocalShell.Pwsh, Env(WindowsEnv), _ => false);
        Assert.Equal("powershell.exe", exe);
    }

    [Fact]
    public void Resolve_Cmd_PrefersComSpec()
    {
        var exe = ShellPathResolver.Resolve(LocalShell.Cmd, Env(WindowsEnv), _ => true);
        Assert.Equal(@"C:\Windows\System32\cmd.exe", exe);
    }

    [Fact]
    public void Resolve_PowerShell_ReturnsSystem32Path()
    {
        var winPs = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";
        var exe = ShellPathResolver.Resolve(LocalShell.PowerShell, Env(WindowsEnv), p => p == winPs);
        Assert.Equal(winPs, exe);
    }
}
