using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.PeerSync;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.PeerSync;

public sealed class PeerCredentialShareTests
{
    [Theory]
    [InlineData("WinWork:server:12:password", true)]
    [InlineData("WinWork:terminal:4:abc:passphrase", true)]
    [InlineData("WorkOps:Server:0f3a", true)]
    [InlineData("WinWork:PeerSync:host", false)]
    [InlineData("Something:else", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("WinWork:server:1\n", false)]
    public void IsShareableKey_AllowsOnlyServerAndTerminalPasswords(string? key, bool expected) =>
        Assert.Equal(expected, PeerCredentialShare.IsShareableKey(key));

    [Fact]
    public void IsShareableKey_RejectsOverlongKeys() =>
        Assert.False(PeerCredentialShare.IsShareableKey("WinWork:server:" + new string('x', 300)));

    [Fact]
    public void SealThenOpen_RoundTripsWithTheSameApiKey()
    {
        var secrets = new Dictionary<string, string> { ["WinWork:server:1:password"] = "p@ss wörd\n", ["WorkOps:Server:a"] = "x" };
        var sealedJson = PeerCredentialShare.Seal(secrets, "api-key-1");
        Assert.DoesNotContain("p@ss", sealedJson);
        Assert.Equal(secrets, PeerCredentialShare.Open(sealedJson, "api-key-1"));
    }

    [Fact]
    public void Seal_UsesFreshSaltAndNonceEachTime()
    {
        var secrets = new Dictionary<string, string> { ["WinWork:server:1:password"] = "same" };
        Assert.NotEqual(PeerCredentialShare.Seal(secrets, "k"), PeerCredentialShare.Seal(secrets, "k"));
    }

    [Fact]
    public void Open_WithAnotherKey_Fails() =>
        Assert.ThrowsAny<CryptographicException>(() => PeerCredentialShare.Open(
            PeerCredentialShare.Seal(new Dictionary<string, string> { ["WinWork:server:1:password"] = "s" }, "right"), "wrong"));

    [Fact]
    public void Open_TamperedPayload_Fails()
    {
        var sealedJson = PeerCredentialShare.Seal(new Dictionary<string, string> { ["WinWork:server:1:password"] = "secret" }, "k");
        var envelope = System.Text.Json.Nodes.JsonNode.Parse(sealedJson)!;
        var data = Convert.FromBase64String(envelope["data"]!.GetValue<string>());
        data[0] ^= 1;
        envelope["data"] = Convert.ToBase64String(data);
        var tampered = envelope.ToJsonString();
        Assert.ThrowsAny<CryptographicException>(() => PeerCredentialShare.Open(tampered, "k"));
    }

    [Fact]
    public void Open_RejectsEntriesThatAreNotServerPasswords()
    {
        var sealedJson = PeerCredentialShare.Seal(new Dictionary<string, string> { ["WinWork:PeerSync:other"] = "api" }, "k");
        Assert.Throws<InvalidDataException>(() => PeerCredentialShare.Open(sealedJson, "k"));
    }

    [Fact]
    public void Open_RejectsUnknownVersion() =>
        Assert.Throws<InvalidDataException>(() => PeerCredentialShare.Open("{\"v\":2,\"salt\":\"\",\"nonce\":\"\",\"tag\":\"\",\"data\":\"\"}", "k"));

    [Fact]
    public void CollectKeys_ReadsServerAndTerminalProfiles()
    {
        var terminals = new TerminalsConfig();
        terminals.Profiles.Add(new TerminalProfile { Mode = TerminalProfileMode.SSH, CredentialKey = "WinWork:terminal:2:a:password",
            Ssh = new SshProfileConfig { Host = "h", CredentialKey = "WinWork:terminal:2:a:passphrase" } });
        var links = new[]
        {
            new Link { Type = LinkType.Server, ServerConfigJson = new ServerConfig { Host = "h", CredentialKey = "WinWork:server:1:password" }.ToJson() },
            new Link { Type = LinkType.Server, ServerConfigJson = new ServerConfig { Host = "h2" }.ToJson() },
            new Link { Type = LinkType.Terminals, TerminalsConfigJson = terminals.ToJson() },
            new Link { Type = LinkType.WebUrl, Url = "https://example.org" },
            new Link { Type = LinkType.Server, ServerConfigJson = new ServerConfig { Host = "h3", CredentialKey = "WinWork:PeerSync:x" }.ToJson() }
        };
        Assert.Equal(["WinWork:server:1:password", "WinWork:terminal:2:a:passphrase", "WinWork:terminal:2:a:password"],
            PeerCredentialShare.CollectKeys(links));
    }

    [Fact]
    public void Select_KeepsOnlyKeysLocalItemsUseAndCountsMissing()
    {
        var received = new Dictionary<string, string>
            { ["WinWork:server:1:password"] = "a", ["WinWork:server:9:password"] = "not-mine", ["WinWork:server:2:password"] = "" };
        var (store, missing) = PeerCredentialShare.Select(received,
            ["WinWork:server:1:password", "WinWork:server:2:password", "WinWork:server:3:password"]);
        Assert.Equal(new Dictionary<string, string> { ["WinWork:server:1:password"] = "a" }, store);
        Assert.Equal(2, missing);
    }

    [Fact]
    public async Task ImportCredentials_OverPinnedLanHost_CopiesOnlyWhenHostOptsIn()
    {
        var directory = Path.Combine(Path.GetTempPath(), "workops-credentials-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        await using var host = await CreateDb(Path.Combine(directory, "host.db"));
        await using var client = await CreateDb(Path.Combine(directory, "client.db"));
        using var cert = new PeerCertificateStore(Path.Combine(directory, "cert")).LoadOrCreate();
        var hostSecrets = new MemorySecrets();
        var clientSecrets = new MemorySecrets();
        var server = new ServerConfig { Host = "box", Username = "me", AuthType = SshAuthType.Password, CredentialKey = "WinWork:server:1:password" };
        foreach (var provider in new[] { host, client })
        {
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
            db.Links.Add(new Link { Name = "box", Type = LinkType.Server, ServerConfigJson = server.ToJson() });
            await db.SaveChangesAsync();
        }
        await hostSecrets.StoreAsync("WinWork:server:1:password", "hunter2");
        await hostSecrets.StoreAsync("WinWork:server:7:password", "other-item");
        var key = PeerApiKey.Generate();
        await using var peerHost = new PeerSyncHost(new PeerSyncStore(host.GetRequiredService<IServiceScopeFactory>()));
        var hostManager = new PeerSyncManager(host.GetRequiredService<IServiceScopeFactory>(), new HostConfig(), hostSecrets, peerHost);
        var fingerprint = PeerCertificatePin.GetFingerprint(cert);
        await peerHost.StartAsync(0, PeerApiKey.Hash(key), new PeerHello("host", "host-id", "test", "portable", fingerprint), cert, loopbackOnly: true);
        await clientSecrets.StoreAsync(PeerSyncManager.CredentialKey("host-id"), key);
        var clientManager = new PeerSyncManager(client.GetRequiredService<IServiceScopeFactory>(),
            new ClientConfig(peerHost.BaseUrl!, fingerprint), clientSecrets, new PeerSyncHost(new PeerSyncStore(client.GetRequiredService<IServiceScopeFactory>())));
        try
        {
            Assert.False(await hostManager.GetShareServerPasswordsAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => clientManager.ImportCredentialsAsync());
            Assert.Null(await clientSecrets.RetrieveAsync("WinWork:server:1:password"));

            await hostManager.SetShareServerPasswordsAsync(true);
            var result = await clientManager.ImportCredentialsAsync();
            Assert.Equal(new PeerCredentialImportResult(1, 0), result);
            Assert.Equal("hunter2", await clientSecrets.RetrieveAsync("WinWork:server:1:password"));
            Assert.Null(await clientSecrets.RetrieveAsync("WinWork:server:7:password")); // Not referenced by the host's items.
        }
        finally
        {
            await peerHost.StopAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    private static async Task<ServiceProvider> CreateDb(string path)
    {
        var services = new ServiceCollection();
        services.AddDbContext<WinWorkDbContext>(o => o.UseSqlite("Data Source=" + path));
        services.AddScoped<ISettingsRepository, SettingsRepository>();
        services.AddScoped<ISettingsService, SettingsService>();
        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
        await db.Database.EnsureCreatedAsync();
        await PeerSyncSchema.EnsureAsync(db);
        return provider;
    }

    private sealed class MemorySecrets : ISecretStorage
    {
        private readonly Dictionary<string, string> _values = new();
        public Task StoreAsync(string key, string secret) { _values[key] = secret; return Task.CompletedTask; }
        public Task<string?> RetrieveAsync(string key) => Task.FromResult(_values.TryGetValue(key, out var v) ? v : null);
        public Task DeleteAsync(string key) { _values.Remove(key); return Task.CompletedTask; }
        public Task<bool> ExistsAsync(string key) => Task.FromResult(_values.ContainsKey(key));
        public Task<IReadOnlyList<CredentialMetadata>> ListAsync(string targetNamePrefix) =>
            Task.FromResult<IReadOnlyList<CredentialMetadata>>(_values.Keys.Where(k => k.StartsWith(targetNamePrefix)).Select(k => new CredentialMetadata(k, 1, null)).ToArray());
    }

    private sealed class HostConfig : IStorageConfiguration
    {
        public StorageMode CurrentMode => StorageMode.LocalOnly; public string? ApiBaseUrl => null;
        public string? ApiUsername => null; public string? ApiPassword => null; public string? ClientId => "host";
        public bool AutoSyncEnabled => false; public int AutoSyncIntervalSeconds => 300;
        public Task SetModeAsync(StorageMode mode) => Task.CompletedTask;
        public Task SetApiConfigAsync(string baseUrl, string username, string password) => Task.CompletedTask;
        public Task SetAutoSyncAsync(bool enabled, int intervalSeconds = 300) => Task.CompletedTask;
    }

    private sealed class ClientConfig(string url, string fingerprint) : IStorageConfiguration
    {
        public bool UsePeerSync => true; public string? PeerFingerprint => fingerprint; public string? PeerInstanceId => "host-id";
        public StorageMode CurrentMode => StorageMode.LocalWithSync; public string? ApiBaseUrl => url;
        public string? ApiUsername => null; public string? ApiPassword => null; public string? ClientId => "client";
        public bool AutoSyncEnabled => false; public int AutoSyncIntervalSeconds => 300;
        public Task SetModeAsync(StorageMode mode) => Task.CompletedTask;
        public Task SetApiConfigAsync(string baseUrl, string username, string password) => Task.CompletedTask;
        public Task SetAutoSyncAsync(bool enabled, int intervalSeconds = 300) => Task.CompletedTask;
    }
}
