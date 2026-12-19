using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.Core.BrowserBridge;

/// <summary>
/// Kestrel host for the Browser Bridge. Listens on 127.0.0.1 only and requires:
/// a loopback Host header, a chrome-extension:// (or absent) Origin, and the pairing key
/// as <c>Authorization: Bearer</c>. Request logic lives in <see cref="BrowserBridgeApi"/>.
/// </summary>
public sealed class BrowserBridgeService : IBrowserBridgeService, IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IServiceProvider _services;
    private readonly ILogger<BrowserBridgeService>? _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WebApplication? _app;
    private volatile string _apiKey = string.Empty;
    private string? _defaultFolderName;

    public BrowserBridgeService(IServiceProvider services, ILogger<BrowserBridgeService>? logger = null)
    {
        _services = services;
        _logger = logger;
    }

    public bool IsRunning => _app != null;
    public int Port { get; private set; }
    public string? LastError { get; private set; }

    public async Task StartAsync(int port, string apiKey, string? defaultFolderName = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("A pairing key is required.", nameof(apiKey));

        await _gate.WaitAsync();
        try
        {
            await StopCoreAsync();
            _apiKey = apiKey;
            _defaultFolderName = defaultFolderName;
            LastError = null;

            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.ConfigureKestrel(o =>
            {
                o.Listen(IPAddress.Loopback, port);
                o.Limits.MaxRequestBodySize = 64 * 1024;
            });
            builder.Logging.ClearProviders();

            var app = builder.Build();
            app.Use(GuardAsync);
            MapRoutes(app);

            try
            {
                await app.StartAsync();
            }
            catch (Exception ex)
            {
                await app.DisposeAsync();
                LastError = ex is IOException || ex.InnerException is System.Net.Sockets.SocketException
                    ? $"Port {port} is already in use. Choose another port in Settings → Browser Extension."
                    : ex.Message;
                throw;
            }

            _app = app;
            Port = port;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync();
        try { await StopCoreAsync(); }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Synchronous stop for container disposal. Runs on the thread pool so it cannot deadlock
    /// on the WPF dispatcher, and gives Kestrel a bounded time to shut down.
    /// </summary>
    public void Dispose()
    {
        try { Task.Run(StopAsync).Wait(TimeSpan.FromSeconds(3)); } catch { /* exiting anyway */ }
    }

    private async Task StopCoreAsync()
    {
        if (_app == null) return;
        try { await _app.StopAsync(); } catch { /* best effort */ }
        await _app.DisposeAsync();
        _app = null;
        Port = 0;
    }

    // ---------------------------------------------------------------- pipeline

    private async Task GuardAsync(HttpContext ctx, Func<Task> next)
    {
        var origin = ctx.Request.Headers.Origin.ToString();

        if (!BrowserBridgeRules.IsAllowedHost(ctx.Request.Host.Value)
            || !BrowserBridgeRules.IsAllowedOrigin(origin))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!string.IsNullOrEmpty(origin))
        {
            ctx.Response.Headers.AccessControlAllowOrigin = origin;
            ctx.Response.Headers.Vary = "Origin";
        }

        if (HttpMethods.IsOptions(ctx.Request.Method))
        {
            ctx.Response.Headers.AccessControlAllowMethods = "GET, POST, PUT, OPTIONS";
            ctx.Response.Headers.AccessControlAllowHeaders = "Authorization, Content-Type";
            ctx.Response.Headers["Access-Control-Allow-Private-Network"] = "true";
            ctx.Response.Headers.AccessControlMaxAge = "600";
            ctx.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        var path = ctx.Request.Path.Value ?? string.Empty;
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
            && !BrowserBridgeRules.IsKeyValid(ctx.Request.Headers.Authorization.ToString(), _apiKey))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await ctx.Response.WriteAsJsonAsync(new { error = "Pairing key missing or incorrect." }, Json);
            return;
        }

        await next();
    }

    private void MapRoutes(WebApplication app)
    {
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";

        // Unauthenticated: lets the extension tell "WorkOps not running" from "bad key".
        app.MapGet("/health", () => Results.Json(new { service = "WorkOps Browser Bridge", version }, Json));

        app.MapGet("/api/v1/ping", () => Results.Json(new { ok = true, service = "WorkOps Browser Bridge", version }, Json));

        app.MapGet("/api/v1/folders", (HttpContext ctx) =>
            Handle(ctx, async api => new { folders = await api.GetFoldersAsync(), defaultFolder = api.DefaultFolderName }));

        app.MapGet("/api/v1/links/search", (HttpContext ctx, string? q, int? limit) =>
            Handle(ctx, async api => new { results = await api.SearchAsync(q, limit) }));

        app.MapGet("/api/v1/links/recent", (HttpContext ctx, int? limit) =>
            Handle(ctx, async api => new { results = await api.GetRecentAsync(limit) }));

        app.MapGet("/api/v1/links/lookup", (HttpContext ctx, string? url) =>
            Handle(ctx, async api => new { link = await api.LookupAsync(url) }));

        app.MapGet("/api/v1/links/export", (HttpContext ctx) =>
            Handle(ctx, api => api.ExportAsync()));

        app.MapGet("/api/v1/appearance", (HttpContext ctx) =>
            HandleScoped(ctx, sp => BrowserBridgeSettings.GetAppearanceAsync(sp.GetRequiredService<ISettingsService>())));

        app.MapPost("/api/v1/links", (HttpContext ctx) =>
            Handle(ctx, async api => new { link = await api.CreateAsync(await ReadBodyAsync(ctx)) }));

        app.MapPut("/api/v1/links/{id:int}", (HttpContext ctx, int id) =>
            Handle(ctx, async api => new { link = await api.UpdateAsync(id, await ReadBodyAsync(ctx)) }));

        app.MapPost("/api/v1/links/{id:int}/opened", (HttpContext ctx, int id) =>
            Handle(ctx, async api => { await api.MarkOpenedAsync(id); return new { ok = true }; }));
    }

    /// <summary>
    /// Runs one API call and writes the JSON response. Executes the IResult explicitly:
    /// routes whose only parameter is HttpContext bind as a RequestDelegate, which would
    /// otherwise discard a returned IResult and send an empty 200.
    /// </summary>
    private Task Handle<T>(HttpContext ctx, Func<BrowserBridgeApi, Task<T>> action) =>
        HandleScoped(ctx, sp => action(new BrowserBridgeApi(sp.GetRequiredService<ILinkService>(), _defaultFolderName)));

    /// <summary>Same as <see cref="Handle{T}"/> but hands the action the per-request service scope.</summary>
    private async Task HandleScoped<T>(HttpContext ctx, Func<IServiceProvider, Task<T>> action)
    {
        IResult result;
        try
        {
            using var scope = _services.CreateScope();
            result = Results.Json(await action(scope.ServiceProvider), Json);
        }
        catch (BridgeRequestException ex)
        {
            result = Results.Json(new { error = ex.Message }, Json,
                statusCode: ex.NotFound ? StatusCodes.Status404NotFound : StatusCodes.Status400BadRequest);
        }
        catch (JsonException)
        {
            result = Results.Json(new { error = "Request body is not valid JSON." }, Json, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Browser Bridge error on {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
            result = Results.Json(new { error = "WorkOps could not complete the request." }, Json, statusCode: StatusCodes.Status500InternalServerError);
        }
        await result.ExecuteAsync(ctx);
    }

    private static async Task<BridgeSaveRequest> ReadBodyAsync(HttpContext ctx) =>
        await JsonSerializer.DeserializeAsync<BridgeSaveRequest>(ctx.Request.Body, Json)
        ?? throw new BridgeRequestException("Request body is required.");
}
