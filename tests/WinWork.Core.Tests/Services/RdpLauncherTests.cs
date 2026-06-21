using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

/// <summary>
/// Tests for the pure cmdkey/mstsc argument builders in RdpLauncher. LaunchAsync itself spawns
/// real processes (cmdkey.exe / mstsc.exe) and is intentionally not covered here — see the
/// project README's "what this project covers" table for the established convention on
/// process-spawning code (ExternalTerminalLauncher, SshSessionLauncher, ConPtySessionService).
/// </summary>
public class RdpLauncherTests
{
    // ── BuildCmdKeyAddArgs ───────────────────────────────────────────────────

    [Fact]
    public void BuildCmdKeyAddArgs_TypicalValues_FormatsGenericTermsrvTarget()
    {
        var args = RdpLauncher.BuildCmdKeyAddArgs("10.0.0.5", "admin", "p@ss");
        Assert.Equal("/generic:TERMSRV/\"10.0.0.5\" /user:\"admin\" /pass:\"p@ss\"", args);
    }

    [Fact]
    public void BuildCmdKeyAddArgs_DoesNotIncludePort()
    {
        var args = RdpLauncher.BuildCmdKeyAddArgs("myhost", "user", "secret");
        Assert.DoesNotContain(":3389", args);
        Assert.Contains("TERMSRV/\"myhost\"", args);
    }

    [Fact]
    public void BuildCmdKeyAddArgs_PasswordWithQuote_EscapesQuote()
    {
        var args = RdpLauncher.BuildCmdKeyAddArgs("host", "user", "pa\"ss");
        Assert.Contains("/pass:\"pa\\\"ss\"", args);
    }

    [Fact]
    public void BuildCmdKeyAddArgs_HostWithSpace_IsQuoted()
    {
        var args = RdpLauncher.BuildCmdKeyAddArgs("my host", "user", "pw");
        Assert.Contains("TERMSRV/\"my host\"", args);
    }

    // ── BuildCmdKeyDeleteArgs ────────────────────────────────────────────────

    [Fact]
    public void BuildCmdKeyDeleteArgs_TypicalHost_FormatsDeleteTarget()
    {
        var args = RdpLauncher.BuildCmdKeyDeleteArgs("10.0.0.5");
        Assert.Equal("/delete:TERMSRV/\"10.0.0.5\"", args);
    }

    [Fact]
    public void BuildCmdKeyDeleteArgs_MatchesAddArgsTarget()
    {
        const string host = "192.168.1.1";
        var addArgs = RdpLauncher.BuildCmdKeyAddArgs(host, "user", "pw");
        var deleteArgs = RdpLauncher.BuildCmdKeyDeleteArgs(host);

        Assert.Contains("TERMSRV/\"192.168.1.1\"", addArgs);
        Assert.Contains("TERMSRV/\"192.168.1.1\"", deleteArgs);
    }

    // ── BuildMstscArgs ───────────────────────────────────────────────────────

    [Fact]
    public void BuildMstscArgs_DefaultPort_IncludesHostAndPort()
    {
        var args = RdpLauncher.BuildMstscArgs("10.0.0.5", 3389);
        Assert.Equal("/v:\"10.0.0.5:3389\"", args);
    }

    [Fact]
    public void BuildMstscArgs_CustomPort_IncludesCustomPort()
    {
        var args = RdpLauncher.BuildMstscArgs("host", 33890);
        Assert.Equal("/v:\"host:33890\"", args);
    }

    [Fact]
    public void BuildMstscArgs_HostWithSpace_IsQuoted()
    {
        var args = RdpLauncher.BuildMstscArgs("my host", 3389);
        Assert.Equal("/v:\"my host:3389\"", args);
    }
}
