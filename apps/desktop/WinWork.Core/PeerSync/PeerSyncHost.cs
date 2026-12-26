using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.PeerSync;

/// <summary>Opt-in HTTPS LAN endpoint. Never enables itself, accepts browser origins, redirects,
/// or exposes data without the high-entropy API key. One host is the source of truth.</summary>
public sealed class PeerSyncHost(PeerSyncStore store) : IAsyncDisposable, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _requests = new(1, 1);
    private readonly PeerFailedAttemptThrottle _throttle = new();
    private WebApplication? _app;
    private PeerMdnsAdvertiser? _advertiser;
    private string _keyHash = "";
    private string? _lockClient;
    private DateTimeOffset _lockExpiry;
    public bool IsRunning => _app != null;
    public string? LastError { get; private set; }
    public string? BaseUrl { get; private set; }
    public void UpdateKeyHash(string hash) => _keyHash = hash;
    private IReadOnlyList<PeerDevice> _devices = [];
    /// <summary>One key per paired device, so removing one device leaves the others working.</summary>
    public void UpdateDevices(IEnumerable<PeerDevice> devices) => _devices = devices.ToArray();
    /// <summary>The paired device this key was given to; null for the older key that devices shared.</summary>
    internal PeerDevice? DeviceFor(string key) => _devices.FirstOrDefault(d => PeerApiKey.Verify(key, d.KeyHash));
    /// <summary>Adds the file sharing routes, behind this host's checks. Set before sharing starts.</summary>
    internal Action<WebApplication>? MapFiles { get; set; }
    /// <summary>Pairing requests waiting for an answer on this device's screen.</summary>
    public PeerPairingDesk Pairing { get; } = new();
    /// <summary>Raised (on a server thread) after a paired device's changes were stored here.</summary>
    public event Action? ChangesReceived;
    /// <summary>Raised (on a server thread) with the device's key hash after it fetched changes, the last step of its sync.</summary>
    internal event Action<string>? DeviceSynced;
    private bool Knows(string key) => PeerApiKey.Verify(key, _keyHash) || DeviceFor(key) != null;
    /// <summary>
    /// Seals the host's saved server passwords with the caller's (already verified) API key, or returns null
    /// when the host has not turned on password sharing. Set by <see cref="PeerSyncManager"/>.
    /// </summary>
    public Func<string, Task<string?>>? CredentialExport { get; set; }

    public async Task StartAsync(int port, string keyHash, PeerHello hello, X509Certificate2 certificate, bool loopbackOnly = false, CancellationToken ct = default)
    {
        if (port is < 0 or > 65535 || (!loopbackOnly && port == 0)) throw new ArgumentOutOfRangeException(nameof(port));
        if (string.IsNullOrWhiteSpace(keyHash)) throw new ArgumentException("Generate a peer API key first.");
        await _gate.WaitAsync(ct);
        try
        {
            await StopCoreAsync();
            await store.EnsureAsync();
            _keyHash = keyHash; LastError = null;
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.Listen(loopbackOnly ? IPAddress.Loopback : IPAddress.Any, port, listen => listen.UseHttps(certificate));
                options.Limits.MaxRequestBodySize = 32 * 1024 * 1024;
                options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
                options.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(30);
            });
            var app = builder.Build();
            // Troubleshooting: who reached which route and what they got. Never headers, query or body.
            app.Use(async (ctx, next) =>
            {
                await next(ctx);
                // One file is many requests: only the ones that went wrong say anything.
                if (PeerSyncLog.Enabled && !(ctx.Request.Path.StartsWithSegments(FileSharing.FileRoutes.Root) && ctx.Response.StatusCode == 200))
                    PeerSyncLog.Write("host", $"{ctx.Connection.RemoteIpAddress?.MapToIPv4()} {ctx.Request.Method} {ctx.Request.Path} -> {ctx.Response.StatusCode}" +
                        ctx.Response.StatusCode switch { 401 => " (wrong or missing API key)", 403 => " (not a local network address)", 429 => " (too many wrong keys)", _ => "" });
            });
            app.Use(async (ctx, next) =>
            {
                var ip = ctx.Connection.RemoteIpAddress;
                if (ip == null || !IsLocalNetwork(ip) || ctx.Request.Headers.ContainsKey("Origin"))
                { ctx.Response.StatusCode = 403; return; }
                if (ctx.Request.Method == "GET" && ctx.Request.Path == "/api/peer/hello") { await next(ctx); return; }
                // Pairing needs no key: a person on this device must allow it, and it only ever yields that answer.
                if (ctx.Request.Method == "POST" && ctx.Request.Path.StartsWithSegments("/api/peer/pair")) { await next(ctx); return; }
                if (!_throttle.IsAllowed(ip)) { ctx.Response.StatusCode = 429; ctx.Response.Headers.RetryAfter = "60"; return; }
                var key = ctx.Request.Headers["X-WorkOps-Api-Key"];
                if (key.Count != 1 || !Knows(key.ToString()))
                { _throttle.RecordFailure(ip); ctx.Response.StatusCode = 401; return; }
                _throttle.RecordSuccess(ip);
                await next(ctx);
            });
            app.MapGet("/api/peer/hello", async (HttpContext ctx) => await Results.Json(hello).ExecuteAsync(ctx));
            MapPairing(app, hello.CertFingerprint);
            MapFiles?.Invoke(app);
            app.MapGet("/api/peer/status", async (HttpContext ctx) => await Results.Json(hello).ExecuteAsync(ctx));
            app.MapGet("/api/sync/status", new RequestDelegate(StatusRoute));
            app.MapPost(PeerCredentialShare.Route, async (HttpContext ctx) =>
            {
                // The middleware has verified this key; it is also the key the payload is sealed with.
                var key = ctx.Request.Headers["X-WorkOps-Api-Key"].ToString();
                await _requests.WaitAsync(ctx.RequestAborted);
                IResult result;
                try
                {
                    var sealedPayload = CredentialExport == null ? null : await CredentialExport(key);
                    result = sealedPayload == null
                        ? Results.Json(new { error = "This device does not share saved passwords. Turn it on in its LAN sync settings." }, statusCode: 403)
                        : Results.Text(sealedPayload, "application/json");
                }
                catch (Exception) { result = Results.Json(new { error = "WorkOps could not read its saved passwords." }, statusCode: 500); }
                finally { _requests.Release(); }
                ctx.Response.Headers.CacheControl = "no-store";
                await result.ExecuteAsync(ctx);
            });
            app.MapPost("/api/sync/pull", (HttpContext ctx) => RespondAsync(ctx, async () =>
            {
                var changes = await store.PullAsync(await Read(ctx));
                DeviceSynced?.Invoke(PeerApiKey.Hash(ctx.Request.Headers["X-WorkOps-Api-Key"].ToString()));
                return changes;
            }));
            app.MapPost("/api/sync/push", (HttpContext ctx) => RespondAsync(ctx, async () =>
            {
                var body = await Read(ctx); RequireLock(PeerSyncStore.Client(body));
                var stored = await store.PushAsync(body);
                if (body.GetProperty("changes").GetArrayLength() > 0) ChangesReceived?.Invoke();
                return stored;
            }));
            app.MapPost("/api/sync/resolve-conflict", (HttpContext ctx) => RespondAsync(ctx, async () =>
            {
                var body = await Read(ctx); RequireLock(PeerSyncStore.Client(body)); return await store.ResolveAsync(body);
            }));
            app.MapPost("/api/sync/lock", (HttpContext ctx) => RespondAsync(ctx, async () =>
            {
                var body = await Read(ctx); var client = PeerSyncStore.Client(body);
                if (Locked && _lockClient != client) throw new PeerLockException(_lockClient!, (int)Math.Ceiling((_lockExpiry - DateTimeOffset.UtcNow).TotalSeconds));
                var ttl = body.TryGetProperty("ttl_seconds", out _) ? PeerSyncStore.Int(body, "ttl_seconds") : 60;
                _lockClient = client; _lockExpiry = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(ttl, 5, 120));
                return new { acquired = true, client_id = client, expires_at = _lockExpiry };
            }));
            app.MapPost("/api/sync/lock/heartbeat", (HttpContext ctx) => RespondAsync(ctx, async () =>
            {
                var body = await Read(ctx); RequireLock(PeerSyncStore.Client(body));
                _lockExpiry = DateTimeOffset.UtcNow.AddSeconds(60); return new { refreshed = true, expires_at = _lockExpiry };
            }));
            app.MapDelete("/api/sync/lock", async (HttpContext ctx) => { await RespondAsync(ctx, () =>
            {
                var client = ctx.Request.Query["client_id"].ToString();
                if (Locked && _lockClient != client) throw new PeerLockException(_lockClient!, 30);
                _lockClient = null; return Task.FromResult<object>(new { released = true });
            }); });
            app.MapGet("/api/sync/lock/status", async (HttpContext ctx) => { await RespondAsync(ctx, () => Task.FromResult<object>(new { locks = Locked ? new[] { new { client_id = _lockClient, expires_at = _lockExpiry } } : [] })); });
            try
            {
                await app.StartAsync(ct);
                _app = app; BaseUrl = app.Urls.Single();
                PeerSyncLog.Write("host", $"Sharing {hello.InstanceName} on {(loopbackOnly ? "loopback" : "all network interfaces")} port {port} ({BaseUrl}), fingerprint {hello.CertFingerprint}.");
                if (!loopbackOnly)
                {
                    // mDNS is best effort; a blocked UDP 5353 port must not take HTTPS down.
                    try { _advertiser = new PeerMdnsAdvertiser(hello, port); }
                    catch (Exception ex) { LastError = "HTTPS is running; mDNS unavailable: " + ex.Message; PeerSyncLog.Error("host", "Starting mDNS (UDP 5353)", ex); }
                }
            }
            catch (Exception ex) { await app.DisposeAsync(); LastError = ex.Message; PeerSyncLog.Error("host", $"Starting the LAN host on port {port}", ex); throw; }
        }
        finally { _gate.Release(); }
    }
    /// <summary>The four steps of pairing by code; see <see cref="PeerPairingDesk"/> and <see cref="PeerPairingCode"/>.</summary>
    private void MapPairing(WebApplication app, string fingerprint)
    {
        async Task Step<T>(HttpContext ctx, Func<T, IResult> action)
        {
            IResult result;
            try
            {
                var limit = ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = 4096;
                result = action(await JsonSerializer.DeserializeAsync<T>(ctx.Request.Body, cancellationToken: ctx.RequestAborted)
                    ?? throw new ArgumentException("Empty request."));
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or BadHttpRequestException) { result = Results.StatusCode(400); }
            ctx.Response.Headers.CacheControl = "no-store";
            await result.ExecuteAsync(ctx);
        }
        app.MapPost("/api/peer/pair/start", (HttpContext ctx) => Step<PeerPairStart>(ctx, body =>
        {
            var ip = ctx.Connection.RemoteIpAddress!;
            var address = (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
            return Pairing.Start(body.DeviceId, body.DeviceName, body.Platform, body.Commitment, address) is { } started
                ? Results.Json(new PeerPairStep(started.Id, started.HostNonce)) : Results.StatusCode(409);
        }));
        app.MapPost("/api/peer/pair/reveal", (HttpContext ctx) => Step<PeerPairStep>(ctx, body =>
            Pairing.Reveal(body.RequestId, body.Nonce ?? "", fingerprint) ? Results.Ok() : Results.StatusCode(410)));
        app.MapPost("/api/peer/pair/result", (HttpContext ctx) => Step<PeerPairStep>(ctx, body =>
        {
            var (state, key) = Pairing.Poll(body.RequestId);
            return Results.Json(new PeerPairAnswer(state.ToString().ToLowerInvariant(), key));
        }));
        app.MapPost("/api/peer/pair/cancel", (HttpContext ctx) => Step<PeerPairStep>(ctx, body => { Pairing.Cancel(body.RequestId); return Results.Ok(); }));
    }
    private Task StatusRoute(HttpContext ctx) => RespondAsync(ctx, store.StatusAsync);
    private bool Locked => _lockClient != null && _lockExpiry > DateTimeOffset.UtcNow;
    private void RequireLock(string client)
    {
        if (!Locked || _lockClient != client) throw new PeerLockException(Locked ? _lockClient! : "Acquire a sync lock first", 5);
    }
    private async Task RespondAsync(HttpContext ctx, Func<Task<object>> action)
    {
        await _requests.WaitAsync(ctx.RequestAborted);
        try
        {
            IResult result;
            try { result = Results.Json(await action()); }
            catch (PeerLockException ex) { result = Results.Json(new { error = "Sync lock unavailable", held_by = ex.Owner, retry_after_seconds = ex.RetryAfter }, statusCode: 409); }
            catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or OverflowException)
            { result = Results.Json(new { error = "Invalid sync request. " + (ex is ArgumentException ? ex.Message : "Check required fields and data types.") }, statusCode: 400); }
            catch (Exception) { result = Results.Json(new { error = "WorkOps could not complete the sync request." }, statusCode: 500); }
            await result.ExecuteAsync(ctx);
        }
        finally { _requests.Release(); }
    }
    private static async Task<JsonElement> Read(HttpContext ctx) => await JsonSerializer.DeserializeAsync<JsonElement>(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
    public async Task StopAsync()
    {
        await _gate.WaitAsync(); try { await StopCoreAsync(); } finally { _gate.Release(); }
    }
    private async Task StopCoreAsync()
    {
        _advertiser?.Dispose(); _advertiser = null;
        if (_app != null) { await _app.StopAsync(); await _app.DisposeAsync(); _app = null; PeerSyncLog.Write("host", "Sharing stopped."); }
        Pairing.Clear();
        _lockClient = null; BaseUrl = null;
    }
    public async ValueTask DisposeAsync() => await StopAsync();
    public void Dispose() => Task.Run(StopAsync).GetAwaiter().GetResult();
    public static bool IsLocalNetwork(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return true;
        var b = ip.GetAddressBytes();
        return b.Length == 4 ? b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254)
            : ip.IsIPv6LinkLocal || (b[0] & 0xfe) == 0xfc;
    }
    private sealed class PeerLockException(string owner, int retryAfter) : Exception
    { public string Owner { get; } = owner; public int RetryAfter { get; } = retryAfter; }
}
