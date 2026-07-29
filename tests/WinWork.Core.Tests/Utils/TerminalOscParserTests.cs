using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalOscParserTests
{
    private const char Esc = '\u001b';

    [Fact]
    public void Scan_Osc99WithBel_ExtractsDirectory()
    {
        var buffer = $"{Esc}]9;9;\"C:\\Users\\me\"\a";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Equal(new[] { @"C:\Users\me" }, result.WorkingDirectories);
        Assert.Equal(string.Empty, result.Remainder);
    }

    [Fact]
    public void Scan_Osc99WithStringTerminator_ExtractsDirectory()
    {
        var buffer = $"{Esc}]9;9;\"C:\\temp\"{Esc}\\";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Equal(new[] { @"C:\temp" }, result.WorkingDirectories);
    }

    [Fact]
    public void Scan_Osc7FileUri_ExtractsDirectory()
    {
        var buffer = $"{Esc}]7;file://HOST/C:/Users/me/project\a";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Equal(new[] { "C:/Users/me/project" }, result.WorkingDirectories);
    }

    [Fact]
    public void Scan_Osc7WithEscapedCharacters_Unescapes()
    {
        var buffer = $"{Esc}]7;file://HOST/C:/My%20Documents\a";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Equal(new[] { "C:/My Documents" }, result.WorkingDirectories);
    }

    [Fact]
    public void Scan_TextSurroundingSequence_IsIgnored()
    {
        var buffer = $"prompt> {Esc}]9;9;\"C:\\a\"\a more output here";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Equal(new[] { @"C:\a" }, result.WorkingDirectories);
    }

    [Fact]
    public void Scan_MultipleSequencesInOneBuffer_ReturnsAll()
    {
        var buffer = $"{Esc}]9;9;\"C:\\a\"\a{Esc}]9;9;\"C:\\b\"\a";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Equal(new[] { @"C:\a", @"C:\b" }, result.WorkingDirectories);
    }

    [Fact]
    public void Scan_IncompleteSequence_ReturnsAsRemainder()
    {
        var buffer = $"some text {Esc}]9;9;\"C:\\parti";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Empty(result.WorkingDirectories);
        Assert.Equal($"{Esc}]9;9;\"C:\\parti", result.Remainder);
    }

    [Fact]
    public void Scan_SequenceCompletedAcrossTwoChunks_ExtractsDirectory()
    {
        var first = TerminalOscParser.Scan($"prefix {Esc}]9;9;\"C:\\Us");
        Assert.Empty(first.WorkingDirectories);
        Assert.NotEmpty(first.Remainder);

        var second = TerminalOscParser.Scan(first.Remainder + "ers\\me\"\a");

        Assert.Equal(new[] { @"C:\Users\me" }, second.WorkingDirectories);
    }

    [Fact]
    public void Scan_UnrelatedOscCode_IsIgnoredButDoesNotBreakParsing()
    {
        // OSC 0 sets the window title — not a CWD report, must be skipped without derailing
        // a later, real CWD sequence in the same buffer.
        var buffer = $"{Esc}]0;My Window Title\a{Esc}]9;9;\"C:\\real\"\a";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Equal(new[] { @"C:\real" }, result.WorkingDirectories);
    }

    [Fact]
    public void Scan_NoOscSequence_ReturnsEmptyRemainderAndNoDirectories()
    {
        var result = TerminalOscParser.Scan("just plain shell output\r\n");

        Assert.Empty(result.WorkingDirectories);
        Assert.Equal(string.Empty, result.Remainder);
    }

    [Fact]
    public void Scan_EmptyBuffer_ReturnsEmpty()
    {
        var result = TerminalOscParser.Scan(string.Empty);

        Assert.Empty(result.WorkingDirectories);
        Assert.Equal(string.Empty, result.Remainder);
    }

    [Fact]
    public void Scan_Osc99EmptyPath_YieldsNoDirectory()
    {
        var buffer = $"{Esc}]9;9;\"\"\a";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Empty(result.WorkingDirectories);
    }

    [Fact]
    public void Scan_Osc7NonFileScheme_YieldsNoDirectory()
    {
        var buffer = $"{Esc}]7;http://not-a-file-uri\a";

        var result = TerminalOscParser.Scan(buffer);

        Assert.Empty(result.WorkingDirectories);
    }
}
