using WinWork.Core.Utils;

namespace WinWork.Core.Tests.Utils;

public class BrowserProcessHelperTests
{
    // ── IsBrowserProcess ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("chrome")]
    [InlineData("msedge")]
    [InlineData("brave")]
    [InlineData("opera")]
    [InlineData("vivaldi")]
    [InlineData("chromium")]
    [InlineData("thorium")]
    public void Known_browser_process_names_return_true(string name)
    {
        Assert.True(BrowserProcessHelper.IsBrowserProcess(name));
    }

    [Theory]
    [InlineData("Chrome")]    // upper case
    [InlineData("CHROME")]
    [InlineData("MsEdge")]
    [InlineData("BRAVE")]
    public void IsBrowserProcess_is_case_insensitive(string name)
    {
        Assert.True(BrowserProcessHelper.IsBrowserProcess(name));
    }

    [Theory]
    [InlineData("Code")]      // VS Code (Electron)
    [InlineData("slack")]     // Slack (Electron)
    [InlineData("discord")]   // Discord (Electron)
    [InlineData("spotify")]   // Spotify (Electron)
    [InlineData("teams")]     // Microsoft Teams (Electron)
    [InlineData("notepad")]   // random Win32 app
    public void Non_browser_process_names_return_false(string name)
    {
        Assert.False(BrowserProcessHelper.IsBrowserProcess(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Null_or_empty_process_name_returns_false(string? name)
    {
        Assert.False(BrowserProcessHelper.IsBrowserProcess(name));
    }

    // ── MapBrowserName ───────────────────────────────────────────────────────

    [Theory]
    [InlineData("msedge",   "Edge")]
    [InlineData("brave",    "Brave")]
    [InlineData("opera",    "Opera")]
    [InlineData("vivaldi",  "Vivaldi")]
    [InlineData("chromium", "Chromium")]
    [InlineData("thorium",  "Thorium")]
    [InlineData("chrome",   "Chrome")]
    public void MapBrowserName_returns_correct_label(string processName, string expected)
    {
        Assert.Equal(expected, BrowserProcessHelper.MapBrowserName(processName));
    }

    [Theory]
    [InlineData("MSEDGE")]
    [InlineData("MsEdge")]
    public void MapBrowserName_is_case_insensitive(string processName)
    {
        Assert.Equal("Edge", BrowserProcessHelper.MapBrowserName(processName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("code")]
    [InlineData("unknown")]
    public void Unknown_or_null_process_name_maps_to_Chrome(string? processName)
    {
        Assert.Equal("Chrome", BrowserProcessHelper.MapBrowserName(processName));
    }

    // ── KnownBrowserProcessNames collection ──────────────────────────────────

    [Fact]
    public void KnownBrowserProcessNames_contains_all_seven_entries()
    {
        Assert.Equal(7, BrowserProcessHelper.KnownBrowserProcessNames.Count);
    }
}
