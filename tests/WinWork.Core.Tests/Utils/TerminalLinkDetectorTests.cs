using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalLinkDetectorTests
{
    [Fact]
    public void FindAll_HttpUrl_IsDetected()
    {
        var matches = TerminalLinkDetector.FindAll("visit http://example.com/path now");

        var match = Assert.Single(matches);
        Assert.Equal("http://example.com/path", match.Url);
        Assert.Equal(TerminalLinkKind.Web, match.Kind);
    }

    [Fact]
    public void FindAll_HttpsUrl_IsDetected()
    {
        var matches = TerminalLinkDetector.FindAll("https://example.com/a/b?x=1");

        Assert.Single(matches);
    }

    [Fact]
    public void FindAll_WwwWithoutScheme_GetsHttpsPrefixAdded()
    {
        var matches = TerminalLinkDetector.FindAll("go to www.example.com for docs");

        var match = Assert.Single(matches);
        Assert.Equal("https://www.example.com", match.Url);
    }

    [Fact]
    public void FindAll_TrailingSentencePunctuation_IsTrimmed()
    {
        var matches = TerminalLinkDetector.FindAll("See http://example.com/page.");

        var match = Assert.Single(matches);
        Assert.Equal("http://example.com/page", match.Url);
    }

    [Fact]
    public void FindAll_MultipleTrailingPunctuation_AllTrimmed()
    {
        var matches = TerminalLinkDetector.FindAll("Is it http://example.com?!");

        Assert.Equal("http://example.com", Assert.Single(matches).Url);
    }

    [Fact]
    public void FindAll_UrlWrappedInParens_ExcludesTheParens()
    {
        var matches = TerminalLinkDetector.FindAll("(see http://example.com/page)");

        // The match stops at the first ')', so a sentence's wrapping parens are never included.
        var match = Assert.Single(matches);
        Assert.Equal("http://example.com/page", match.Url);
    }

    [Fact]
    public void FindAll_UrlInBrackets_DropsBrackets()
    {
        var matches = TerminalLinkDetector.FindAll("[http://example.com]");

        Assert.Equal("http://example.com", Assert.Single(matches).Url);
    }

    [Fact]
    public void FindAll_MultipleUrls_ReturnsAllInOrder()
    {
        var matches = TerminalLinkDetector.FindAll("http://a.com then http://b.com");

        Assert.Equal(2, matches.Count);
        Assert.Equal("http://a.com", matches[0].Url);
        Assert.Equal("http://b.com", matches[1].Url);
    }

    [Fact]
    public void FindAll_WindowsPath_IsDetected()
    {
        var matches = TerminalLinkDetector.FindAll(@"open C:\Users\me\file.txt please");

        var match = Assert.Single(matches);
        Assert.Equal(TerminalLinkKind.File, match.Kind);
        Assert.Equal(@"C:\Users\me\file.txt", match.Url);
    }

    [Fact]
    public void FindAll_WindowsPathWithTrailingPunctuation_IsTrimmed()
    {
        var matches = TerminalLinkDetector.FindAll(@"see C:\Users\me\file.txt.");

        Assert.Equal(@"C:\Users\me\file.txt", Assert.Single(matches).Url);
    }

    [Fact]
    public void FindAll_UrlAndPathInSameLine_BothDetected()
    {
        var matches = TerminalLinkDetector.FindAll(@"http://example.com and C:\temp\a.txt");

        Assert.Equal(2, matches.Count);
        Assert.Equal(TerminalLinkKind.Web, matches[0].Kind);
        Assert.Equal(TerminalLinkKind.File, matches[1].Kind);
    }

    [Fact]
    public void FindAll_NoLinks_ReturnsEmpty()
    {
        Assert.Empty(TerminalLinkDetector.FindAll("just plain text here"));
    }

    [Fact]
    public void FindAll_NullOrEmpty_ReturnsEmpty()
    {
        Assert.Empty(TerminalLinkDetector.FindAll(null));
        Assert.Empty(TerminalLinkDetector.FindAll(""));
    }

    // ── FindAt ─────────────────────────────────────────────────────────────

    [Fact]
    public void FindAt_ColumnInsideMatch_ReturnsIt()
    {
        var line = "go to http://example.com now";
        var match = TerminalLinkDetector.FindAt(line, column: 10);

        Assert.NotNull(match);
        Assert.Equal("http://example.com", match!.Value.Url);
    }

    [Fact]
    public void FindAt_ColumnOutsideAnyMatch_ReturnsNull()
    {
        var line = "go to http://example.com now";
        Assert.Null(TerminalLinkDetector.FindAt(line, column: 0));
    }

    [Fact]
    public void FindAt_ColumnAtMatchStart_ReturnsIt()
    {
        var line = "http://example.com";
        Assert.NotNull(TerminalLinkDetector.FindAt(line, column: 0));
    }

    [Fact]
    public void FindAt_ColumnOneAfterMatchEnd_ReturnsNull()
    {
        var line = "http://example.com";
        Assert.Null(TerminalLinkDetector.FindAt(line, column: line.Length));
    }
}
