using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WinWork.Core.Interfaces;
using WinWork.Core.PeerSync;
using WinWork.Core.Remote;
using WinWork.Data;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.PeerSync;

public sealed class PeerSyncIntegrationTests
{
    [Fact]
    public async Task Pull_UpdatedLink_UsesOriginUpdatedTimeAndPreservesCreated()
    {
        await using var pair = await Pair.Create();
        var created = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var updated = new DateTime(2026, 12, 20, 9, 12, 0, DateTimeKind.Utc);
        var id = await pair.HostWrite(db =>
        {
            var link = new Link { Name = "timestamp", CreatedAt = created, UpdatedAt = created };
            db.Links.Add(link); return link;
        });
        Assert.True((await pair.Sync.PullChangesAsync()).Success);
        await pair.HostChange(id, l => { l.Name = "timestamp-edited"; l.UpdatedAt = updated; });
        Assert.True((await pair.Sync.PullChangesAsync()).Success);
        using var scope = pair.Client.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
        var actual = await db.Links.SingleAsync(l => l.Name == "timestamp-edited");
        Assert.Equal(created, actual.CreatedAt);
        Assert.Equal(updated, actual.UpdatedAt);
    }

    [Fact]
    public async Task Sync_TwoSqliteInstances_CreateUpdateDeleteBothDirectionsAndResolveConflict()
    {
        await using var pair = await Pair.Create();
        var hostId = await pair.HostWrite(db => { var l = new Link { Name = "host-created", Url = "https://host.example" }; db.Links.Add(l); return l; });
        var localId = await pair.ClientWrite(db => { var l = new Link { Name = "client-created", Url = "https://client.example" }; db.Links.Add(l); return l; });
        Assert.Equal(hostId, localId); // Deliberate integer-ID collision across independent DBs.
        var first = await pair.Sync.SyncAsync(); Assert.True(first.Success, string.Join("\n", first.Errors));
        Assert.Contains("host-created", await pair.Names(pair.Client)); Assert.Contains("client-created", await pair.Names(pair.Host));
        await pair.HostChange(hostId, l => l.Name = "host-updated");
        await pair.ClientChange(localId, l => l.Name = "client-updated");
        var second = await pair.Sync.SyncAsync(); Assert.True(second.Success, string.Join("\n", second.Errors));
        Assert.Contains("host-updated", await pair.Names(pair.Client)); Assert.Contains("client-updated", await pair.Names(pair.Host));
        var pulledId = await pair.ClientId("host-updated");
        await pair.HostChange(hostId, l => l.Name = "host-conflict");
        await pair.ClientChange(pulledId, l => l.Name = "local-conflict");
        var conflictResult = await pair.Sync.PushChangesAsync(); Assert.Equal(1, conflictResult.ConflictCount);
        var conflict = Assert.Single(await pair.Sync.GetPendingConflictsAsync());
        await pair.Sync.ResolveConflictAsync(conflict, ConflictResolution.KeepServer);
        Assert.Contains("host-conflict", await pair.Names(pair.Client)); Assert.DoesNotContain("local-conflict", await pair.Names(pair.Client));
        await pair.HostDelete(hostId); await pair.ClientDelete(localId);
        var deletion = await pair.Sync.SyncAsync(); Assert.True(deletion.Success, string.Join("\n", deletion.Errors));
        Assert.DoesNotContain("host-conflict", await pair.Names(pair.Client)); Assert.DoesNotContain("client-updated", await pair.Names(pair.Host));
    }
    [Fact]
    public async Task Sync_PushAcknowledgementDoesNotSkipOlderUnseenHostChange()
    {
        await using var pair = await Pair.Create();
        await pair.HostWrite(db => { var l = new Link { Name = "older-unseen-host" }; db.Links.Add(l); return l; });
        await pair.ClientWrite(db => { var l = new Link { Name = "newer-client-push" }; db.Links.Add(l); return l; });
        var result = await pair.Sync.SyncAsync(); Assert.True(result.Success, string.Join("\n", result.Errors));
        Assert.Contains("older-unseen-host", await pair.Names(pair.Client));
    }
    [Fact]
    public async Task Sync_KeepClientRebasesBeforeNextPush()
    {
        await using var pair = await Pair.Create();
        var id = await pair.HostWrite(db => { var l = new Link { Name = "original" }; db.Links.Add(l); return l; });
        Assert.True((await pair.Sync.PullChangesAsync()).Success);
        await pair.HostChange(id, l => l.Name = "server-edit");
        await pair.ClientChange(await pair.ClientId("original"), l => l.Name = "client-wins");
        Assert.Equal(1, (await pair.Sync.PushChangesAsync()).ConflictCount);
        await pair.Sync.ResolveConflictAsync(Assert.Single(await pair.Sync.GetPendingConflictsAsync()), ConflictResolution.KeepClient);
        var result = await pair.Sync.SyncAsync(); Assert.True(result.Success, string.Join("\n", result.Errors)); Assert.Equal(0, result.ConflictCount);
        Assert.Contains("client-wins", await pair.Names(pair.Host));
    }
    [Fact]
    public async Task Sync_HostDeletionConflictsThenKeepServerDeletesLocalCopy()
    {
        await using var pair = await Pair.Create();
        var id = await pair.HostWrite(db => { var l = new Link { Name = "delete-me" }; db.Links.Add(l); return l; });
        Assert.True((await pair.Sync.PullChangesAsync()).Success);
        await pair.ClientChange(await pair.ClientId("delete-me"), l => l.Name = "offline-edit"); await pair.HostDelete(id);
        Assert.Equal(1, (await pair.Sync.PushChangesAsync()).ConflictCount);
        await pair.Sync.ResolveConflictAsync(Assert.Single(await pair.Sync.GetPendingConflictsAsync()), ConflictResolution.KeepServer);
        Assert.DoesNotContain("offline-edit", await pair.Names(pair.Client));
    }
    [Fact]
    public async Task Sync_ParentChildIdsAreRemappedBothDirections()
    {
        await using var pair = await Pair.Create();
        var hostParent = await pair.HostWrite(db => { var l = new Link { Name = "host-parent", Type = LinkType.Folder }; db.Links.Add(l); return l; });
        await pair.HostWrite(db => { var l = new Link { Name = "host-child", ParentId = hostParent }; db.Links.Add(l); return l; });
        var clientParent = await pair.ClientWrite(db => { var l = new Link { Name = "client-parent", Type = LinkType.Folder }; db.Links.Add(l); return l; });
        await pair.ClientWrite(db => { var l = new Link { Name = "client-child", ParentId = clientParent }; db.Links.Add(l); return l; });
        var result = await pair.Sync.SyncAsync(); Assert.True(result.Success, string.Join("\n", result.Errors));
        foreach (var provider in new[] { pair.Host, pair.Client })
        {
            using var scope = provider.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
            foreach (var prefix in new[] { "host", "client" })
            { var parent = await db.Links.SingleAsync(l => l.Name == prefix + "-parent"); var child = await db.Links.SingleAsync(l => l.Name == prefix + "-child"); Assert.Equal(parent.Id, child.ParentId); }
        }
    }
    [Fact]
    public async Task Version_HostLocalSynchronousAndAsyncEditsAndDeletesBumpAtomically()
    {
        await using var pair = await Pair.Create();
        var id = await pair.HostWrite(db => { var l = new Link { Name = "versioned" }; db.Links.Add(l); return l; });
        var first = await pair.Version(id);
        using (var scope = pair.Host.CreateScope())
        { var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); var l = await db.Links.FindAsync(id); l!.Name = "sync-save"; db.SaveChanges(); }
        var second = await pair.Version(id); Assert.True(second > first);
        await pair.HostChange(id, l => l.Name = "async-save"); var third = await pair.Version(id); Assert.True(third > second);
        await pair.HostDelete(id); Assert.True(await pair.Version(id) > third);
    }
    [Fact]
    public async Task Version_RolledBackWriteDoesNotPublishVersion()
    {
        await using var pair = await Pair.Create();
        var id = await pair.HostWrite(db => { var l = new Link { Name = "before" }; db.Links.Add(l); return l; });
        var before = await pair.Version(id);
        using (var scope = pair.Host.CreateScope())
        { var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); using var tx = await db.Database.BeginTransactionAsync(); (await db.Links.FindAsync(id))!.Name = "rollback"; await db.SaveChangesAsync(); await tx.RollbackAsync(); }
        Assert.Equal(before, await pair.Version(id));
    }
    [Fact]
    public async Task Schema_RepeatedBootstrapDoesNotBumpExistingVersions()
    {
        await using var pair = await Pair.Create();
        var before = await pair.Version(1);
        using var scope = pair.Host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); await PeerSyncSchema.EnsureAsync(db);
        Assert.True(before > 0); Assert.Equal(before, await pair.Version(1));
    }
    [Fact]
    public async Task Hello_UnauthenticatedPayloadContainsOnlyPublicIdentityAndDataNeedsKey()
    {
        await using var pair = await Pair.Create();
        using var client = new HttpClient(PeerCertificatePin.CreateHandler(pair.Fingerprint)) { BaseAddress = new Uri(pair.Url) };
        var hello = await client.GetFromJsonAsync<JsonElement>("/api/peer/hello");
        Assert.Equal(new[] { "app_version", "cert_fingerprint", "instance_id", "instance_name", "platform" }, hello.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/sync/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/peer/status")).StatusCode);
        client.DefaultRequestHeaders.Add("Origin", "https://untrusted.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/peer/hello")).StatusCode);
    }
    [Fact]
    public async Task Lock_OtherClientBlockedAndHeartbeatAndReleaseWork()
    {
        await using var pair = await Pair.Create();
        var a = await pair.Api.PostJsonAsync("api/sync/lock", new { client_id = "a", ttl_seconds = 60 }); Assert.True(a.Success);
        var b = await pair.Api.PostJsonAsync("api/sync/lock", new { client_id = "b", ttl_seconds = 60 }); Assert.Equal(409, b.StatusCode);
        Assert.True((await pair.Api.PostJsonAsync("api/sync/lock/heartbeat", new { client_id = "a" })).Success);
        Assert.Equal(409, (await pair.Api.PostJsonAsync("api/sync/push", new { client_id = "b", changes = Array.Empty<object>() })).StatusCode);
        Assert.True((await pair.Api.DeleteAsync<JsonElement>("api/sync/lock?client_id=a")).Success);
        Assert.True((await pair.Api.PostJsonAsync("api/sync/lock", new { client_id = "b" })).Success);
    }
    [Fact]
    public async Task Sync_MachineLocalPeerSettingsNeverLeaveHost()
    {
        await using var pair = await Pair.Create();
        using (var scope = pair.Host.CreateScope())
        { var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); db.AppSettings.Add(new AppSettings { Key = "PeerSync.ApiKeyHash", Value = "not-for-wire" }); await db.SaveChangesAsync(); }
        var response = await pair.Api.PostJsonAsync("api/sync/pull", new { client_id = "test", last_sync_versions = new { } });
        Assert.True(response.Success); Assert.DoesNotContain("not-for-wire", response.Data.GetRawText()); Assert.DoesNotContain("PeerSync.ApiKeyHash", response.Data.GetRawText());
    }
    [Fact]
    public async Task Sync_MergeAppliesResolvedDataToBothDatabases()
    {
        await using var pair = await Pair.Create();
        var id = await pair.HostWrite(db => { var l = new Link { Name = "merge-original" }; db.Links.Add(l); return l; });
        Assert.True((await pair.Sync.PullChangesAsync()).Success);
        await pair.HostChange(id, l => l.Name = "merge-host");
        await pair.ClientChange(await pair.ClientId("merge-original"), l => l.Name = "merge-client");
        Assert.Equal(1, (await pair.Sync.PushChangesAsync()).ConflictCount);
        await pair.Sync.ResolveConflictAsync(Assert.Single(await pair.Sync.GetPendingConflictsAsync()), ConflictResolution.Merge, new { name = "merged-result" });
        Assert.Contains("merged-result", await pair.Names(pair.Host)); Assert.Contains("merged-result", await pair.Names(pair.Client));
    }
    [Fact]
    public async Task Host_FiveFailedKeysThrottleFurtherRequests()
    {
        await using var pair = await Pair.Create();
        using var bad = new HttpClient(PeerCertificatePin.CreateHandler(pair.Fingerprint)) { BaseAddress = new Uri(pair.Url) };
        bad.DefaultRequestHeaders.Add("X-WorkOps-Api-Key", "wrong-key");
        for (int i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await bad.GetAsync("/api/sync/status")).StatusCode);
        Assert.Equal(429, (await pair.Api.GetJsonAsync("api/sync/status")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bad.GetAsync("/api/peer/hello")).StatusCode);
    }
    [Fact]
    public async Task Client_ChangedCertificateReturnsClearRefusal()
    {
        await using var pair = await Pair.Create();
        using var http = new HttpClient(PeerCertificatePin.CreateHandler(new string('0', 64)));
        var client = new WinWorkApiClient(http, NullLogger<WinWorkApiClient>.Instance); client.SetBaseUrl(pair.Url); client.SetApiKey("must-not-send");
        var response = await client.GetJsonAsync("api/sync/status");
        Assert.False(response.Success); Assert.Contains("certificate changed", response.Error, StringComparison.OrdinalIgnoreCase);
    }
    [Fact]
    public async Task Host_StopClosesListener()
    {
        await using var pair = await Pair.Create();
        var url = pair.Url;
        await pair.StopHost();
        // Windows retries a refused localhost connect for ~2s before failing, so allow longer than that.
        using var http = new HttpClient(PeerCertificatePin.CreateHandler(pair.Fingerprint)) { Timeout = TimeSpan.FromSeconds(15) };
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync(url + "/api/peer/hello"));
    }
    [Theory]
    [InlineData("127.0.0.1", true)] [InlineData("192.168.1.8", true)] [InlineData("10.2.3.4", true)]
    [InlineData("172.31.4.5", true)] [InlineData("172.32.4.5", false)] [InlineData("8.8.8.8", false)]
    [InlineData("169.254.4.5", true)] [InlineData("::1", true)] [InlineData("fd00::1", true)] [InlineData("2001:4860:4860::8888", false)]
    public void NetworkGuard_OnlyLocalAddressRangesAllowed(string address, bool allowed) => Assert.Equal(allowed, PeerSyncHost.IsLocalNetwork(IPAddress.Parse(address)));

    private sealed class Pair : IAsyncDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "workops-peer-" + Guid.NewGuid().ToString("N"));
        public ServiceProvider Host { get; private set; } = null!; public ServiceProvider Client { get; private set; } = null!;
        private PeerSyncHost _host = null!; private X509Certificate2 _cert = null!; private HttpClient _http = null!; private IServiceScope _scope = null!;
        public string Fingerprint => PeerCertificatePin.GetFingerprint(_cert); public string Url => _host.BaseUrl!;
        public SyncService Sync { get; private set; } = null!; public WinWorkApiClient Api { get; private set; } = null!;
        public static async Task<Pair> Create()
        {
            var p = new Pair(); Directory.CreateDirectory(p._directory);
            p.Host = await CreateDb(Path.Combine(p._directory, "host.db")); p.Client = await CreateDb(Path.Combine(p._directory, "client.db"));
            p._cert = new PeerCertificateStore(Path.Combine(p._directory, "cert")).LoadOrCreate();
            var key = PeerApiKey.Generate();
            p._host = new PeerSyncHost(new PeerSyncStore(p.Host.GetRequiredService<IServiceScopeFactory>()));
            await p._host.StartAsync(0, PeerApiKey.Hash(key), new PeerHello("integration-host", "host-test", "test", "portable", p.Fingerprint), p._cert, loopbackOnly: true);
            p._http = new HttpClient(PeerCertificatePin.CreateHandler(p.Fingerprint)); p.Api = new WinWorkApiClient(p._http, NullLogger<WinWorkApiClient>.Instance); p.Api.SetBaseUrl(p.Url); p.Api.SetApiKey(key);
            p._scope = p.Client.CreateScope();
            p.Sync = new SyncService(p.Api, new Config(p.Url), new SyncTrackingRepository(p._scope.ServiceProvider.GetRequiredService<WinWorkDbContext>()), NullLogger<SyncService>.Instance, p.Client.GetRequiredService<IServiceScopeFactory>());
            return p;
        }
        private static async Task<ServiceProvider> CreateDb(string path)
        {
            var services = new ServiceCollection(); services.AddDbContext<WinWorkDbContext>(o => o.UseSqlite("Data Source=" + path)); var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); await db.Database.EnsureCreatedAsync(); await PeerSyncSchema.EnsureAsync(db); return provider;
        }
        public Task<int> HostWrite(Func<WinWorkDbContext, Link> add) => Write(Host, add);
        public Task<int> ClientWrite(Func<WinWorkDbContext, Link> add) => Write(Client, add);
        private static async Task<int> Write(ServiceProvider provider, Func<WinWorkDbContext, Link> add)
        { using var scope = provider.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); var entity = add(db); await db.SaveChangesAsync(); return entity.Id; }
        public Task HostChange(int id, Action<Link> change) => Change(Host, id, change); public Task ClientChange(int id, Action<Link> change) => Change(Client, id, change);
        private static async Task Change(ServiceProvider p, int id, Action<Link> change)
        { using var scope = p.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); change((await db.Links.FindAsync(id))!); await db.SaveChangesAsync(); }
        public Task HostDelete(int id) => Delete(Host, id); public Task ClientDelete(int id) => Delete(Client, id);
        private static async Task Delete(ServiceProvider p, int id)
        { using var scope = p.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); db.Links.Remove((await db.Links.FindAsync(id))!); await db.SaveChangesAsync(); }
        public async Task<string[]> Names(ServiceProvider p) { using var scope = p.CreateScope(); return await scope.ServiceProvider.GetRequiredService<WinWorkDbContext>().Links.Select(l => l.Name).ToArrayAsync(); }
        public async Task<int> ClientId(string name) { using var scope = Client.CreateScope(); return await scope.ServiceProvider.GetRequiredService<WinWorkDbContext>().Links.Where(l => l.Name == name).Select(l => l.Id).SingleAsync(); }
        public Task StopHost() => _host.StopAsync();
        public async Task<long> Version(int id)
        {
            using var scope = Host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); await db.Database.OpenConnectionAsync();
            using var cmd = db.Database.GetDbConnection().CreateCommand(); cmd.CommandText = "SELECT Version FROM PeerSyncVersions WHERE EntityType='link' AND EntityId=" + id; return Convert.ToInt64(await cmd.ExecuteScalarAsync());
        }
        public async ValueTask DisposeAsync()
        { Sync.StopAutoSync(); await _host.DisposeAsync(); _http.Dispose(); _scope.Dispose(); await Host.DisposeAsync(); await Client.DisposeAsync(); _cert.Dispose(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(_directory, true); }
    }
    private sealed class Config(string url) : IStorageConfiguration
    {
        public bool UsePeerSync => true; public StorageMode CurrentMode => StorageMode.LocalWithSync; public string? ApiBaseUrl => url;
        public string? ApiUsername => null; public string? ApiPassword => null; public string? ClientId => "integration-client";
        public bool AutoSyncEnabled => false; public int AutoSyncIntervalSeconds => 300;
        public Task SetModeAsync(StorageMode mode) => Task.CompletedTask;
        public Task SetApiConfigAsync(string baseUrl, string username, string password) => Task.CompletedTask;
        public Task SetAutoSyncAsync(bool enabled, int intervalSeconds = 300) => Task.CompletedTask;
    }
}
