using WinWork.Core.Utils;

namespace WinWork.Core.Tests.Utils;

public class CredentialTargetNameParserTests
{
    [Fact]
    public void Describe_ServerPassword_ReturnsFriendlyText()
    {
        var result = CredentialTargetNameParser.Describe("WinWork:server:42:password");
        Assert.Equal("Server profile #42 — password", result);
    }

    [Fact]
    public void Describe_ServerPassphrase_ReturnsFriendlyText()
    {
        var result = CredentialTargetNameParser.Describe("WinWork:server:42:passphrase");
        Assert.Equal("Server profile #42 — SSH passphrase", result);
    }

    [Fact]
    public void Describe_TerminalPassword_ReturnsFriendlyText()
    {
        var result = CredentialTargetNameParser.Describe("WinWork:terminal:7:3:password");
        Assert.Equal("Terminal profile #3 (link #7) — password", result);
    }

    [Fact]
    public void Describe_TerminalPassphrase_ReturnsFriendlyText()
    {
        var result = CredentialTargetNameParser.Describe("WinWork:terminal:7:3:passphrase");
        Assert.Equal("Terminal profile #3 (link #7) — SSH passphrase", result);
    }

    [Fact]
    public void Describe_UnrecognizedPrefix_ReturnsRawTargetName()
    {
        var result = CredentialTargetNameParser.Describe("SomeOtherApp:vault:1:password");
        Assert.Equal("SomeOtherApp:vault:1:password", result);
    }

    [Fact]
    public void Describe_MalformedSegmentCount_ReturnsRawTargetName()
    {
        var result = CredentialTargetNameParser.Describe("WinWork:server:42");
        Assert.Equal("WinWork:server:42", result);
    }

    [Fact]
    public void Describe_NonNumericId_ReturnsRawTargetName()
    {
        var result = CredentialTargetNameParser.Describe("WinWork:server:abc:password");
        Assert.Equal("WinWork:server:abc:password", result);
    }

    [Fact]
    public void Describe_UnrecognizedSecretKind_ReturnsRawTargetName()
    {
        var result = CredentialTargetNameParser.Describe("WinWork:server:42:apikey");
        Assert.Equal("WinWork:server:42:apikey", result);
    }

    [Fact]
    public void Describe_EmptyString_ReturnsEmptyString()
    {
        var result = CredentialTargetNameParser.Describe("");
        Assert.Equal("", result);
    }

    [Fact]
    public void Describe_AiChatApiKey_ReturnsFriendlyText()
    {
        var result = CredentialTargetNameParser.Describe("WinWork:AiChat:OpenAI:ApiKey");
        Assert.Equal("AI Chat — OpenAI API key", result);
    }
}
