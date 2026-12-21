using System.Net;
using System.Text.Json;
using WinWork.Core.Services;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Tests;

/// <summary>Features that bring the Mac app to parity with Windows: item types, management, import/export.</summary>
public class ParityTests
{
    private static readonly Func<string, bool> NothingInstalled = _ => false;
    private static readonly Func<string, bool> Everything = _ => true;

    [Theory]
    [InlineData("PowerShell", MacShell.Pwsh)][InlineData("pwsh", MacShell.Pwsh)][InlineData("Git Bash", MacShell.Bash)]
    [InlineData("WSL", MacShell.Bash)][InlineData("CMD", MacShell.Default)][InlineData(null, MacShell.Default)]
    [InlineData("zsh", MacShell.Zsh)][InlineData("fish", MacShell.Fish)]
    public void Terminal_MapsWindowsShellNames(string? stored, MacShell expected) =>
        Assert.Equal(expected, MacTerminalLauncher.MapShell(stored));

    [Fact]
    public void Terminal_Script_QuotesCommandAndFolderAsSingleWords()
    {
        var script = MacTerminalLauncher.BuildScript(new("Build it's", MacShell.Default, "/Users/me/My Project", "echo 'hi'; ls"), NothingInstalled);
        Assert.StartsWith("#!/bin/zsh\nrm -f -- \"$0\"\n", script);
        Assert.Contains("cd -- '/Users/me/My Project' || exit 1", script);
        Assert.Contains("printf '\\033]0;%s\\007' 'Build it'\\''s'", script);
        Assert.Contains("exec \"${SHELL:-/bin/zsh}\" -l -c 'echo '\\''hi'\\''; ls; exec \"${SHELL:-/bin/zsh}\" -l'", script);
    }

    [Fact]
    public void Terminal_Script_PwshNotInstalled_ExplainsInsteadOfOpening() =>
        Assert.Contains("not installed", Assert.Throws<FileNotFoundException>(() =>
            MacTerminalLauncher.BuildScript(new("x", MacShell.Pwsh, Command: "Get-Date"), NothingInstalled)).Message);

    [Fact]
    public void Terminal_Script_Pwsh_KeepsSessionOpen() =>
        Assert.Contains("-NoLogo -NoExit -Command 'Get-Date'", MacTerminalLauncher.BuildScript(new("x", MacShell.Pwsh, Command: "Get-Date"), Everything));

    [Fact]
    public void Ssh_Script_UsesPortKeyAndRemoteCommand()
    {
        var script = MacTerminalLauncher.BuildScript(new("web", Command: "uptime", Ssh: new("web.example.com", 2222, "deploy", "/Users/me/.ssh/id")));
        Assert.Contains("exec ssh -p 2222 -i '/Users/me/.ssh/id' -t -- 'deploy@web.example.com' 'uptime; exec \"${SHELL:-/bin/sh}\" -l'", script);
        var plain = MacTerminalLauncher.BuildScript(new("db", Ssh: new("db", 22, "", null)));
        Assert.Contains("exec ssh -- 'db'", plain);
    }

    [Fact]
    public void Ssh_Script_RejectsHostThatLooksLikeAnOption() =>
        Assert.Throws<ArgumentException>(() => MacTerminalLauncher.BuildScript(new("x", Ssh: new("-oProxyCommand=evil", 22, "", null))));

    [Theory]
    [InlineData("win.example.com", 3389, "admin", "rdp://full%20address=s:win.example.com&username=s:admin")]
    [InlineData("10.0.0.5", 3390, "", "rdp://full%20address=s:10.0.0.5:3390")]
    public void Rdp_Url(string host, int port, string user, string expected) =>
        Assert.Equal(expected, MacTerminalLauncher.RdpUrl(new ServerConfig { OS = ServerOS.Windows, Host = host, Port = port, Username = user }));

    [Fact]
    public void TerminalWorkspace_MapsLocalSshAndServerProfiles_SkipsWindowsPaths()
    {
        var config = new TerminalsConfig
        {
            Profiles =
            [
                new() { Name = "api", Order = 1, Mode = TerminalProfileMode.SSH, Ssh = new() { Host = "api", Port = 22, Username = "me", KeyPath = @"C:\keys\id" } },
                new() { Name = "local", Order = 0, Mode = TerminalProfileMode.Local, Local = new() { Shell = LocalShell.Wsl, StartupDirectory = @"C:\src", StartupCommand = "make" } },
                new() { Name = "srv", Order = 2, Mode = TerminalProfileMode.ServerRef, ServerLinkId = 7 },
                new() { Name = "missing", Order = 3, Mode = TerminalProfileMode.ServerRef, ServerLinkId = 8 }
            ]
        };
        var sessions = MacTerminalLauncher.SessionsFor(config, id => id == 7 ? new ServerConfig { Host = "srv", Port = 22, Username = "ops" } : null);
        Assert.Equal(["local", "api", "srv"], sessions.Select(s => s.Title));
        Assert.Equal(MacShell.Bash, sessions[0].Shell);
        Assert.Null(sessions[0].Directory); // A Windows path is not used on the Mac.
        Assert.Equal("make", sessions[0].Command);
        Assert.Null(sessions[1].Ssh!.KeyPath);
        Assert.Equal("ops", sessions[2].Ssh!.User);
    }

    [Fact]
    public async Task Launcher_WritesExecutableOneShotScript_AndOpensChosenApp()
    {
        var dir = Path.Combine(Path.GetTempPath(), "WorkOps-Launch-" + Guid.NewGuid().ToString("N"));
        var process = new FakeProcess();
        try
        {
            Assert.Equal(2, await new MacTerminalLauncher(process, dir).OpenAsync([new("a"), new("b", Command: "ls")], "iTerm"));
            Assert.Equal(2, process.Calls.Count);
            Assert.All(process.Calls, call =>
            {
                Assert.Equal("/usr/bin/open", call.Executable);
                Assert.Equal("-a", call.Arguments[0]); Assert.Equal("iTerm", call.Arguments[1]);
                Assert.EndsWith(".command", call.Arguments[2]);
                Assert.True(File.Exists(call.Arguments[2]));
                if (!OperatingSystem.IsWindows())
                    Assert.True(File.GetUnixFileMode(call.Arguments[2]).HasFlag(UnixFileMode.UserExecute));
            });
            process.Result = new(1, "", "no app");
            await Assert.ThrowsAsync<IOException>(() => new MacTerminalLauncher(process, dir).OpenAsync([new("c")], "Nope"));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Opener_RoutesServerSlideshowAndWebViewTheMacWay()
    {
        var process = new FakeProcess();
        var opener = new MacLinkOpener(process, new MacTerminalLauncher(process, Path.Combine(Path.GetTempPath(), "WorkOps-Op-" + Guid.NewGuid().ToString("N"))));
        await opener.OpenAsync(new Link { Type = LinkType.Server, ServerConfigJson = new ServerConfig { OS = ServerOS.Windows, Host = "pc", Port = 3389 }.ToJson() });
        Assert.Equal("rdp://full%20address=s:pc", process.Calls[^1].Arguments[0]);
        await opener.OpenAsync(new Link { Type = LinkType.Slideshow,
            SlideshowConfigJson = ItemForms.SlideshowJson(null, "https://a.example\nhttps://b.example\nhttps://a.example", 30) });
        Assert.Equal(["https://a.example", "https://b.example"], process.Calls.TakeLast(2).Select(c => c.Arguments[0]));
        Assert.True(await opener.OpenAsync(new Link { Type = LinkType.WebView, Url = "https://c.example" }));
        Assert.Equal("https://c.example", process.Calls[^1].Arguments[0]);
        await opener.OpenAsync(new Link { Type = LinkType.Server, Name = "ssh", ServerConfigJson = new ServerConfig { Host = "box", Port = 22 }.ToJson() });
        Assert.Equal("Terminal", process.Calls[^1].Arguments[1]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => opener.OpenAsync(new Link { Type = LinkType.Server }));
        var raised = false;
        opener.SpreadsheetOpenRequested += (_, _) => raised = true;
        await opener.OpenAsync(new Link { Type = LinkType.Spreadsheet });
        Assert.True(raised);
    }

    [Fact]
    public void Forms_HeadersFormsSlidesTargetsAndDue()
    {
        var headers = ItemForms.ParseHeaders("Accept: application/json\n\n X-Id :  42 ");
        Assert.Equal("Accept: application/json\nX-Id: 42", ItemForms.FormatHeaders(headers));
        Assert.Throws<ArgumentException>(() => ItemForms.ParseHeaders("no colon"));
        Assert.Equal("a=1\nb=x=y", ItemForms.FormatFormFields(ItemForms.ParseFormFields("a=1\nb=x=y")));
        var layout = SlideshowConfig.CreateDefault(SlideshowLayout.FullScreen);
        layout.Panels.Add(new() { Urls = ["https://one"] }); layout.Panels.Add(new() { Urls = ["https://two"] });
        var json = ItemForms.SlideshowJson(layout.ToJson(), "https://new", 12);
        var parsed = SlideshowConfig.FromJson(json)!;
        Assert.Equal(["https://new"], parsed.Panels[0].Urls);
        Assert.Equal(3, parsed.Panels.Count); // The other panels and the layout are kept.
        Assert.Equal(["https://two"], parsed.Panels[2].Urls);
        Assert.Equal(("https://new", 12), ItemForms.SlideshowFields(json));
        Assert.Throws<ArgumentException>(() => ItemForms.SlideshowJson(null, "ftp://x", 5));
        Assert.Null(ItemForms.FolderTargets(true, false, null));
        Assert.Equal("Explorer,PowerShell", ItemForms.FolderTargets(true, true, null));
        Assert.Equal("Git Bash", ItemForms.FolderTargets(false, true, "Explorer,Git Bash"));
        Assert.Equal((true, true), ItemForms.FolderTargetFlags("Explorer,CMD"));
        var due = ItemForms.ParseLocalDue("2027-01-02 09:30");
        Assert.Equal("2027-01-02 09:30", ItemForms.FormatLocalDue(due));
        Assert.Throws<ArgumentException>(() => ItemForms.ParseLocalDue("tomorrow"));
        Assert.Equal("PowerShell", ItemForms.ShellToStore("pwsh", "PowerShell"));
        Assert.Equal("Git Bash", ItemForms.ShellToStore("bash", "PowerShell"));
        Assert.Equal("CMD", ItemForms.ShellToStore("Login shell", null));
        Assert.Equal("zsh", ItemForms.ShellToStore("zsh", "CMD"));
        Assert.Throws<ArgumentException>(() => ItemForms.ParsePositive("0", "Port", 65535));
    }

    [Theory]
    [InlineData("Terminal", true)][InlineData("iTerm", true)][InlineData("Visual Studio Code", true)]
    [InlineData("/Applications/Ghostty.app", true)][InlineData("/bin/sh", false)][InlineData("-a", false)]
    [InlineData("Term;rm", false)][InlineData("", false)]
    public void TerminalApp_Validation(string app, bool valid) => Assert.Equal(valid, MacWorkspace.IsValidTerminalApp(app));

    [Theory]
    [InlineData("PeerSync.ApiKeyHash", true)][InlineData("Ai.OpenAI.ApiKey", true)][InlineData("Remote.Token", true)]
    [InlineData("BackgroundColor", false)][InlineData("Weather.City", false)]
    public void Export_LeavesSecretSettingsOut(string key, bool isPrivate) => Assert.Equal(isPrivate, WorkOpsDataExchange.IsPrivateSettingKey(key));

    private static async Task<MacWorkspace> NewWorkspaceAsync(string directory, FakeProcess? process = null)
    {
        var workspace = new MacWorkspace(Path.Combine(directory, "workops.db"), process ?? new FakeProcess());
        await workspace.InitializeAsync();
        foreach (var seed in (await workspace.ReadLibraryAsync()).Where(l => l.ParentId == null)) await workspace.DeleteAsync(seed.Id);
        return workspace;
    }
    private static string TempDir() => Path.Combine(Path.GetTempPath(), "WorkOps-Parity-" + Guid.NewGuid().ToString("N"));
    private static void Cleanup(string dir) { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    [Fact]
    public async Task Workspace_SavesEveryItemType_ServerPasswordGoesToKeychain()
    {
        var dir = TempDir(); var process = new FakeProcess();
        try
        {
            using var workspace = await NewWorkspaceAsync(dir, process);
            var server = await workspace.SaveItemAsync(new ItemEdit
            {
                Name = "Prod", Type = LinkType.Server, ServerPassword = "s3cret", Tags = "infra",
                ServerConfigJson = new ServerConfig { Host = "prod", Port = 22, Username = "ops", AuthType = SshAuthType.Password }.ToJson()
            });
            var stored = ServerConfig.FromJson(server.ServerConfigJson)!;
            Assert.StartsWith("WorkOps:Server:", stored.CredentialKey);
            var keychain = Assert.Single(process.Calls, c => c.Executable == "/usr/bin/security");
            Assert.Contains("s3cret", keychain.Arguments);
            Assert.DoesNotContain("s3cret", server.ServerConfigJson); // The password never lands in the shared database.
            var edit = ItemEdit.From((await workspace.ReadItemAsync(server.Id))!);
            edit.Name = "Prod 2"; // Password left blank keeps the saved one.
            Assert.Equal(stored.CredentialKey, ServerConfig.FromJson((await workspace.SaveItemAsync(edit)).ServerConfigJson)!.CredentialKey);
            Assert.Single(process.Calls, c => c.Executable == "/usr/bin/security");

            var terminal = await workspace.SaveItemAsync(new ItemEdit { Name = "Logs", Type = LinkType.Terminal, TerminalType = "bash", Command = "tail -f log" });
            Assert.Equal("tail -f log", terminal.Command);
            var todo = await workspace.SaveItemAsync(new ItemEdit { Name = "Ship", Type = LinkType.ToDo, Status = "in progress", Priority = 2, StartAtUtc = DateTime.UtcNow });
            Assert.Equal("In Progress", todo.Status);
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveItemAsync(new ItemEdit { Name = "x", Type = LinkType.WebUrl, Url = "nope" }));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveItemAsync(new ItemEdit { Name = "x", Type = LinkType.Server, ServerConfigJson = "{}" }));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveItemAsync(new ItemEdit { Name = "x", Type = LinkType.EventAutomation }));
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveItemAsync(new ItemEdit { Name = "x", Type = LinkType.Terminal }));
        }
        finally { Cleanup(dir); }
    }

    [Fact]
    public async Task Workspace_DuplicatePasteFavoriteRename_KeepAllData()
    {
        var dir = TempDir();
        try
        {
            using var workspace = await NewWorkspaceAsync(dir);
            var folder = await workspace.SaveItemAsync(new ItemEdit { Name = "Boards", Type = LinkType.Folder });
            var inner = await workspace.SaveItemAsync(new ItemEdit { Name = "Inner", Type = LinkType.Folder, ParentId = folder.Id });
            var board = await workspace.SaveItemAsync(new ItemEdit { Name = "Plan", Type = LinkType.Whiteboard, ParentId = folder.Id, Tags = "q1" });
            await workspace.SaveWhiteboardAsync(board.Id, """{"elements":[{"type":"text","text":"Launch"}]}""", [new() { Text = "do", Done = true }], "dots", "#ffffff");
            var copy = await workspace.DuplicateAsync(folder.Id, null);
            var all = await workspace.ReadLibraryAsync();
            var copiedBoard = all.Single(l => l.ParentId == copy.Id && l.Type == LinkType.Whiteboard);
            Assert.Equal("Boards (Copy)", copy.Name);
            Assert.Contains("Launch", copiedBoard.WhiteboardConfigJson);
            Assert.Contains("Launch", copiedBoard.WhiteboardSearchText);
            Assert.Equal("q1", Assert.Single(all.Single(l => l.Id == board.Id).LinkTags).Tag.Name);
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.PasteAsync(new(folder.Id, true), inner.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.PasteAsync(new(folder.Id, false), inner.Id));
            await workspace.PasteAsync(new(board.Id, true), inner.Id);
            Assert.Equal(inner.Id, (await workspace.ReadItemAsync(board.Id))!.ParentId);
            await workspace.SetFavoriteAsync(board.Id, true);
            await workspace.RenameAsync(board.Id, "  Plan B ");
            var renamed = (await workspace.ReadItemAsync(board.Id))!;
            Assert.True(renamed.IsFavorite); Assert.Equal("Plan B", renamed.Name);
            await workspace.MarkOpenedAsync(board.Id);
            Assert.NotNull((await workspace.ReadItemAsync(board.Id))!.LastAccessedAt);
        }
        finally { Cleanup(dir); }
    }

    [Fact]
    public async Task Workspace_TagsAndHotNavs_Manage()
    {
        var dir = TempDir();
        try
        {
            using var workspace = await NewWorkspaceAsync(dir);
            foreach (var (seedTag, _) in await workspace.ReadTagsAsync()) await workspace.DeleteTagAsync(seedTag.Id);
            var item = await workspace.SaveItemAsync(new ItemEdit { Name = "Docs", Type = LinkType.WebUrl, Url = "https://x.example", Tags = "work" });
            var (tag, uses) = Assert.Single(await workspace.ReadTagsAsync());
            Assert.Equal(1, uses);
            await workspace.SaveTagAsync(tag.Id, "Work stuff", "#FF0000", "renamed");
            Assert.Equal("Work stuff", Assert.Single((await workspace.ReadItemAsync(item.Id))!.LinkTags).Tag.Name);
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveTagAsync(0, "x", "red", null));
            await workspace.DeleteTagAsync(tag.Id);
            Assert.Empty(await workspace.ReadTagsAsync());
            Assert.NotNull(await workspace.ReadItemAsync(item.Id)); // Deleting a tag keeps the item.

            foreach (var seedNav in await workspace.ReadHotNavsAsync()) await workspace.DeleteHotNavAsync(seedNav.Id);
            var a = Directory.CreateDirectory(Path.Combine(dir, "a")).FullName; var b = Directory.CreateDirectory(Path.Combine(dir, "b")).FullName;
            await workspace.SaveHotNavAsync(0, "Code", [a, b, a], 3, false);
            var nav = Assert.Single(await workspace.ReadHotNavsAsync());
            Assert.Equal([a, b], nav.Roots.OrderBy(r => r.SortOrder).Select(r => r.Path));
            await workspace.SaveHotNavAsync(nav.Id, "Code", [b], null, true);
            nav = Assert.Single(await workspace.ReadHotNavsAsync());
            Assert.Equal(b, Assert.Single(nav.Roots).Path); Assert.Null(nav.MaxDepth);
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveHotNavAsync(0, "x", ["relative"], 3, true));
            await workspace.DeleteHotNavAsync(nav.Id);
            Assert.Empty(await workspace.ReadHotNavsAsync());
        }
        finally { Cleanup(dir); }
    }

    [Fact]
    public async Task ExportImport_RoundTripsEveryField_InTheWindowsFormat()
    {
        var dir = TempDir();
        try
        {
            var file = Path.Combine(dir, "export.json");
            using (var source = await NewWorkspaceAsync(Path.Combine(dir, "one")))
            {
                var folder = await source.SaveItemAsync(new ItemEdit { Name = "Ops", Type = LinkType.Folder });
                await source.SaveItemAsync(new ItemEdit { Name = "Prod", Type = LinkType.Server, ParentId = folder.Id, Tags = "infra",
                    ServerConfigJson = new ServerConfig { Host = "prod", Port = 2222 }.ToJson() });
                var sheet = await source.SaveItemAsync(new ItemEdit { Name = "Budget", Type = LinkType.Spreadsheet, ParentId = folder.Id });
                var config = SpreadsheetConfig.CreateDefault();
                config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "Rent" });
                await source.SaveSpreadsheetAsync(sheet.Id, config);
                await source.SetSettingAsync("Weather.City", "Houston");
                await source.SetSettingAsync("Ai.ApiKey", "do-not-export");
                var result = await source.ExportAsync(file);
                Assert.True(result.Links >= 3);
            }
            var json = await File.ReadAllTextAsync(file);
            Assert.DoesNotContain("do-not-export", json);
            using var doc = JsonDocument.Parse(json);
            Assert.Equal("2.0", doc.RootElement.GetProperty("version").GetString());
            Assert.Equal("Server", doc.RootElement.GetProperty("links").EnumerateArray().First(l => l.GetProperty("name").GetString() == "Prod").GetProperty("type").GetString());

            using var target = await NewWorkspaceAsync(Path.Combine(dir, "two"));
            await target.SetSettingAsync("BackupFolder", Path.Combine(dir, "bk"));
            var imported = await target.ImportAsync(file, new WorkOpsImportOptions(CreateContainer: true));
            Assert.Equal(3, imported.Links);
            Assert.StartsWith("📁 Import: export", imported.ContainerName);
            var all = await target.ReadLibraryAsync();
            var container = all.Single(l => l.Name == imported.ContainerName);
            var ops = all.Single(l => l.Name == "Ops");
            Assert.Equal(container.Id, ops.ParentId);
            var prod = all.Single(l => l.Name == "Prod");
            Assert.Equal(ops.Id, prod.ParentId);
            Assert.Equal(2222, ServerConfig.FromJson(prod.ServerConfigJson)!.Port);
            Assert.Equal("infra", Assert.Single(prod.LinkTags).Tag.Name);
            Assert.Equal("Rent", all.Single(l => l.Name == "Budget").SpreadsheetSearchText);
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(dir, "bk"), "winwork_bk_*.db"));
            var again = await target.ImportAsync(file, new WorkOpsImportOptions(CreateContainer: false, RenameDuplicates: true));
            Assert.Contains(await target.ReadLibraryAsync(), l => l.Name == "Prod (2)");
            Assert.Equal(0, again.Settings); // Existing keys are never overwritten.
        }
        finally { Cleanup(dir); }
    }

    [Fact]
    public async Task Import_ChromeBookmarks_KeepFolders_SkipNonWebLinks()
    {
        var dir = TempDir();
        try
        {
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "Bookmarks");
            await File.WriteAllTextAsync(file, """
            {"roots":{"bookmark_bar":{"children":[
              {"type":"folder","name":"Dev","children":[{"type":"url","name":"Docs","url":"https://docs.example"}]},
              {"type":"url","name":"Script","url":"javascript:alert(1)"},
              {"type":"url","name":"Home","url":"https://home.example"}]}}}
            """);
            using var workspace = await NewWorkspaceAsync(Path.Combine(dir, "db"));
            await workspace.SetSettingAsync("BackupFolder", Path.Combine(dir, "bk"));
            var result = await workspace.ImportAsync(file, new WorkOpsImportOptions());
            Assert.Single(Directory.GetFiles(Path.Combine(dir, "bk"), "winwork_bk_*.db")); // Backed up before importing.
            Assert.Equal(3, result.Links);
            var all = await workspace.ReadLibraryAsync();
            var dev = all.Single(l => l.Name == "Dev");
            Assert.Equal(dev.Id, all.Single(l => l.Name == "Docs").ParentId);
            Assert.DoesNotContain(all, l => l.Name == "Script");
        }
        finally { Cleanup(dir); }
    }

    [Fact]
    public async Task Backup_CopiesTheDatabase()
    {
        var dir = TempDir();
        try
        {
            using var workspace = await NewWorkspaceAsync(dir);
            var path = await workspace.BackupAsync(Path.Combine(dir, "backups"));
            Assert.True(File.Exists(path));
            Assert.StartsWith(DatabaseBackupService.BackupFilePrefix, Path.GetFileName(path));
        }
        finally { Cleanup(dir); }
    }

    private sealed class FixedHandler(HttpStatusCode code, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request;
            LastBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(code) { Content = new StringContent(body) };
        }
    }

    [Fact]
    public async Task WebService_SendsLikeWindows_AndStoresTheResponse()
    {
        var dir = TempDir();
        try
        {
            using var workspace = await NewWorkspaceAsync(dir);
            var config = new WebServiceConfig
            {
                Method = "POST", Url = "https://api.example/items", BodyType = HttpBodyType.Json, Body = "{\"a\":1}",
                AuthType = HttpAuthType.Bearer, AuthValue = "tok", Headers = ItemForms.ParseHeaders("X-Trace: 1")
            };
            var item = await workspace.SaveItemAsync(new ItemEdit { Name = "Create", Type = LinkType.WebService, WebServiceConfigJson = config.ToJson() });
            var handler = new FixedHandler(HttpStatusCode.Created, "{\"id\":5}");
            var result = await workspace.RunWebServiceAsync(item.Id, handler);
            Assert.Equal("201 Created", result.LastResponseStatus);
            Assert.Equal("Bearer tok", handler.Last!.Headers.Authorization!.ToString());
            Assert.Equal("1", handler.Last.Headers.GetValues("X-Trace").Single());
            Assert.Equal("{\"a\":1}", handler.LastBody);
            Assert.Contains("\"id\":5", WebServiceConfig.FromJson((await workspace.ReadItemAsync(item.Id))!.WebServiceConfigJson)!.LastResponseBody);
        }
        finally { Cleanup(dir); }
    }

    [Fact]
    public async Task BoardServer_RequiresTokenAndSameOrigin_LoadsAndSavesBoards()
    {
        var dir = TempDir();
        try
        {
            var app = Directory.CreateDirectory(Path.Combine(dir, "app")).FullName;
            await File.WriteAllTextAsync(Path.Combine(app, "index.html"), "<html>excalidraw</html>");
            using var workspace = await NewWorkspaceAsync(Path.Combine(dir, "db"));
            var board = await workspace.SaveItemAsync(new ItemEdit { Name = "Board", Type = LinkType.Whiteboard });
            await using var server = new MacBoardServer(workspace);
            var baseUrl = await server.StartAsync(app);
            Assert.StartsWith("http://127.0.0.1:", baseUrl);
            Assert.EndsWith("#" + server.Token, server.BoardUrl(board.Id));
            using var http = new HttpClient();
            Assert.Contains("excalidraw", await http.GetStringAsync(baseUrl + "/index.html"));
            Assert.Contains("X-WorkOps-Board-Token", await http.GetStringAsync($"{baseUrl}/workops/board/{board.Id}"));
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync($"{baseUrl}/workops/api/board/{board.Id}")).StatusCode);
            HttpRequestMessage Request(HttpMethod method, string path, string? origin = null, string? body = null)
            {
                var r = new HttpRequestMessage(method, baseUrl + path);
                r.Headers.Add("X-WorkOps-Board-Token", server.Token);
                if (origin != null) r.Headers.Add("Origin", origin);
                if (body != null) r.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
                return r;
            }
            var loaded = await http.SendAsync(Request(HttpMethod.Get, $"/workops/api/board/{board.Id}"));
            Assert.Equal(HttpStatusCode.OK, loaded.StatusCode);
            Assert.Contains("\"excalidrawData\":\"{}\"", await loaded.Content.ReadAsStringAsync());
            var change = """{"excalidrawData":"{\"elements\":[{\"type\":\"text\",\"text\":\"Hello\"}]}","checklistItems":[{"text":"a","done":true}],"background":{"pattern":"dots","color":"#fff"}}""";
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Request(HttpMethod.Post, $"/workops/api/board/{board.Id}", "https://evil.example", change))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(Request(HttpMethod.Post, $"/workops/api/board/{board.Id}", baseUrl, change))).StatusCode);
            var saved = (await workspace.ReadItemAsync(board.Id))!;
            Assert.Contains("Hello", saved.WhiteboardSearchText);
            var config = WhiteboardConfig.FromJson(saved.WhiteboardConfigJson)!;
            Assert.Equal("dots", config.BackgroundPattern);
            Assert.True(Assert.Single(config.ChecklistItems).Done);
            var snap = await http.SendAsync(Request(HttpMethod.Post, $"/workops/api/board/{board.Id}/snapshots", body: """{"name":"v1","sceneJson":"{}"}"""));
            Assert.Equal(HttpStatusCode.OK, snap.StatusCode);
            Assert.Single(await workspace.ReadSnapshotsAsync(board.Id));
        }
        finally { Cleanup(dir); }
    }

    [Fact]
    public void Times_Countdown()
    {
        var now = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal("In 1d 2h 3m", Views.TimesWindow.Countdown(now.AddDays(1).AddHours(2).AddMinutes(3), now));
        Assert.Equal("Overdue by 5m 0s", Views.TimesWindow.Countdown(now.AddMinutes(-5), now));
    }

    [Fact]
    public void SheetMatrix_RoundTripsSparseCells()
    {
        var sheet = new SpreadsheetSheet { RowCount = 3, ColumnCount = 2, Cells = [new() { R = 4, C = 3, Value = "far" }, new() { R = 0, C = 0, Value = "a" }] };
        var matrix = Views.SheetMatrix.ToMatrix(sheet);
        Assert.Equal(5, matrix.Count); Assert.Equal(4, matrix[0].Count);
        Assert.True(SpreadsheetMatrixOps.TryMoveRow(matrix, 0, 1));
        Views.SheetMatrix.FromMatrix(sheet, matrix);
        Assert.Equal([(1, 0, "a"), (4, 3, "far")], sheet.Cells.OrderBy(c => c.R).Select(c => (c.R, c.C, c.Value)));
    }
}
