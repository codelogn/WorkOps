using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WinWork.Core.Interfaces;
using WinWork.Core.Remote;
using WinWork.Data;
using WinWork.Data.Repositories;
using WinWork.Models;
using Xunit.Abstractions;

namespace WinWork.Core.Tests.Remote;

/// <summary>
/// Two PCs and the real server in apps/web. They run only where WORKOPS_TEST_PYTHON names a Python that has
/// apps/web/requirements.txt installed. WORKOPS_TEST_DATABASE_URL picks a database (it is emptied); the default is a new SQLite file.
/// </summary>
[Collection(nameof(RemoteServerTests))]
public sealed class RemoteServerTests(ITestOutputHelper output)
{
    internal static readonly string? Python = Environment.GetEnvironmentVariable("WORKOPS_TEST_PYTHON");

    [ServerFact]
    public async Task Sync_SecondPcAddsAndRenames_FirstPcGetsBoth()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        await one.Add(new Link { Name = "plan", Url = "https://plan.example" });
        await one.Ok(s => s.FullUploadAsync());
        await two.Ok(s => s.SyncAsync());
        await two.Change("plan", l => l.Name = "plan, renamed on two");
        await two.Add(new Link { Name = "added on two" });
        await two.Ok(s => s.SyncAsync()); await one.Ok(s => s.SyncAsync());
        Assert.Contains("plan, renamed on two", await one.Names()); Assert.Contains("added on two", await one.Names());
        Assert.DoesNotContain("plan", await one.Names());
        Assert.Equal(await one.Names(), await two.Names());
    }

    [ServerFact]
    public async Task Sync_NewItemsWithTheSameNumberOnBothPcs_KeepsBoth()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        await one.Ok(s => s.FullUploadAsync()); await two.Ok(s => s.SyncAsync());
        for (var i = 0; i < 3; i++) { await one.Add(new Link { Name = "one " + i }); await two.Add(new Link { Name = "two " + i }); }
        await one.Ok(s => s.SyncAsync()); await two.Ok(s => s.SyncAsync()); await one.Ok(s => s.SyncAsync());
        foreach (var pc in new[] { one, two })
            Assert.Equal(["one 0", "one 1", "one 2", "two 0", "two 1", "two 2"], (await pc.Names()).Where(n => n.StartsWith("one ") || n.StartsWith("two ")));
        Assert.Equal(await one.Names(), await two.Names());
    }

    [ServerTheory]
    [InlineData(ConflictResolution.KeepServer, "from one")]
    [InlineData(ConflictResolution.KeepClient, "from two")]
    [InlineData(ConflictResolution.SaveAsCopy, "from one|from two (copy)")]
    public async Task Resolve_BothPcsChangedAnItem_EndsTheSameEverywhere(ConflictResolution choice, string expected)
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        await one.Add(new Link { Name = "from start" }); await one.Ok(s => s.FullUploadAsync()); await two.Ok(s => s.SyncAsync());
        await one.Change("from start", l => l.Name = "from one"); await two.Change("from start", l => l.Name = "from two");
        await one.Ok(s => s.SyncAsync());
        var result = await two.Sync.SyncAsync(); Assert.Equal(1, result.ConflictCount);
        await two.Sync.ResolveConflictAsync(Assert.Single(await two.Sync.GetPendingConflictsAsync()), choice);
        await two.Ok(s => s.SyncAsync()); await one.Ok(s => s.SyncAsync());
        Assert.Equal(expected.Split('|'), (await one.Names()).Where(n => n.StartsWith("from ")));
        Assert.Equal(await one.Names(), await two.Names());
        Assert.Empty(await two.Sync.GetPendingConflictsAsync());
    }

    [ServerFact]
    public async Task Sync_FoldersAppsAndNotifications_KeepBelongingTogether()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        await one.Add(new Link { Name = "only here, so numbers differ" });
        await one.Ok(s => s.SyncAsync()); // Without Upload All: a first sync is enough.
        await two.Db(async db =>
        {
            var folder = new Link { Name = "folder", Type = LinkType.Folder }; db.Links.Add(folder); await db.SaveChangesAsync();
            var item = new Link { Name = "item", ParentId = folder.Id, Priority = 2, Notes = "a note", NotesSearchText = "a note", StartAt = new(2027, 1, 2, 3, 4, 5) }; db.Links.Add(item); await db.SaveChangesAsync();
            db.Notifications.Add(new Notification { Title = "about the item", LinkId = item.Id });
            var type = await db.ComponentTypes.FirstAsync(); var app = new App { Name = "app" }; db.Apps.Add(app); await db.SaveChangesAsync();
            var a = new AppStep { AppId = app.Id, ComponentTypeId = type.Id, StepName = "a", StepOrder = 1, Configuration = "{}" }; var b = new AppStep { AppId = app.Id, ComponentTypeId = type.Id, StepName = "b", StepOrder = 2, Configuration = "{}" };
            db.AppSteps.AddRange(a, b); await db.SaveChangesAsync();
            db.StepConnections.Add(new StepConnection { AppId = app.Id, FromStepId = a.Id, ToStepId = b.Id }); await db.SaveChangesAsync();
        });
        await two.Ok(s => s.SyncAsync()); await one.Ok(s => s.SyncAsync());
        await one.Db(async db =>
        {
            var item = await db.Links.Include(l => l.Parent).SingleAsync(l => l.Name == "item");
            Assert.Equal("folder", item.Parent!.Name); Assert.Equal(2, item.Priority); Assert.Equal("a note", item.NotesSearchText); Assert.Equal(new DateTime(2027, 1, 2, 3, 4, 5), item.StartAt);
            Assert.Equal(item.Id, (await db.Notifications.SingleAsync(n => n.Title == "about the item")).LinkId);
            var connection = await db.StepConnections.Include(c => c.FromStep).Include(c => c.ToStep).Include(c => c.App).SingleAsync();
            Assert.Equal(("app", "a", "b"), (connection.App!.Name, connection.FromStep!.StepName, connection.ToStep!.StepName));
        });
        Assert.Equal(await one.Names(), await two.Names());
        // Nothing left to do on either side.
        foreach (var pc in new[] { one, two }) { var again = await pc.Ok(s => s.SyncAsync()); Assert.Equal((0, 0), (again.PushedCount, again.PulledCount)); }
    }

    [ServerFact]
    public async Task Sync_FolderDeletedOnOnePc_ItemPutInItOnTheOtherMovesToTheTop()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        var folder = await one.Add(new Link { Name = "folder", Type = LinkType.Folder }); await one.Add(new Link { Name = "old item", ParentId = folder });
        await one.Ok(s => s.SyncAsync()); await two.Ok(s => s.SyncAsync());
        await one.Delete("old item"); await one.Delete("folder"); await one.Ok(s => s.SyncAsync());
        await two.Db(async db => { db.Links.Add(new Link { Name = "new item", ParentId = (await db.Links.SingleAsync(l => l.Name == "folder")).Id }); await db.SaveChangesAsync(); });
        await two.Ok(s => s.SyncAsync()); await one.Ok(s => s.SyncAsync());
        foreach (var pc in new[] { one, two })
        {
            var names = await pc.Names(); Assert.DoesNotContain("folder", names); Assert.DoesNotContain("old item", names);
            await pc.Db(async db => Assert.Null((await db.Links.SingleAsync(l => l.Name == "new item")).ParentId));
        }
    }

    [ServerTheory]
    [InlineData(ConflictResolution.KeepClient, true)]
    [InlineData(ConflictResolution.KeepServer, false)]
    public async Task Resolve_DeletedOnOnePcAndEditedOnTheOther(ConflictResolution choice, bool stays)
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        await one.Add(new Link { Name = "item" }); await one.Ok(s => s.SyncAsync()); await two.Ok(s => s.SyncAsync());
        await one.Delete("item"); await one.Ok(s => s.SyncAsync());
        await two.Change("item", l => l.Name = "item, edited");
        Assert.Equal(1, (await two.Sync.SyncAsync()).ConflictCount);
        await two.Sync.ResolveConflictAsync(Assert.Single(await two.Sync.GetPendingConflictsAsync()), choice);
        await two.Ok(s => s.SyncAsync()); await one.Ok(s => s.SyncAsync());
        foreach (var pc in new[] { one, two }) Assert.Equal(stays, (await pc.Names()).Contains("item, edited"));
    }

    [ServerFact]
    public async Task Sync_ItemOnlyOpenedOnOnePc_IsNoConflictWithAnEditOrDeletion()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        await one.Add(new Link { Name = "edited" }); await one.Add(new Link { Name = "deleted" });
        await one.Ok(s => s.SyncAsync()); await two.Ok(s => s.SyncAsync());
        foreach (var name in new[] { "edited", "deleted" }) await two.Change(name, l => { l.AccessCount++; l.LastAccessedAt = DateTime.UtcNow; });
        await one.Change("edited", l => l.Name = "edited on one"); await one.Delete("deleted"); await one.Ok(s => s.SyncAsync());
        await two.Ok(s => s.SyncAsync());
        Assert.Contains("edited on one", await two.Names()); Assert.DoesNotContain("deleted", await two.Names());
        Assert.Equal(await one.Names(), await two.Names());
    }

    [ServerFact]
    public async Task Sync_EditWhileAConflictWaits_ReplacesNothing()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        await one.Add(new Link { Name = "from start" }); await one.Ok(s => s.SyncAsync()); await two.Ok(s => s.SyncAsync());
        await one.Change("from start", l => l.Name = "from one"); await two.Change("from start", l => l.Name = "from two");
        await one.Ok(s => s.SyncAsync()); Assert.Equal(1, (await two.Sync.SyncAsync()).ConflictCount);
        await two.Change("from two", l => l.Name = "from two again");
        Assert.Equal(1, (await two.Sync.SyncAsync()).ConflictCount); // Still asked, and now with the newer text.
        Assert.Contains("from two again", Assert.Single(await two.Sync.GetPendingConflictsAsync()).ClientData);
        await one.Ok(s => s.SyncAsync()); Assert.Contains("from one", await one.Names());
    }

    [ServerFact]
    public async Task Sync_ChangesOnTheWebPage_ReachThePcs()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one");
        var folder = await one.Add(new Link { Name = "folder", Type = LinkType.Folder }); await one.Add(new Link { Name = "in folder", ParentId = folder }); await one.Add(new Link { Name = "item", Notes = "old", NotesSearchText = "old" });
        await one.Ok(s => s.SyncAsync());
        var links = (await one.Api.GetJsonAsync("api/links?per_page=500")).Data.GetProperty("links").EnumerateArray().ToDictionary(l => l.GetProperty("name").GetString()!, l => l.GetProperty("id").GetInt32());
        Assert.True((await one.Api.PutAsync<JsonElement>($"api/links/{links["item"]}", new { name = "item, from the web", notes = "new" })).Success);
        Assert.True((await one.Api.DeleteAsync<JsonElement>($"api/links/{links["folder"]}")).Success);
        Assert.True((await one.Api.PostJsonAsync("api/links", new { name = "made on the web", type = 1 })).Success);
        await one.Ok(s => s.SyncAsync());
        var names = await one.Names();
        Assert.Contains("item, from the web", names); Assert.Contains("made on the web", names); Assert.DoesNotContain("folder", names); Assert.DoesNotContain("in folder", names);
        await one.Db(async db => { var item = await db.Links.SingleAsync(l => l.Name == "item, from the web"); Assert.Equal(("new", "new"), (item.Notes, item.NotesSearchText)); });
    }

    [ServerFact]
    public async Task FullUpload_Again_NothingOnTheOtherPcIsLostOrDoubled()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        var folder = await one.Add(new Link { Name = "folder", Type = LinkType.Folder }); await one.Add(new Link { Name = "item", ParentId = folder, Priority = 3 });
        await one.Ok(s => s.FullUploadAsync()); await two.Ok(s => s.SyncAsync());
        await two.Add(new Link { Name = "only on two" }); await two.Ok(s => s.SyncAsync());
        await one.Ok(s => s.FullUploadAsync()); // Before one ever got the item of two.
        await two.Ok(s => s.SyncAsync()); await one.Ok(s => s.SyncAsync());
        Assert.Single(await one.Names(), "only on two"); Assert.Single(await one.Names(), "item"); Assert.Single(await one.Names(), "folder");
        Assert.Equal(await one.Names(), await two.Names());
        await two.Db(async db => Assert.Equal(3, (await db.Links.SingleAsync(l => l.Name == "item")).Priority));
        await two.Change("item", l => l.Priority = null); await two.Ok(s => s.SyncAsync()); await one.Ok(s => s.SyncAsync());
        await one.Db(async db => Assert.Null((await db.Links.SingleAsync(l => l.Name == "item")).Priority));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(two.Folder, "Backups")));
    }

    /// <summary>Older versions dropped the priority on the way through the server, so the PCs disagree about it.</summary>
    [ServerFact]
    public async Task Sync_FirstTimeWithAPriorityOnlyOnePcHas_LinksTheItemAndFillsItIn()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        var folder = await one.Add(new Link { Name = "folder", Type = LinkType.Folder, Priority = 2 });
        await one.Add(new Link { Name = "a", ParentId = folder, Priority = 1 }); await one.Add(new Link { Name = "b" });
        folder = await two.Add(new Link { Name = "folder", Type = LinkType.Folder });
        await two.Add(new Link { Name = "a", ParentId = folder }); await two.Add(new Link { Name = "b", Priority = 3 });
        await one.Ok(s => s.FullUploadAsync());
        await two.Ok(s => s.SyncAsync()); await one.Ok(s => s.SyncAsync()); await two.Ok(s => s.SyncAsync());
        foreach (var pc in new[] { one, two })
            await pc.Db(async db => Assert.Equal(["a 1", "b 3", "folder 2"], (await db.Links.Where(l => l.Name == "a" || l.Name == "b" || l.Name == "folder")
                .OrderBy(l => l.Name).ToListAsync()).Select(l => $"{l.Name} {l.Priority}")));
    }

    [ServerFact]
    public async Task Sync_AnswerGetsLost_NothingIsDoubled()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one");
        await one.Ok(s => s.SyncAsync());
        await one.Add(new Link { Name = "sent twice" });
        one.Network.LoseNextAnswerTo = "sync/push";
        Assert.False((await one.Sync.SyncAsync()).Success);
        await one.Ok(s => s.SyncAsync());
        await using var two = await Pc.Create(server, "two"); await two.Ok(s => s.SyncAsync());
        Assert.Single(await two.Names(), "sent twice");
    }

    [ServerFact]
    public async Task Sync_WhileAnotherPcHoldsTheLock_WaitsAndLosesNothing()
    {
        await using var server = await Server.StartAsync(output);
        await using var one = await Pc.Create(server, "one"); await using var two = await Pc.Create(server, "two");
        await one.Add(new Link { Name = "item" });
        Assert.True((await two.Api.PostJsonAsync("api/sync/lock", new { protocol = 2, client_id = "two" })).Success);
        var result = await one.Sync.SyncAsync(); Assert.False(result.Success); Assert.True(result.LockedByOtherClient);
        await two.Api.DeleteAsync<JsonElement>("api/sync/lock?client_id=two");
        await one.Ok(s => s.SyncAsync()); await two.Ok(s => s.SyncAsync());
        Assert.Contains("item", await two.Names());
    }

    // ---- Set-up ---------------------------------------------------------------------------------------

    internal sealed class Pc : IAsyncDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "workops-remote-" + Guid.NewGuid().ToString("N"));
        private ServiceProvider _services = null!; private IServiceScope _scope = null!; private string _name = "";
        public SyncService Sync { get; private set; } = null!;
        public WinWorkApiClient Api { get; private set; } = null!;
        public string Folder => _folder;
        public Unreliable Network { get; } = new();
        public static async Task<Pc> Create(Server server, string name)
        {
            var pc = new Pc { _name = name }; Directory.CreateDirectory(pc._folder);
            var services = new ServiceCollection();
            services.AddDbContext<WinWorkDbContext>(o => o.UseSqlite("Data Source=" + Path.Combine(pc._folder, "library.db")));
            pc._services = services.BuildServiceProvider(); pc._scope = pc._services.CreateScope();
            await pc.Db(db => DatabaseConfiguration.InitializeDatabaseAsync(db, DatabaseInitOptions.Full)); // With the items every PC starts with.
            pc.Api = new WinWorkApiClient(new HttpClient(pc.Network), NullLogger<WinWorkApiClient>.Instance); pc.Api.SetBaseUrl(server.Url);
            Assert.True(await pc.Api.LoginAsync("admin", "test-password"));
            pc.Sync = new SyncService(pc.Api, new Config(server.Url, "pc-" + name + "-" + Guid.NewGuid().ToString("N")[..6]),
                new SyncTrackingRepository(pc._scope.ServiceProvider.GetRequiredService<WinWorkDbContext>()),
                NullLogger<SyncService>.Instance, pc._services.GetRequiredService<IServiceScopeFactory>());
            return pc;
        }
        public async Task Db(Func<WinWorkDbContext, Task> action)
        { using var scope = _services.CreateScope(); await action(scope.ServiceProvider.GetRequiredService<WinWorkDbContext>()); }
        public async Task<int> Add(Link link) { await Db(async db => { db.Links.Add(link); await db.SaveChangesAsync(); }); return link.Id; }
        public Task Change(string name, Action<Link> change) => Db(async db => { change(await db.Links.SingleAsync(l => l.Name == name)); await db.SaveChangesAsync(); });
        public Task Delete(string name) => Db(async db => { db.Remove(await db.Links.SingleAsync(l => l.Name == name)); await db.SaveChangesAsync(); });
        public async Task<string[]> Names() { string[] names = []; await Db(async db => names = await db.Links.Select(l => l.Name).ToArrayAsync()); return names.Order(StringComparer.Ordinal).ToArray(); }
        public async Task<SyncResult> Ok(Func<SyncService, Task<SyncResult>> sync)
        {
            var result = await sync(Sync);
            Assert.True(result.Success, $"{_name}: " + string.Join("\n", result.Errors));
            Assert.True(result.ConflictCount == 0, $"{_name}: " + string.Join("\n", result.Conflicts.Select(c => $"{c.EntityType}#{c.LocalId} {c.ConflictAction} {c.ServerData}")));
            return result;
        }
        public async ValueTask DisposeAsync()
        {
            _scope.Dispose(); await _services.DisposeAsync(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(_folder, true); } catch (IOException) { }
        }
    }

    /// <summary>The server carries the request out, but its answer never gets back.</summary>
    internal sealed class Unreliable() : DelegatingHandler(new HttpClientHandler())
    {
        public string? LoseNextAnswerTo { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var answer = await base.SendAsync(request, ct);
            if (LoseNextAnswerTo == null || !request.RequestUri!.AbsolutePath.EndsWith(LoseNextAnswerTo)) return answer;
            LoseNextAnswerTo = null; throw new HttpRequestException("The connection was lost.");
        }
    }

    internal sealed class Server : IAsyncDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "workops-server-" + Guid.NewGuid().ToString("N"));
        private Process _process = null!;
        public string Url { get; private set; } = "";
        public static async Task<Server> StartAsync(ITestOutputHelper output)
        {
            var server = new Server(); Directory.CreateDirectory(server._folder);
            var web = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(web, "WinWork.sln"))) web = Path.GetDirectoryName(web) ?? throw new DirectoryNotFoundException("The repository wasn't found.");
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
            var database = Environment.GetEnvironmentVariable("WORKOPS_TEST_DATABASE_URL");
            var start = new ProcessStartInfo(Python!, ["-c", $"""
                import os
                from app import create_app
                from app.config import Config
                from app.database import db
                import app.models
                if {(database != null ? "True" : "False")}:
                    from sqlalchemy import create_engine, MetaData
                    engine = create_engine(Config.SQLALCHEMY_DATABASE_URI); meta = MetaData(); meta.reflect(engine); meta.drop_all(engine)
                for table in db.metadata.tables.values():
                    table.dialect_options['sqlite']['autoincrement'] = True  # Ids are never used again, as on MySQL.
                create_app().run(port={port}, threaded=True)
                """]) { WorkingDirectory = Environment.GetEnvironmentVariable("WORKOPS_TEST_WEB") ?? Path.Combine(web, "apps", "web"), RedirectStandardError = true, RedirectStandardOutput = true };
            start.Environment["DATABASE_URL"] = database ?? "sqlite:///" + Path.Combine(server._folder, "server.db");
            start.Environment["ADMIN_PASSWORD"] = "test-password"; start.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
            server._process = Process.Start(start)!;
            void Log(object _, DataReceivedEventArgs e) { try { if (e.Data != null && !e.Data.Contains(" 200 -")) output.WriteLine("server: " + e.Data); } catch (InvalidOperationException) { } }
            server._process.ErrorDataReceived += Log; server._process.OutputDataReceived += Log;
            server._process.BeginErrorReadLine(); server._process.BeginOutputReadLine();
            server.Url = $"http://127.0.0.1:{port}";
            using var http = new HttpClient();
            for (var i = 0; i < 200; i++)
            {
                try { if ((await http.GetAsync(server.Url + "/api/auth/test-connection")).IsSuccessStatusCode) return server; } catch (HttpRequestException) { }
                if (server._process.HasExited) break;
                await Task.Delay(100);
            }
            await server.DisposeAsync(); throw new InvalidOperationException("The server didn't start.");
        }
        public async ValueTask DisposeAsync()
        {
            if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync(); _process.Dispose();
            try { Directory.Delete(_folder, true); } catch (IOException) { }
        }
    }

    private sealed class Config(string url, string client) : IStorageConfiguration
    {
        public StorageMode CurrentMode => StorageMode.LocalWithSync; public string? ApiBaseUrl => url;
        public string? ApiUsername => null; public string? ApiPassword => null; public string? ClientId => client;
        public bool AutoSyncEnabled => false; public int AutoSyncIntervalSeconds => 300;
        public Task SetModeAsync(StorageMode mode) => Task.CompletedTask;
        public Task SetApiConfigAsync(string baseUrl, string username, string password) => Task.CompletedTask;
        public Task SetAutoSyncAsync(bool enabled, int intervalSeconds = 300) => Task.CompletedTask;
    }
}

[CollectionDefinition(nameof(RemoteServerTests), DisableParallelization = true)]
public sealed class RemoteServerCollection;

internal sealed class ServerFactAttribute : FactAttribute { public ServerFactAttribute() => Skip = ServerTheoryAttribute.Reason; }
internal sealed class ServerTheoryAttribute : TheoryAttribute
{
    internal static readonly string? Reason = RemoteServerTests.Python == null ? "Needs WORKOPS_TEST_PYTHON." : null;
    public ServerTheoryAttribute() => Skip = Reason;
}
