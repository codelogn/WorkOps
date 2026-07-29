using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalExitCodeTests
{
    [Fact]
    public void IsAbnormal_CleanExit_ReturnsFalse()
    {
        Assert.False(TerminalExitCode.IsAbnormal(0));
    }

    [Fact]
    public void IsAbnormal_ControlC_ReturnsFalse()
    {
        // Interrupting a shell is a normal way to end it, not a failure to report.
        Assert.False(TerminalExitCode.IsAbnormal(TerminalExitCode.ControlCExit));
    }

    [Fact]
    public void IsAbnormal_DllInitFailed_ReturnsTrue()
    {
        Assert.True(TerminalExitCode.IsAbnormal(TerminalExitCode.DllInitFailed));
    }

    [Fact]
    public void IsAbnormal_NonZeroShellExit_ReturnsTrue()
    {
        Assert.True(TerminalExitCode.IsAbnormal(1));
    }

    [Fact]
    public void IsStartupFailure_DllInitFailed_ReturnsTrue()
    {
        // This is the 0xC0000142 the user saw as a native "unable to start correctly" dialog.
        Assert.True(TerminalExitCode.IsStartupFailure(TerminalExitCode.DllInitFailed));
    }

    [Fact]
    public void IsStartupFailure_DllNotFound_ReturnsTrue()
    {
        Assert.True(TerminalExitCode.IsStartupFailure(TerminalExitCode.DllNotFound));
    }

    [Fact]
    public void IsStartupFailure_OrdinaryFailure_ReturnsFalse()
    {
        Assert.False(TerminalExitCode.IsStartupFailure(1));
        Assert.False(TerminalExitCode.IsStartupFailure(0));
    }

    [Fact]
    public void Describe_DllInitFailed_MentionsCodeAndCause()
    {
        var text = TerminalExitCode.Describe(TerminalExitCode.DllInitFailed);

        Assert.Contains("0xC0000142", text);
        Assert.Contains("could not start", text);
    }

    [Fact]
    public void Describe_DllNotFound_MentionsMissingDll()
    {
        var text = TerminalExitCode.Describe(TerminalExitCode.DllNotFound);

        Assert.Contains("0xC0000135", text);
        Assert.Contains("DLL", text);
    }

    [Fact]
    public void Describe_CleanExit_ReadsNormal()
    {
        Assert.Contains("normally", TerminalExitCode.Describe(0));
    }

    [Fact]
    public void Describe_ControlC_MentionsInterrupt()
    {
        Assert.Contains("interrupted", TerminalExitCode.Describe(TerminalExitCode.ControlCExit));
    }

    [Fact]
    public void Describe_AccessViolation_MentionsCrash()
    {
        Assert.Contains("crashed", TerminalExitCode.Describe(TerminalExitCode.AccessViolation));
    }

    [Fact]
    public void Describe_UnknownNtStatus_FormattedAsHex()
    {
        var text = TerminalExitCode.Describe(0xC0000409);

        Assert.Contains("0xC0000409", text);
        Assert.Contains("abnormally", text);
    }

    [Fact]
    public void Describe_OrdinaryExitCode_FormattedAsDecimal()
    {
        Assert.Equal("The shell exited with code 3.", TerminalExitCode.Describe(3));
    }
}
