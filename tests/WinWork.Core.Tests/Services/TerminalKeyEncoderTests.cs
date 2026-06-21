using System.Text;
using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

/// <summary>
/// Full branch coverage for the xterm/VT100 key-to-byte-sequence mapping. Pure logic with no
/// ConPTY/WPF dependency.
/// </summary>
public class TerminalKeyEncoderTests
{
    private const char Esc = (char)0x1B;

    [Theory]
    [InlineData(TerminalKey.Up, "A")]
    [InlineData(TerminalKey.Down, "B")]
    [InlineData(TerminalKey.Right, "C")]
    [InlineData(TerminalKey.Left, "D")]
    public void Encode_ArrowKeys_NormalMode_UsesCsiPrefix(TerminalKey key, string finalByte)
    {
        var bytes = TerminalKeyEncoder.Encode(key, applicationCursorKeys: false);
        Assert.Equal($"{Esc}[{finalByte}", Decode(bytes));
    }

    [Theory]
    [InlineData(TerminalKey.Up, "A")]
    [InlineData(TerminalKey.Down, "B")]
    [InlineData(TerminalKey.Right, "C")]
    [InlineData(TerminalKey.Left, "D")]
    public void Encode_ArrowKeys_ApplicationMode_UsesSs3Prefix(TerminalKey key, string finalByte)
    {
        var bytes = TerminalKeyEncoder.Encode(key, applicationCursorKeys: true);
        Assert.Equal($"{Esc}O{finalByte}", Decode(bytes));
    }

    [Fact]
    public void Encode_Home_IsCsiH()
    {
        Assert.Equal($"{Esc}[H", Decode(TerminalKeyEncoder.Encode(TerminalKey.Home)));
    }

    [Fact]
    public void Encode_End_IsCsiF()
    {
        Assert.Equal($"{Esc}[F", Decode(TerminalKeyEncoder.Encode(TerminalKey.End)));
    }

    [Fact]
    public void Encode_PageUp_IsCsi5Tilde()
    {
        Assert.Equal($"{Esc}[5~", Decode(TerminalKeyEncoder.Encode(TerminalKey.PageUp)));
    }

    [Fact]
    public void Encode_PageDown_IsCsi6Tilde()
    {
        Assert.Equal($"{Esc}[6~", Decode(TerminalKeyEncoder.Encode(TerminalKey.PageDown)));
    }

    [Fact]
    public void Encode_Tab_IsHorizontalTabByte()
    {
        Assert.Equal("\t", Decode(TerminalKeyEncoder.Encode(TerminalKey.Tab)));
    }

    [Fact]
    public void Encode_Enter_IsCarriageReturn()
    {
        Assert.Equal("\r", Decode(TerminalKeyEncoder.Encode(TerminalKey.Enter)));
    }

    [Fact]
    public void Encode_Backspace_IsDelByte()
    {
        var bytes = TerminalKeyEncoder.Encode(TerminalKey.Backspace);
        Assert.Equal(new[] { (byte)0x7F }, bytes);
    }

    [Fact]
    public void Encode_Delete_IsCsi3Tilde()
    {
        Assert.Equal($"{Esc}[3~", Decode(TerminalKeyEncoder.Encode(TerminalKey.Delete)));
    }

    [Fact]
    public void Encode_Escape_IsSingleEscByte()
    {
        var bytes = TerminalKeyEncoder.Encode(TerminalKey.Escape);
        Assert.Equal(new[] { (byte)0x1B }, bytes);
    }

    [Theory]
    [InlineData(TerminalKey.F1, "P")]
    [InlineData(TerminalKey.F2, "Q")]
    [InlineData(TerminalKey.F3, "R")]
    [InlineData(TerminalKey.F4, "S")]
    public void Encode_F1ThroughF4_UseSs3Sequence(TerminalKey key, string finalByte)
    {
        Assert.Equal($"{Esc}O{finalByte}", Decode(TerminalKeyEncoder.Encode(key)));
    }

    [Theory]
    [InlineData(TerminalKey.F5, "15")]
    [InlineData(TerminalKey.F6, "17")]
    [InlineData(TerminalKey.F7, "18")]
    [InlineData(TerminalKey.F8, "19")]
    [InlineData(TerminalKey.F9, "20")]
    [InlineData(TerminalKey.F10, "21")]
    [InlineData(TerminalKey.F11, "23")]
    [InlineData(TerminalKey.F12, "24")]
    public void Encode_F5ThroughF12_UseCsiTildeSequence(TerminalKey key, string code)
    {
        Assert.Equal($"{Esc}[{code}~", Decode(TerminalKeyEncoder.Encode(key)));
    }

    // ── EncodeControlChar ────────────────────────────────────────────────────

    [Fact]
    public void EncodeControlChar_CtrlC_Is0x03()
    {
        Assert.Equal(new[] { (byte)0x03 }, TerminalKeyEncoder.EncodeControlChar('C'));
    }

    [Fact]
    public void EncodeControlChar_LowercaseLetter_IsCaseInsensitive()
    {
        Assert.Equal(TerminalKeyEncoder.EncodeControlChar('c'), TerminalKeyEncoder.EncodeControlChar('C'));
    }

    [Fact]
    public void EncodeControlChar_CtrlA_Is0x01()
    {
        Assert.Equal(new[] { (byte)0x01 }, TerminalKeyEncoder.EncodeControlChar('A'));
    }

    [Fact]
    public void EncodeControlChar_CtrlZ_Is0x1A()
    {
        Assert.Equal(new[] { (byte)0x1A }, TerminalKeyEncoder.EncodeControlChar('Z'));
    }

    [Theory]
    [InlineData('1')]
    [InlineData('!')]
    [InlineData(' ')]
    public void EncodeControlChar_NonLetter_ReturnsNull(char input)
    {
        Assert.Null(TerminalKeyEncoder.EncodeControlChar(input));
    }

    private static string Decode(byte[]? bytes)
    {
        Assert.NotNull(bytes);
        return Encoding.ASCII.GetString(bytes!);
    }
}
