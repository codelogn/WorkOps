using Microsoft.Data.Sqlite;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Tests;

public sealed class FakeProcess : IMacProcess
{
    public List<(string Executable, string[] Arguments, string? Input)> Calls { get; } = [];
    public CommandResult Result { get; set; } = new(0, "", "");
    public Task<CommandResult> RunAsync(string executable, IEnumerable<string> arguments,
        string? input = null, CancellationToken cancellationToken = default)
    {
        Calls.Add((executable, arguments.ToArray(), input));
        return Task.FromResult(Result);
    }
}

public class PlatformTests
{
    [Theory]
    [InlineData("Cmd+Option+N", HotkeyKey.N, ModifierKeys.Windows | ModifierKeys.Alt)]
    [InlineData("ctrl+shift+1", HotkeyKey.D1, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData(" Command + Space ", HotkeyKey.Space, ModifierKeys.Windows)]
    [InlineData("Alt+F12", HotkeyKey.F12, ModifierKeys.Alt)]
    [InlineData("Win+Control+Shift+Option+Z", HotkeyKey.Z, (ModifierKeys)15)]
    public void Shortcut_Valid_Parses(string input, HotkeyKey key, ModifierKeys modifiers)
    {
        Assert.True(MacShortcut.TryParse(input, out var shortcut));
        Assert.Equal(new MacShortcut(key, modifiers), shortcut);
    }

    [Theory]
    [InlineData(null)][InlineData("")][InlineData("N")][InlineData("Cmd+")]
    [InlineData("Cmd++N")][InlineData("Cmd+Cmd+N")][InlineData("Cmd+Win+N")]
    [InlineData("Super+N")][InlineData("Cmd+None")][InlineData("Cmd+999")]
    [InlineData("Shift+N")][InlineData("Cmd+F13")][InlineData("Cmd+0x1")]
    public void Shortcut_Invalid_IsRejected(string? input) => Assert.False(MacShortcut.TryParse(input, out _));

    [Fact]
    public void Shortcut_AllSupportedKeys_MapToDistinctCarbonCodes()
    {
        Assert.Equal(49, MacShortcut.KeyCodes.Count);
        Assert.Equal(49, MacShortcut.KeyCodes.Values.Distinct().Count());
        Assert.Equal(6912u, MacShortcut.CarbonModifiers((ModifierKeys)15));
        Assert.Equal(0u, MacShortcut.CarbonModifiers(ModifierKeys.None));
        foreach (var key in MacShortcut.KeyCodes.Keys)
            Assert.True(MacShortcut.TryParse("Cmd+" + key, out _));
    }

    [Fact]
    public void Paths_UseApplicationSupport_WithoutHardCodedHome()
    {
        Assert.Equal("/Users/fixture/Library/Application Support/WorkOps",
            MacPaths.UnderApplicationSupport("/Users/fixture/Library/Application Support"));
        Assert.Equal(["/support/Google/Chrome", "/support/Microsoft Edge"], MacPaths.BrowserRoots("/support"));
    }
    [Theory]
    [InlineData(null)][InlineData("")][InlineData(" ")][InlineData("relative")]
    public void Paths_InvalidBase_IsRejected(string? path) =>
        Assert.ThrowsAny<ArgumentException>(() => MacPaths.UnderApplicationSupport(path!));

    [Fact]
    public void Spotlight_NulDelimited_PreservesNewlinesAndSpaces_Deduplicates()
    {
        Assert.Equal(["/Users/test/a b", "/Users/test/line\nbreak.app"],
            MacRecentItemsSource.ParseSpotlightPaths("/Users/test/a b\0relative\0/Users/test/line\nbreak.app\0/Users/test/a b\0"));
        Assert.Empty(MacRecentItemsSource.ParseSpotlightPaths(""));
    }
    [Theory]
    [InlineData("(null)")][InlineData("")][InlineData("2026-99-99 00:00:00 +0000")]
    [InlineData("not-a-date")]
    public void Spotlight_InvalidDates_AreIgnored(string input) =>
        Assert.Null(MacRecentItemsSource.ParseLastUsedDate(input));
    [Theory]
    [InlineData("2026-12-20 12:34:56 +0000")]
    [InlineData(" \"2026-12-20 12:34:56 +0000\"\n")]
    public void Spotlight_LastUsedDate_UsesUtcOffset(string input) =>
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 12, 34, 56, TimeSpan.Zero),
            MacRecentItemsSource.ParseLastUsedDate(input));

    [Fact]
    public async Task Keychain_UsesSeparateArguments_AndHandlesMissingValues()
    {
        var process = new FakeProcess();
        var storage = new MacSecretStorage(process);
        await storage.StoreAsync("a key", "a secret; not a command");
        Assert.Equal(["add-generic-password", "-U", "-s", "WorkOps", "-a", "a key", "-w", "a secret; not a command"],
            process.Calls[0].Arguments);
        process.Result = new(44, "", "");
        Assert.Null(await storage.RetrieveAsync("missing"));
        Assert.False(await storage.ExistsAsync("missing"));
        await storage.DeleteAsync("missing");
        process.Result = new(0, "secret\n", "");
        Assert.Equal("secret", await storage.RetrieveAsync("key"));
        process.Result = new(0, "secret\\n\\n", "");
        Assert.Equal("secret\\n", await storage.RetrieveAsync("key"));
        Assert.True(await storage.ExistsAsync("key"));
        process.Result = new(1, "sensitive output", "sensitive error");
        var exception = await Assert.ThrowsAsync<IOException>(() => storage.RetrieveAsync("key"));
        Assert.DoesNotContain("sensitive", exception.Message);
        await Assert.ThrowsAsync<IOException>(() => storage.StoreAsync("key", "secret"));
        await Assert.ThrowsAsync<IOException>(() => storage.DeleteAsync("key"));
        await Assert.ThrowsAsync<IOException>(() => storage.ExistsAsync("key"));
        await Assert.ThrowsAsync<IOException>(() => storage.ListAsync(""));
    }

    [Fact]
    public void Keychain_Metadata_IsScopedToWorkOpsAndPrefix()
    {
        var dump = """
            keychain: "login"
                "svce"<blob>="WorkOps"
                "acct"<blob>="WinWork:one"
            keychain: "login"
                "svce"<blob>="Another app"
                "acct"<blob>="WinWork:two"
            keychain: "login"
                "svce"<blob>="WorkOps"
                "acct"<blob>="other"
            """;
        Assert.Equal("WinWork:one", Assert.Single(MacSecretStorage.ParseMetadata(dump, "WinWork:")).TargetName);
        Assert.Empty(MacSecretStorage.ParseMetadata("", ""));
    }

    [Fact]
    public async Task Speech_PassesTextViaStdin_AndReplacesVariables()
    {
        var process = new FakeProcess();
        var component = new MacTextToSpeechComponent(process);
        var result = await component.ExecuteAsync(new() { ["name"] = "Ada" }, """{"Text":"-hello {name}"}""");
        Assert.Equal(true, result["Success"]);
        var call = Assert.Single(process.Calls);
        Assert.Equal("/usr/bin/say", call.Executable);
        Assert.Empty(call.Arguments);
        Assert.Equal("-hello Ada", call.Input);
        Assert.Equal(false, (await component.ExecuteAsync(new(), "{}"))["Success"]);
        process.Result = new(1, "", "");
        Assert.Equal(false, (await component.ExecuteAsync(new(), """{"Text":"hello"}"""))["Success"]);
    }

    [Theory]
    [InlineData("https://example.org", LinkType.WebUrl, true)]
    [InlineData("http://example.org/a?b=1", LinkType.WebUrl, true)]
    [InlineData("javascript:alert(1)", LinkType.WebUrl, false)]
    [InlineData("file:///tmp/a", LinkType.WebUrl, false)]
    [InlineData("/Applications/Utilities.app", LinkType.Application, true)]
    [InlineData("relative", LinkType.FilePath, false)]
    [InlineData("C:\\Windows\\test.exe", LinkType.Application, false)]
    [InlineData("/tmp/file", LinkType.Terminal, false)]
    public void Opener_OnlySupportsSafeTargets(string target, LinkType type, bool expected) =>
        Assert.Equal(expected, new MacLinkOpener(new FakeProcess()).ValidateLink(target, type));

    [Fact]
    public async Task Opener_UsesOpenWithoutShell_AndRejectsUnsupportedType()
    {
        var process = new FakeProcess();
        var opener = new MacLinkOpener(process);
        Assert.True(await opener.OpenAsync("https://example.org/?x=;rm", LinkType.WebUrl));
        Assert.Equal(["https://example.org/?x=;rm"], Assert.Single(process.Calls).Arguments);
        Assert.False(await opener.OpenAsync("/tmp/test", LinkType.Terminal));
        Assert.False(opener.CanOpen(LinkType.WindowsStoreApp));
        await Assert.ThrowsAsync<FileNotFoundException>(() => opener.OpenAsync("/no-such-fixture-path", LinkType.FilePath));
        process.Result = new(1, "", "");
        await Assert.ThrowsAsync<IOException>(() => opener.OpenAsync("https://example.org", LinkType.WebUrl));
    }

    [Fact]
    public void BrowserSnapshot_ReadsCopy_LeavesOriginalUnchanged_HandlesMissingAndInvalid()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "History");
        try
        {
            using (var connection = new SqliteConnection($"Data Source={path};Pooling=false"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE urls(url TEXT, title TEXT, last_visit_time INTEGER);
                    INSERT INTO urls VALUES ('https://example.org', 'Example', 13000000000000000);
                    """;
                command.ExecuteNonQuery();
            }
            var original = File.ReadAllBytes(path);
            Assert.Equal("Example", Assert.Single(MacRecentItemsSource.ReadHistorySnapshot(path)).Title);
            Assert.Equal(original, File.ReadAllBytes(path));
            Assert.Empty(MacRecentItemsSource.ReadHistorySnapshot(path + ".missing"));
            File.WriteAllText(path, "not a sqlite database");
            Assert.Empty(MacRecentItemsSource.ReadHistorySnapshot(path));
        }
        finally { Directory.Delete(directory, true); }
    }
}
