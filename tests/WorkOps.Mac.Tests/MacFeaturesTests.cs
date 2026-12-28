using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WinWork.Core.Interfaces;
using WinWork.Models;
using WorkOps.Mac.Platform;
using WorkOps.Mac.Sync;
using WorkOps.Mac.Views;

namespace WorkOps.Mac.Tests;

/// <summary>Sticky notes, login item, sync status, global search, saved passwords, sharing and the Settings sidebar.</summary>
public class MacFeaturesTests
{
    // ---- Sticky notes -------------------------------------------------------------------------------

    [Theory]
    [InlineData("buy milk", 3, "☐ buy milk", 10)]
    [InlineData("- buy milk", 0, "☐ buy milk", 10)]
    [InlineData("• buy milk", 0, "☐ buy milk", 10)]
    [InlineData("☐ buy milk", 4, "☑ buy milk", 10)]
    [InlineData("☑ buy milk", 0, "☐ buy milk", 10)]
    [InlineData("a\nb\nc", 2, "a\n☐ b\nc", 5)]
    [InlineData("", 0, "☐ ", 2)]
    public void Checklist_TogglesTheCaretLine(string text, int caret, string expected, int expectedCaret) =>
        Assert.Equal((expected, expectedCaret), StickyNotes.ToggleChecklist(text, caret));

    [Fact]
    public void Checklist_EnterContinuesAndAnEmptyItemEndsTheList()
    {
        Assert.Equal(("☐ milk\n☐ ", 9), StickyNotes.ContinueChecklist("☐ milk", 6));
        Assert.Equal(("☑ milk\n☐ ", 9), StickyNotes.ContinueChecklist("☑ milk", 6));
        Assert.Equal(("☐ milk\n", 7), StickyNotes.ContinueChecklist("☐ milk\n☐ ", 9));
        Assert.Null(StickyNotes.ContinueChecklist("plain line", 5));
    }

    [Fact]
    public void Sticky_StateDefaultsMatchWindowsAndValidates()
    {
        var state = StickyNotes.StateOf(new Link { Name = "Note", Type = LinkType.StickyNote });
        Assert.Equal(new StickyNoteState("Note", "#FFFACD", "#333311", "Segoe UI", 14, false), state);
        Assert.Equal("#FFFFD1DC", StickyNotes.Validate(state with { Color = "ffd1dc", Name = "  x  " }).Color);
        Assert.Equal("x", StickyNotes.Validate(state with { Name = "  x  " }).Name);
        Assert.Throws<ArgumentException>(() => StickyNotes.Validate(state with { Name = " " }));
        Assert.Throws<ArgumentException>(() => StickyNotes.Validate(state with { FontColor = "blue" }));
        Assert.Throws<ArgumentException>(() => StickyNotes.Validate(state with { FontSize = 0 }));
        Assert.Equal("Menlo", StickyNotes.MacFont("Consolas"));
        Assert.Equal("Helvetica Neue", StickyNotes.MacFont("Segoe UI"));
        Assert.Equal("Georgia", StickyNotes.MacFont("Georgia"));
        Assert.Equal(7, StickyNotes.PaperColors.Count);
    }

    [AvaloniaFact]
    public async Task StickyWindow_ToolbarSavesStyleAndFollowsChangesMadeElsewhere()
    {
        var directory = TempDir();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var created = await workspace.SaveLinkAsync(new(0, null, "Groceries", LinkType.StickyNote, "", "milk", ""));
            var link = (await workspace.ReadItemAsync(created.Id))!;
            var window = new NoteWindow(workspace, link);
            window.Show();
            Assert.Equal(Color.Parse("#FFFACD"), ((ISolidColorBrush)window.Background!).Color);
            Assert.False(window.Topmost);

            window.PinButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => window.Style.Pinned);
            Assert.True(window.Topmost);
            window.FontBox.SelectedItem = "Georgia";
            await WaitFor(() => window.Style.FontFamily == "Georgia");
            var stored = (await workspace.ReadItemAsync(link.Id))!;
            Assert.True(stored.StickyNotePinned);
            Assert.Equal("Georgia", stored.StickyNoteFontFamily);

            window.Editor.CaretIndex = 4;
            window.ChecklistButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("☐ milk", window.Editor.Text);
            await window.SaveAsync();
            Assert.Equal("☐ milk", (await workspace.ReadItemAsync(link.Id))!.Notes);

            // Another device changed the colour and the text; nothing is being typed, so both apply.
            stored = (await workspace.ReadItemAsync(link.Id))!;
            stored.StickyNoteColor = "#ADD8E6"; stored.Notes = "eggs";
            window.ApplyExternal(stored);
            Assert.Equal(Color.Parse("#ADD8E6"), ((ISolidColorBrush)window.Background!).Color);
            Assert.Equal("eggs", window.Editor.Text);
            // Text still being typed is never replaced by an incoming change.
            window.Editor.Text = "eggs and bread";
            stored.Notes = "remote";
            window.ApplyExternal(stored);
            Assert.Equal("eggs and bread", window.Editor.Text);
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        finally { Cleanup(directory); }
    }

    // ---- Start at login ------------------------------------------------------------------------------

    [Fact]
    public void LoginItem_WritesAndRemovesALaunchAgentThatStartsInTheMenuBar()
    {
        var directory = TempDir();
        try
        {
            var item = new MacLoginItem(directory, "/Applications/WorkOps.app/Contents/MacOS/");
            Assert.False(item.IsEnabled);
            item.SetEnabled(true);
            Assert.True(item.IsEnabled);
            var plist = File.ReadAllText(item.PlistPath);
            Assert.Contains("<string>com.codelogn.workops.login</string>", plist);
            Assert.Contains("<string>/usr/bin/open</string>", plist);
            Assert.Contains("<string>/Applications/WorkOps.app</string>", plist);
            Assert.Contains("<string>--background</string>", plist);
            Assert.Contains("<key>RunAtLoad</key><true/>", plist);
            item.SetEnabled(false);
            Assert.False(item.IsEnabled);
            item.SetEnabled(false); // Already off: no error.
        }
        finally { Cleanup(directory); }
    }

    [Theory]
    [InlineData("/Applications/WorkOps.app/Contents/MacOS/", "/Applications/WorkOps.app")]
    [InlineData("/Users/me/Apps/WorkOps.app/Contents/MacOS", "/Users/me/Apps/WorkOps.app")]
    [InlineData("/Users/me/src/bin/Debug/net9.0/", null)]
    public void LoginItem_FindsTheBundle(string baseDirectory, string? bundle) =>
        Assert.Equal(bundle, MacLoginItem.BundlePath(baseDirectory));

    [Fact]
    public void LoginItem_FollowsAMovedAppButNeverTakesOverAWorkingOne()
    {
        var directory = TempDir();
        try
        {
            string Bundle(string name) => Path.Combine(directory, name, "WorkOps.app");
            MacLoginItem Running(string name) => new(directory, Path.Combine(Bundle(name), "Contents", "MacOS") + "/");
            string? Recorded() => MacLoginItem.RecordedProgram(File.ReadAllText(Running("new & improved").PlistPath));
            Directory.CreateDirectory(Bundle("old"));
            Assert.False(Running("old").RepairIfMoved()); // Off stays off.
            Assert.False(Running("old").IsEnabled);

            Running("old").SetEnabled(true);
            Assert.False(Running("new & improved").RepairIfMoved()); // The recorded copy still exists.
            Assert.Equal(Bundle("old"), Recorded());

            Directory.Delete(Bundle("old"));
            Assert.False(new MacLoginItem(directory, "/dev/build").RepairIfMoved()); // A development run never takes it.
            Assert.False(new MacLoginItem(directory, "/Volumes/WorkOps/WorkOps.app/Contents/MacOS/").RepairIfMoved());
            Assert.Equal(Bundle("old"), Recorded());
            Assert.True(Running("new & improved").RepairIfMoved());
            Assert.Equal(Bundle("new & improved"), Recorded());
            Assert.Contains("--background", File.ReadAllText(Running("old").PlistPath));

            File.WriteAllText(Running("old").PlistPath, "not a plist");
            Directory.CreateDirectory(Bundle("old"));
            Assert.True(Running("old").RepairIfMoved());
            Assert.Equal(Bundle("old"), Recorded());
        }
        finally { Cleanup(directory); }
    }

    [Theory]
    [InlineData("/Volumes/WorkOps/WorkOps.app/Contents/MacOS/", true)]
    [InlineData("/Volumes/WorkOps 1/WorkOps.app/Contents/MacOS/", true)]
    [InlineData("/private/var/folders/x/T/AppTranslocation/1-2/d/WorkOps.app/Contents/MacOS/", true)]
    [InlineData("/Volumes/WorkOpsDisk/WorkOps.app/Contents/MacOS/", false)]
    [InlineData("/Applications/WorkOps.app/Contents/MacOS/", false)]
    [InlineData("/Users/me/src/bin/Debug/net9.0/", false)]
    public void LoginItem_RefusesCopiesThatAreGoneAfterARestart(string baseDirectory, bool temporary)
    {
        Assert.Equal(temporary, MacLoginItem.IsTemporaryLocation(baseDirectory));
        if (!temporary) return;
        var directory = TempDir();
        try
        {
            var item = new MacLoginItem(directory, baseDirectory);
            Assert.Contains("Applications", Assert.Throws<InvalidOperationException>(() => item.SetEnabled(true)).Message);
            Assert.False(item.IsEnabled);
        }
        finally { Cleanup(directory); }
    }

    [AvaloniaFact]
    public async Task Settings_LoginItemThatCannotBeSetUp_DoesNotStayTicked()
    {
        var directory = TempDir();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var settings = new SettingsWindow(workspace, await workspace.ReadPreferencesAsync(), _ => Task.CompletedTask,
                loginItem: new MacLoginItem(directory, "/Volumes/WorkOps/WorkOps.app/Contents/MacOS/"));
            settings.Show();
            Dispatcher.UIThread.RunJobs();
            var login = settings.GetLogicalDescendantsOfType<CheckBox>().Single(c => c.Name == "StartAtLogin");
            login.IsChecked = true;
            Assert.False(login.IsChecked);
            Assert.Contains("Drag WorkOps to Applications", settings.Status.Text);
            settings.Close();
        }
        finally { Cleanup(directory); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartAtLogin_ShowsTheMenuBarIconAndNoWindow_OrTheWindowWhenTheIconIsOff(bool iconEnabled)
    {
        var directory = TempDir();
        try
        {
            var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            await workspace.SetSettingAsync("Mac.Tray.Enabled", iconEnabled ? "true" : "false");
            using var session = Session(workspace, directory);
            await session.Main.Run(session.InitializeAsync);
            Assert.Equal(iconEnabled, session.IsMenuBarIconVisible);
            Assert.Equal(!iconEnabled, session.Main.IsVisible);
            Assert.True(session.Main.IsEnabled);
        }
        finally { Cleanup(directory); }
    }

    [AvaloniaFact]
    public async Task StartAtLogin_StillShowsTheMenuBarIcon_WhenLanSyncCannotStart()
    {
        var directory = TempDir();
        try
        {
            var path = Path.Combine(directory, "workops.db");
            File.WriteAllText(path + ".peer.json", "{ damaged");
            using var session = Session(new MacWorkspace(path, new FakeProcess()), directory);
            await session.Main.Run(session.InitializeAsync);
            Assert.True(session.IsMenuBarIconVisible);
            Assert.False(session.Main.IsVisible);
            Assert.StartsWith("LAN sync could not start", session.Main.Status.Text);
        }
        finally { Cleanup(directory); }
    }

    [AvaloniaFact]
    public async Task StartAtLogin_ShowsTheWindowWithTheReason_WhenTheLibraryCannotOpen()
    {
        var directory = TempDir();
        try
        {
            var path = Path.Combine(directory, "workops.db");
            File.WriteAllText(path, "This is not a SQLite database, so WorkOps cannot open it at login.");
            using var session = Session(new MacWorkspace(path, new FakeProcess()), directory);
            await session.Main.Run(session.InitializeAsync);
            Assert.True(session.Main.IsVisible); // Before, nothing at all showed: no icon and no window.
            Assert.True(session.Main.IsEnabled);
            Assert.False(string.IsNullOrEmpty(session.Main.Status.Text));
        }
        finally { Cleanup(directory); }
    }

    private static MacSession Session(MacWorkspace workspace, string directory) =>
        new(new Avalonia.Controls.ApplicationLifetimes.ClassicDesktopStyleApplicationLifetime(), workspace, new FakeProcess(),
            new MacLoginItem(directory, "/Applications/WorkOps.app/Contents/MacOS/")) { StartHidden = true };

    [Fact]
    public void LoginItem_DevelopmentBuildRunsItsExecutableAndEscapesXml()
    {
        Assert.Equal(["/dev/build/WorkOps.Mac", "--background"], MacLoginItem.ProgramArguments("/dev/build"));
        Assert.Contains("<string>/a &amp; b</string>", MacLoginItem.BuildPlist(["/a & b"]));
        Assert.True(MacLoginItem.IsBackgroundLaunch(["--background"]));
        Assert.False(MacLoginItem.IsBackgroundLaunch(null));
        Assert.False(MacLoginItem.IsBackgroundLaunch(["--other"]));
    }

    // ---- Menu bar sync status ------------------------------------------------------------------------

    [Fact]
    public void SyncStatus_LightAndWording()
    {
        var now = new DateTime(2026, 12, 22, 15, 0, 0, DateTimeKind.Utc);
        Assert.Equal(SyncLight.Off, SyncStatusDisplay.For(false, false, "Not paired", null, now).Light);
        Assert.Equal((SyncLight.Green, "Sharing on the local network"),
            Pick(SyncStatusDisplay.For(false, true, "Not paired", null, now)));
        Assert.Equal((SyncLight.Green, "Last synced just now"),
            Pick(SyncStatusDisplay.For(true, false, "Up to date", now.AddSeconds(-20), now)));
        Assert.Equal((SyncLight.Green, "Last synced 7 minutes ago"),
            Pick(SyncStatusDisplay.For(true, false, "Up to date: sent 1, received 2", now.AddMinutes(-7), now)));
        Assert.Equal((SyncLight.Amber, "Conflicts to review · Last synced 2 minutes ago"),
            Pick(SyncStatusDisplay.For(true, false, "2 conflict(s) to review; nothing new to copy", now.AddMinutes(-2), now)));
        Assert.Equal((SyncLight.Red, "Sync failed · Not synced yet"),
            Pick(SyncStatusDisplay.For(true, false, "Sync failed: host unreachable", null, now)));
        Assert.Equal((SyncLight.Amber, "Waiting for the first sync"),
            Pick(SyncStatusDisplay.For(true, false, "Paired; press Sync now", null, now)));
        Assert.StartsWith("🟢 ", SyncStatusDisplay.For(true, false, "Up to date", now, now).MenuText);
        Assert.Equal((SyncLight.Green, "Last synced 4 days ago"), Pick(SyncStatusDisplay.For(true, false, "Last sync went well", now.AddDays(-4), now)));
        static (SyncLight, string) Pick(SyncStatusDisplay d) => (d.Light, d.Text);
    }

    // ---- Global search ------------------------------------------------------------------------------

    [Fact]
    public void QuickSearch_RanksNameMatchesFirstThenRecentUse()
    {
        var older = DateTime.UtcNow.AddDays(-3);
        Link L(int id, string name, string url = "", DateTime? used = null, LinkType type = LinkType.WebUrl) =>
            new() { Id = id, Name = name, Url = url, Type = type, LastAccessedAt = used };
        var library = new[]
        {
            L(1, "Grafana dashboards", "https://grafana.example"),
            L(2, "Docs", "https://example.org/grafana"),
            L(3, "Grafana", "https://g.example", older),
            L(4, "My grafana notes", "", DateTime.UtcNow),
            L(5, "Unrelated", "https://other.example"),
            L(6, "grafana task", type: LinkType.ToDo),
            L(7, "Grafana folder", type: LinkType.Folder)
        };
        Assert.Equal([3, 1, 7, 4, 2], QuickSearch.Rank(library, "grafana").Select(l => l.Id));
        Assert.Equal([4], QuickSearch.Rank(library, "my notes").Select(l => l.Id));
        Assert.Empty(QuickSearch.Rank(library, "nothing-like-this"));
        Assert.Equal([4, 3], QuickSearch.Rank(library, "  ").Select(l => l.Id)); // Empty box: recently opened.
        Assert.Equal(2, QuickSearch.Rank(library, "grafana", limit: 2).Count);
        Assert.Equal("Website · https://g.example", QuickSearch.Detail(library[2]));
    }

    [AvaloniaFact]
    public async Task SearchWindow_FiltersAndOpensWithTheKeyboard()
    {
        var directory = TempDir();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            await workspace.SaveLinkAsync(new(0, null, "Kibana", LinkType.WebUrl, "https://kibana.example", "", ""));
            await workspace.SaveLinkAsync(new(0, null, "Jenkins", LinkType.WebUrl, "https://ci.example", "", ""));
            var opened = new List<string>();
            var search = new SearchWindow(workspace, link => { opened.Add(link.Name); return Task.CompletedTask; });
            search.Show();
            await search.PrepareAsync();
            search.Query.Text = "jen";
            Dispatcher.UIThread.RunJobs(); // TextChanged is raised on the dispatcher.
            Assert.Equal(["Jenkins"], search.Shown.Select(l => l.Name));
            search.Query.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            await Task.Delay(20); Dispatcher.UIThread.RunJobs();
            Assert.Equal(["Jenkins"], opened);
            Assert.False(search.IsVisible); // Hides after opening, like Spotlight.
            search.Close(); // Closing only hides it, so it opens instantly next time.
        }
        finally { Cleanup(directory); }
    }

    [AvaloniaFact]
    public async Task Preferences_SaveTheSearchShortcutAndRejectADuplicate()
    {
        var directory = TempDir();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var preferences = await workspace.ReadPreferencesAsync();
            Assert.Equal("Cmd+Shift+Space", preferences.SearchShortcut);
            await workspace.SavePreferencesAsync(preferences with { SearchShortcut = "Ctrl+Option+K" });
            Assert.Equal("Ctrl+Option+K", (await workspace.ReadPreferencesAsync()).SearchShortcut);
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SavePreferencesAsync(preferences with { SearchShortcut = preferences.Shortcut }));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SavePreferencesAsync(preferences with { SearchShortcut = "K" }));
        }
        finally { Cleanup(directory); }
    }

    // ---- Saved server passwords ---------------------------------------------------------------------

    [Fact]
    public void Ssh_WithASavedPassword_UsesTheKeychainHelperAndNeverTheSecret()
    {
        var session = new MacTerminalSession("box", Ssh: new MacSshTarget("box.example", 22, "me", null, "WinWork:server:1:password"));
        var script = MacTerminalLauncher.BuildScript(session, askpassPath: "/Users/me/Library/Caches/WorkOps/Launch/workops-askpass");
        Assert.Contains("export SSH_ASKPASS='/Users/me/Library/Caches/WorkOps/Launch/workops-askpass' SSH_ASKPASS_REQUIRE=force WORKOPS_CREDENTIAL_KEY='WinWork:server:1:password'", script);
        Assert.Contains("ssh -- 'me@box.example'", script);
        Assert.DoesNotContain("exec ssh", script); // Runs, then removes the one-shot flag.
        Assert.Contains("rm -f -- \"$WORKOPS_ASKPASS_FLAG\"", script);
        // Without the helper (or without a saved password) ssh simply prompts, as before.
        Assert.Contains("exec ssh -- 'me@box.example'", MacTerminalLauncher.BuildScript(session));
        Assert.Contains("/usr/bin/security find-generic-password -s WorkOps -a \"$WORKOPS_CREDENTIAL_KEY\" -w", MacTerminalLauncher.AskpassScript);
        Assert.StartsWith("#!/bin/sh\n", MacTerminalLauncher.AskpassScript);
    }

    [Fact]
    public void Ssh_ServerAndWorkspaceProfilesCarryTheirCredentialKey()
    {
        var server = new ServerConfig { Host = "h", AuthType = SshAuthType.Password, CredentialKey = "WinWork:server:3:password" };
        Assert.Equal("WinWork:server:3:password", MacTerminalLauncher.ForServer(server).CredentialKey);
        var config = new TerminalsConfig();
        config.Profiles.Add(new TerminalProfile { Name = "p", Mode = TerminalProfileMode.SSH, CredentialKey = "WinWork:terminal:1:p:password",
            Ssh = new SshProfileConfig { Host = "h", AuthType = SshAuthType.Password } });
        Assert.Equal("WinWork:terminal:1:p:password", Assert.Single(MacTerminalLauncher.SessionsFor(config, _ => null)).Ssh!.CredentialKey);
    }

    [Fact]
    public async Task Rdp_WithASavedPassword_OpensWindowsAppAndPutsThePasswordOnTheClipboard()
    {
        var process = new FakeProcess();
        var secrets = new MemorySecrets();
        await secrets.StoreAsync("WinWork:server:5:password", "s3cret");
        var opener = new MacLinkOpener(process, secrets: secrets);
        var link = new Link { Type = LinkType.Server, ServerConfigJson = new ServerConfig
            { OS = ServerOS.Windows, Host = "pc.example", Port = 3389, Username = "me", CredentialKey = "WinWork:server:5:password" }.ToJson() };
        Assert.True(await opener.OpenAsync(link));
        Assert.Equal("/usr/bin/open", process.Calls[0].Executable);
        Assert.DoesNotContain("s3cret", string.Join(' ', process.Calls[0].Arguments));
        Assert.Equal(("/usr/bin/pbcopy", "s3cret"), (process.Calls[1].Executable, process.Calls[1].Input));
        Assert.Contains("clipboard for 60 seconds", opener.Notice);
        Assert.Equal(TimeSpan.FromSeconds(60), MacLinkOpener.ClipboardLifetime);
    }

    [Fact]
    public async Task Rdp_WithoutASavedPassword_LeavesTheClipboardAlone()
    {
        var process = new FakeProcess();
        var opener = new MacLinkOpener(process, secrets: new MemorySecrets());
        var link = new Link { Type = LinkType.Server, ServerConfigJson = new ServerConfig { OS = ServerOS.Windows, Host = "pc" }.ToJson() };
        Assert.True(await opener.OpenAsync(link));
        Assert.DoesNotContain(process.Calls, c => c.Executable == "/usr/bin/pbcopy");
        Assert.Null(opener.Notice);
    }

    // ---- Share menu ---------------------------------------------------------------------------------

    [Fact]
    public void Share_ReadsWorkOpsLinksFromSafariAndShortcuts()
    {
        var page = ShareRequest.FromUri(new Uri("workops://add?url=https%3A%2F%2Fexample.org%2Fdocs%3Fq%3D1&title=Example%20Docs"));
        Assert.Equal(new ShareRequest("Example Docs", "https://example.org/docs?q=1", LinkType.WebUrl), page);
        Assert.Equal("example.org/a", ShareRequest.FromUri(new Uri("workops://add?url=https%3A%2F%2Fexample.org%2Fa%2F"))!.Name);
        var text = ShareRequest.FromUri(new Uri("workops://add?text=Great%20read%20https%3A%2F%2Fnews.example%2Fx"));
        Assert.Equal(new ShareRequest("Great read", "https://news.example/x", LinkType.WebUrl), text);
        Assert.Null(ShareRequest.FromUri(new Uri("workops://add?url=javascript%3Aalert(1)")));
        Assert.Null(ShareRequest.FromUri(new Uri("workops://delete?url=https%3A%2F%2Fexample.org")));
        Assert.Null(ShareRequest.FromUri(new Uri("https://add?url=https%3A%2F%2Fexample.org")));
        // A repeated key can't override the first value.
        Assert.Equal("https://a.example/", ShareRequest.FromUri(new Uri("workops://add?url=https%3A%2F%2Fa.example&url=https%3A%2F%2Fb.example"))!.Target);
    }

    [Fact]
    public void Share_ReadsFinderFilesFoldersAndApps()
    {
        Assert.Equal(new ShareRequest("report.pdf", "/Users/me/report.pdf", LinkType.FilePath),
            ShareRequest.FromPath("/Users/me/report.pdf", null, _ => false));
        Assert.Equal(new ShareRequest("Projects", "/Users/me/Projects", LinkType.FolderPath),
            ShareRequest.FromPath("file:///Users/me/Projects/", null, _ => true));
        Assert.Equal(new ShareRequest("Xcode", "/Applications/Xcode.app", LinkType.Application),
            ShareRequest.FromPath("/Applications/Xcode.app", null, _ => true));
        Assert.Null(ShareRequest.FromPath("relative/path", null, _ => false));
        Assert.Null(ShareRequest.FromPath("/Users/me/../etc/passwd", null, _ => false));
        Assert.Equal(LinkType.FilePath, ShareRequest.FromUri(new Uri("workops://add?file=%2FUsers%2Fme%2Fa.txt"), _ => false)!.Type);
        Assert.StartsWith("javascript:location.href='workops://add?url='", ShareRequest.Bookmarklet);
    }

    [AvaloniaFact]
    public async Task ShareWindow_SavesIntoTheChosenFolderAndRemembersIt()
    {
        var directory = TempDir();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var folder = await workspace.SaveLinkAsync(new(0, null, "Reading", LinkType.Folder, "", "", ""));
            var window = new ShareWindow(workspace, new ShareRequest("Article", "https://example.org/a", LinkType.WebUrl));
            window.Show();
            await window.LoadAsync();
            window.FolderBox.SelectedItem = "Reading";
            window.NameBox.Text = "Good article";
            await window.SaveAsync();
            Assert.Equal(folder.Id, window.Saved!.ParentId);
            var saved = (await workspace.ReadLibraryAsync()).Single(l => l.Name == "Good article");
            Assert.Equal("https://example.org/a", saved.Url);
            var next = new ShareWindow(workspace, new ShareRequest("Next", "https://example.org/b", LinkType.WebUrl));
            await next.LoadAsync();
            Assert.Equal("Reading", next.FolderBox.SelectedItem);
        }
        finally { Cleanup(directory); }
    }

    // ---- Settings sidebar ---------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task Settings_SidebarListsSectionsAndSearchNarrowsThem()
    {
        var directory = TempDir();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var settings = new SettingsWindow(workspace, await workspace.ReadPreferencesAsync(), _ => Task.CompletedTask,
                loginItem: new MacLoginItem(directory, "/Applications/WorkOps.app/Contents/MacOS/"));
            settings.Show();
            Assert.Equal(["General", "Appearance", "Shortcuts", "Widgets & privacy", "Terminal & servers", "Share menu", "LAN sync", "Data"],
                settings.Sections.Select(s => s.Title));
            Assert.Equal("General", settings.SelectedSection?.Title);
            Assert.Equal(["Shortcuts"], SettingsWindow.Filter(settings.Sections, "hotkey").Select(s => s.Title));
            Assert.Equal(["Terminal & servers", "LAN sync"], SettingsWindow.Filter(settings.Sections, "password").Select(s => s.Title));
            settings.SectionSearch.Text = "keychain";
            Dispatcher.UIThread.RunJobs(); // TextChanged is raised on the dispatcher.
            Assert.Equal("Terminal & servers", settings.SelectedSection?.Title);
            settings.SelectSection("Shortcuts"); // Clears a search that hides it.
            Assert.Equal("Shortcuts", settings.SelectedSection?.Title);

            settings.SelectSection("General");
            Dispatcher.UIThread.RunJobs();
            var login = settings.GetLogicalDescendantsOfType<CheckBox>().Single(c => c.Name == "StartAtLogin");
            login.IsChecked = true;
            Assert.True(File.Exists(Path.Combine(directory, MacLoginItem.Label + ".plist")));
            login.IsChecked = false;
            Assert.False(File.Exists(Path.Combine(directory, MacLoginItem.Label + ".plist")));
            settings.Close();
        }
        finally { Cleanup(directory); }
    }

    // ---- LAN discovery help -------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task LanSync_PeriodicRefresh_KeepsThePanelEnabledAndTheLastMessage()
    {
        var directory = TempDir();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var settings = new SettingsWindow(workspace, await workspace.ReadPreferencesAsync(), _ => Task.CompletedTask);
            settings.Show();
            settings.SelectSection("LAN sync");
            settings.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            var panel = settings.GetLogicalDescendantsOfType<PeerSyncPanel>().Single();
            var address = settings.GetLogicalDescendantsOfType<TextBox>().Single(t => t.Name == "PeerAddress");
            var disabled = 0;
            panel.PropertyChanged += (_, e) => { if (e.Property == InputElement.IsEnabledProperty && !panel.IsEnabled) disabled++; };
            address.Text = "192.168.1.2";
            for (var i = 0; i < 3; i++) await panel.RefreshQuietlyAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, disabled); // Turning the panel off would take the focus from the box being typed in.
            Assert.True(address.IsEffectivelyEnabled);
            Assert.Equal("192.168.1.2", address.Text);
            Assert.Contains("Not set up yet", settings.GetLogicalDescendantsOfType<TextBlock>().Single(t => t.Name == "LanHeadline").Text);
            settings.Close();
        }
        finally { Cleanup(directory); }
    }

    [AvaloniaFact]
    public async Task LanSync_PairingQuestion_ShowsTheCode_AndClosingItMeansNo()
    {
        var directory = TempDir();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var request = new WinWork.Core.PeerSync.PeerPairingRequest("id", "device", "Office PC", "win-x64", "192.168.1.9", "048213");
            var window = new LanPairingWindow(workspace.PeerSync.Manager, request);
            window.Show(); Dispatcher.UIThread.RunJobs();
            var words = window.GetLogicalDescendantsOfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Assert.Contains("048 213", words);
            Assert.Contains("Office PC wants to pair", words);
            Assert.Contains("Windows PC at 192.168.1.9", words);
            window.Close(); Dispatcher.UIThread.RunJobs();
            Assert.Empty(await workspace.PeerSync.Manager.GetDevicesAsync());
        }
        finally { Cleanup(directory); }
    }

    [Fact]
    public void LanSync_NotFoundHelp_NamesTheUsualBlockers()
    {
        Assert.Contains("Share on local network", WinWork.Core.PeerSync.LanSyncText.NothingFound);
        Assert.Contains("Windows Firewall", PeerSyncPanel.MacPermissionHelp);
        Assert.Contains("Private", PeerSyncPanel.MacPermissionHelp);
        Assert.Contains("Local Network", PeerSyncPanel.MacPermissionHelp);
    }

    [AvaloniaFact]
    public async Task LanSync_PageHasTheThreeSteps_AndNoKeysOrFingerprints()
    {
        var directory = TempDir();
        try
        {
            using var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess());
            await workspace.InitializeAsync();
            var settings = new SettingsWindow(workspace, await workspace.ReadPreferencesAsync(), _ => Task.CompletedTask);
            settings.Show();
            settings.SelectSection("LAN sync");
            settings.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            Assert.Contains(settings.GetLogicalDescendantsOfType<TextBox>(), t => t.Name == "PeerAddress");
            var buttons = settings.GetLogicalDescendantsOfType<Button>().Select(b => b.Content as string).ToArray();
            foreach (var label in new[] { "Find devices", "Test connection", "Pair", "Sync now" }) Assert.Contains(label, buttons);
            var words = settings.GetLogicalDescendantsOfType<PeerSyncPanel>().Single().GetLogicalDescendantsOfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            foreach (var step in new[] { "1. Test the connection", "2. Pair", "3. Sync" }) Assert.Contains(step, words);
            Assert.DoesNotContain(words, w => w.Contains("fingerprint", StringComparison.OrdinalIgnoreCase) || w.Contains("API key", StringComparison.OrdinalIgnoreCase));
            settings.Close();
        }
        finally { Cleanup(directory); }
    }

    // ---- helpers ------------------------------------------------------------------------------------

    private static string TempDir()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Features-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void Cleanup(string directory)
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
        Assert.True(condition());
    }

    private sealed class MemorySecrets : ISecretStorage
    {
        private readonly Dictionary<string, string> _values = new();
        public Task StoreAsync(string key, string secret) { _values[key] = secret; return Task.CompletedTask; }
        public Task<string?> RetrieveAsync(string key) => Task.FromResult(_values.TryGetValue(key, out var v) ? v : null);
        public Task DeleteAsync(string key) { _values.Remove(key); return Task.CompletedTask; }
        public Task<bool> ExistsAsync(string key) => Task.FromResult(_values.ContainsKey(key));
        public Task<IReadOnlyList<CredentialMetadata>> ListAsync(string targetNamePrefix) => Task.FromResult<IReadOnlyList<CredentialMetadata>>([]);
    }
}

internal static class LogicalExtensions
{
    public static IEnumerable<T> GetLogicalDescendantsOfType<T>(this Avalonia.LogicalTree.ILogical root) where T : class =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(root).OfType<T>();
}

public class MacFirstRunTests
{
    [Theory]
    [InlineData(@"C:\Users\Public\Documents", "/Users/me/Documents")]
    [InlineData(@"C:\ProgramData", "/Applications")]
    [InlineData(@"C:\Users\Public\Documents\Work", null)]
    [InlineData("/Users/me/Projects", null)]
    [InlineData(null, null)]
    public void MacPathFor_OnlyRewritesTheExactSeeds(string? path, string? expected) =>
        Assert.Equal(expected, MacFirstRun.MacPathFor(path, "/Users/me"));

    [Fact]
    public async Task NewMacLibrary_HotNavsPointAtMacFolders_AndTheSampleOfferIsMadeOnce()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-FirstRun-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess()))
            {
                await workspace.InitializeAsync();
                var roots = (await workspace.ReadHotNavsAsync()).SelectMany(n => n.Roots).Select(r => r.Path).ToArray();
                Assert.DoesNotContain(roots, p => p.StartsWith("C:", StringComparison.Ordinal));
                Assert.Contains("/Applications", roots);
                Assert.Contains(roots, p => p.EndsWith("/Documents", StringComparison.Ordinal));

                Assert.True(await workspace.TakeSampleDataOfferAsync());
                Assert.False(await workspace.TakeSampleDataOfferAsync()); // Asked once per library.
                await workspace.AddMacSampleDataAsync();
                var library = await workspace.ReadLibraryAsync();
                var sample = library.Single(l => l.Name.Contains("Sample Data"));
                var calculator = library.Single(l => l.ParentId == sample.Id && l.Type == LinkType.Application);
                Assert.Equal("/System/Applications/Calculator.app", calculator.Url);
            }
            // A Hot Nav the user changed, or a library that syncs, is left alone on the next start.
            using (var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), new FakeProcess()))
            {
                await workspace.InitializeAsync();
                Assert.Equal(2, (await workspace.ReadHotNavsAsync()).SelectMany(n => n.Roots).Count());
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task SyncedLibrary_KeepsSharedHotNavs()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-FirstRun-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "workops.db");
        try
        {
            var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<WinWork.Data.WinWorkDbContext>()
                .UseSqlite("Data Source=" + path).Options;
            await using (var db = new WinWork.Data.WinWorkDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                Assert.Equal(0, await MacFirstRun.ApplyAsync(db, paired: true, home: "/Users/me"));
                Assert.Contains(db.HotNavRoots, r => r.Path == MacFirstRun.WindowsDocuments);
                Assert.Equal(2, await MacFirstRun.ApplyAsync(db, paired: false, home: "/Users/me"));
                Assert.Equal(0, await MacFirstRun.ApplyAsync(db, paired: false, home: "/Users/me")); // Idempotent.
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
