using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using WinWork.Models;

namespace WorkOps.Mac.Platform;

/// <summary>
/// Serves the Windows whiteboard app (the same Excalidraw build Windows hosts in WebView2) on
/// 127.0.0.1 so a whiteboard opens in the default browser on Mac. A small host page embeds the app in
/// an iframe and relays its existing iframe messages (whiteboardReady, boardChanged, snapshots, export,
/// openLink) to this server. Every API call needs the per-launch random token and a same-origin request;
/// the server only listens on loopback and stops with WorkOps.
/// </summary>
public sealed class MacBoardServer(MacWorkspace workspace, Func<int, Task>? openItem = null) : IAsyncDisposable
{
    private WebApplication? _app;
    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
    public string? BaseUrl { get; private set; }

    /// <summary>Where the built whiteboard app is: bundled next to the executable, or the repository's dist folder in development.</summary>
    public static string? FindAppFolder(string? baseDirectory = null)
    {
        var start = baseDirectory ?? AppContext.BaseDirectory;
        var bundled = Path.Combine(start, "whiteboard-app");
        if (File.Exists(Path.Combine(bundled, "index.html"))) return bundled;
        for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
        {
            var dist = Path.Combine(dir.FullName, "apps", "desktop", "WinWork.UI", "wwwroot", "whiteboard-app", "dist");
            if (File.Exists(Path.Combine(dist, "index.html"))) return dist;
        }
        return null;
    }

    public async Task<string> StartAsync(string? appFolder = null)
    {
        if (BaseUrl != null) return BaseUrl;
        var folder = appFolder ?? FindAppFolder()
            ?? throw new DirectoryNotFoundException("The whiteboard editor is not bundled with this build. Build WorkOps with scripts/mac/build-app.sh.");
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, 0);
            options.Limits.MaxRequestBodySize = 64 * 1024 * 1024; // Boards with pasted images can be large.
        });
        var app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            if (ctx.Connection.RemoteIpAddress is not { } ip || !IPAddress.IsLoopback(ip)) { ctx.Response.StatusCode = 403; return; }
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            if (ctx.Request.Path.StartsWithSegments("/workops/api"))
            {
                var origin = ctx.Request.Headers.Origin.ToString();
                var self = $"{ctx.Request.Scheme}://{ctx.Request.Host}";
                if ((origin.Length > 0 && origin != self) || !IsToken(ctx.Request.Headers["X-WorkOps-Board-Token"].ToString()))
                { ctx.Response.StatusCode = 401; return; }
            }
            await next(ctx);
        });
        app.MapGet("/workops/board/{id:int}", (int id) => Results.Content(HostPage(id), "text/html; charset=utf-8"));
        app.MapGet("/workops/api/board/{id:int}", async (int id) =>
        {
            var config = await workspace.ReadWhiteboardAsync(id);
            return Results.Json(new
            {
                excalidrawData = config.ExcalidrawData, checklistItems = config.ChecklistItems, template = config.SelectedTemplate,
                background = new { pattern = config.BackgroundPattern, color = config.BackgroundColor }
            });
        });
        app.MapPost("/workops/api/board/{id:int}", async (int id, HttpContext ctx) =>
        {
            using var doc = await JsonDocument.ParseAsync(ctx.Request.Body);
            var (scene, checklist, pattern, color) = ParseBoardChanged(doc.RootElement);
            if (scene == null) return Results.BadRequest();
            await workspace.SaveWhiteboardAsync(id, scene, checklist, pattern, color);
            return Results.Ok();
        });
        app.MapGet("/workops/api/board/{id:int}/snapshots", async (int id) =>
            Results.Json((await workspace.ReadSnapshotsAsync(id)).Select(s => new { id = s.Id, name = s.Name, createdAt = s.CreatedAt })));
        app.MapPost("/workops/api/board/{id:int}/snapshots", async (int id, HttpContext ctx) =>
        {
            using var doc = await JsonDocument.ParseAsync(ctx.Request.Body);
            var name = doc.RootElement.TryGetProperty("name", out var n) ? n.GetString() ?? "Snapshot" : "Snapshot";
            var scene = doc.RootElement.TryGetProperty("sceneJson", out var s) ? s.GetString() ?? "{}" : "{}";
            var snap = await workspace.SaveSnapshotAsync(id, name, scene);
            return Results.Json(new { id = snap.Id, name = snap.Name, createdAt = snap.CreatedAt });
        });
        app.MapDelete("/workops/api/snapshot/{snapshotId:int}", async (int snapshotId) =>
        {
            await workspace.DeleteSnapshotAsync(snapshotId);
            return Results.Ok();
        });
        app.MapPost("/workops/api/open/{linkId:int}", async (int linkId) =>
        {
            if (openItem != null) await openItem(linkId);
            return Results.Ok();
        });
        var files = new PhysicalFileProvider(Path.GetFullPath(folder));
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
        await app.StartAsync();
        _app = app;
        BaseUrl = app.Urls.First().TrimEnd('/');
        return BaseUrl;
    }

    private bool IsToken(string value) =>
        value.Length == Token.Length && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(value), System.Text.Encoding.ASCII.GetBytes(Token));

    /// <summary>Address that opens one board; the token travels in the fragment, which browsers never send to servers or in Referer.</summary>
    public string BoardUrl(int id) => $"{BaseUrl}/workops/board/{id}#{Token}";

    /// <summary>The boardChanged payload, as the Windows bridge reads it.</summary>
    public static (string? Scene, List<WhiteboardChecklistItem>? Checklist, string? Pattern, string? Color) ParseBoardChanged(JsonElement data)
    {
        var scene = data.TryGetProperty("excalidrawData", out var ed) && ed.ValueKind == JsonValueKind.String ? ed.GetString() : null;
        List<WhiteboardChecklistItem>? checklist = null;
        if (data.TryGetProperty("checklistItems", out var cl) && cl.ValueKind == JsonValueKind.Array)
            checklist = cl.EnumerateArray().Select(i => new WhiteboardChecklistItem
            {
                Text = i.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "",
                Done = i.TryGetProperty("done", out var d) && d.ValueKind == JsonValueKind.True
            }).ToList();
        string? pattern = null, color = null;
        if (data.TryGetProperty("background", out var bg) && bg.ValueKind == JsonValueKind.Object)
        {
            if (bg.TryGetProperty("pattern", out var p) && p.ValueKind == JsonValueKind.String) pattern = p.GetString();
            if (bg.TryGetProperty("color", out var c) && c.ValueKind == JsonValueKind.String) color = c.GetString();
        }
        return (scene, checklist, pattern, color);
    }

    /// <summary>Host page: embeds the whiteboard app and relays its iframe messages to the API (2-second save debounce, like Windows).</summary>
    public static string HostPage(int id) => """
<!doctype html><html><head><meta charset="utf-8"><title>WorkOps whiteboard</title>
<style>html,body{margin:0;height:100%;background:#1e1f22;font:13px -apple-system,sans-serif;color:#ddd}
iframe{border:0;width:100%;height:calc(100% - 28px)}#bar{height:28px;display:flex;align-items:center;padding:0 12px;gap:12px}</style></head>
<body><div id="bar"><b>WorkOps whiteboard</b><span id="state">Loading…</span></div><iframe id="wb" src="/index.html"></iframe>
<script>
const id = __ID__, token = location.hash.slice(1), frame = document.getElementById('wb'), state = document.getElementById('state');
history.replaceState(null, '', location.pathname);
const api = (path, opts = {}) => fetch('/workops/api' + path, { ...opts, headers: { 'Content-Type': 'application/json', 'X-WorkOps-Board-Token': token } })
  .then(r => { if (!r.ok) throw new Error(r.status); return r.headers.get('content-type')?.includes('json') ? r.json() : null; });
const send = (type, data) => frame.contentWindow.postMessage({ type, data }, location.origin);
let pending = null, timer = null;
const flush = () => { if (!pending) return; const body = JSON.stringify(pending); pending = null; state.textContent = 'Saving…';
  api('/board/' + id, { method: 'POST', body }).then(() => { state.textContent = 'Saved'; frame.contentWindow.setSaveStatus?.('saved'); })
    .catch(e => state.textContent = 'Not saved (' + e.message + '). Is WorkOps still open?'); };
window.addEventListener('beforeunload', () => { if (pending) { clearTimeout(timer); flush(); } });
const download = (format, base64) => { const mime = { png: 'image/png', jpeg: 'image/jpeg', svg: 'image/svg+xml', pdf: 'application/pdf' }[format] || 'application/octet-stream';
  const bytes = Uint8Array.from(atob(base64), c => c.charCodeAt(0)); const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([bytes], { type: mime })); a.download = 'whiteboard.' + (format === 'jpeg' ? 'jpg' : format); a.click(); };
window.addEventListener('message', async ev => {
  if (ev.source !== frame.contentWindow || ev.origin !== location.origin) return;
  const { type, data } = ev.data || {};
  try {
    switch (type) {
      case 'whiteboardReady': send('loadBoard', await api('/board/' + id)); state.textContent = 'Saved automatically'; break;
      case 'boardChanged': pending = data; state.textContent = 'Unsaved changes'; clearTimeout(timer); timer = setTimeout(flush, 2000); break;
      case 'saveSnapshot': { const s = await api('/board/' + id + '/snapshots', { method: 'POST', body: JSON.stringify(data) }); frame.contentWindow.onSnapshotSaved?.(s); break; }
      case 'getSnapshots': send('onSnapshotsLoaded', await api('/board/' + id + '/snapshots')); break;
      case 'deleteSnapshot': await api('/snapshot/' + data.id, { method: 'DELETE' }); break;
      case 'export': download(data.format, data.data); break;
      case 'openLink': await api('/open/' + data.linkId, { method: 'POST', body: '{}' }); break;
      case 'aiGenerateDiagram': case 'aiSummarize': case 'screenSnip':
        state.textContent = 'AI and screen snip are not available on the Mac whiteboard yet.'; break;
    }
  } catch (e) { state.textContent = 'WorkOps did not answer (' + e.message + ').'; }
});
</script></body></html>
""".Replace("__ID__", id.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public async ValueTask DisposeAsync()
    {
        if (_app != null) { await _app.StopAsync(); await _app.DisposeAsync(); _app = null; BaseUrl = null; }
    }
}
