using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;
using WinWork.UI.Utils;

namespace WinWork.UI.Services;

/// <summary>
/// Bridge for bidirectional communication between WPF and the Excalidraw whiteboard React app.
/// Maps wwwroot/whiteboard-app/dist to the virtual host whiteboard.local and handles
/// auto-save, export, snapshots, AI, and WinWork Link card integration.
/// </summary>
public class WhiteboardBridge : IDisposable
{
    private readonly WebView2 _webView;
    private readonly ILinkService _linkService;
    private readonly IWhiteboardSnapshotRepository _snapshotRepository;
    private readonly Link _link;

    private Timer? _autoSaveDebounceTimer;
    private string? _pendingSceneJson;
    private string? _pendingChecklistJson;
    private string? _pendingBackgroundPattern;
    private string? _pendingBackgroundColor;
    private bool _disposed;

    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public event EventHandler<ExportRequestEventArgs>? ExportRequested;
    public event EventHandler? ScreenSnipRequested;

    public WhiteboardBridge(
        WebView2 webView,
        ILinkService linkService,
        IWhiteboardSnapshotRepository snapshotRepository,
        Link link)
    {
        _webView = webView ?? throw new ArgumentNullException(nameof(webView));
        _linkService = linkService ?? throw new ArgumentNullException(nameof(linkService));
        _snapshotRepository = snapshotRepository ?? throw new ArgumentNullException(nameof(snapshotRepository));
        _link = link ?? throw new ArgumentNullException(nameof(link));
    }

    public async Task InitializeAsync()
    {
        // null = process-wide default environment; its user-data folder is set at startup by
        // SharedWebView2Environment.Configure(). WhiteboardWindow.xaml sets Source on this control,
        // so it self-initializes with the default environment - passing an explicit one here throws.
        await _webView.EnsureCoreWebView2Async(null);

        _webView.CoreWebView2.Settings.AreDevToolsEnabled = true;
        _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
        _webView.CoreWebView2.NavigationStarting += OnNavigationStarting;

        var distPath = GetDistPath();
        if (Directory.Exists(distPath))
        {
            _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "whiteboard.local",
                distPath,
                CoreWebView2HostResourceAccessKind.Allow
            );
            _webView.CoreWebView2.Navigate("https://whiteboard.local/index.html");

            // Load board data after the page has initialised
            _ = Task.Delay(1500).ContinueWith(async _ =>
            {
                await _webView.Dispatcher.InvokeAsync(async () => await SendBoardDataAsync());
            }, TaskScheduler.Default);
        }
        else
        {
            _webView.NavigateToString($@"
                <html><body style='background:#1e1e1e;color:#fff;font-family:sans-serif;padding:20px'>
                <h2>⚠ Whiteboard Not Built</h2>
                <p>Expected: <code>{distPath}</code></p>
                <p>Run <code>npm run build</code> inside <code>wwwroot/whiteboard-app</code>.</p>
                </body></html>");
        }
    }

    private async Task SendBoardDataAsync()
    {
        var config = WhiteboardConfig.FromJson(_link.WhiteboardConfigJson) ?? WhiteboardConfig.CreateDefault();
        var checklistJson = JsonSerializer.Serialize(config.ChecklistItems, _jsonOpts);
        var backgroundJson = JsonSerializer.Serialize(new
        {
            pattern = config.BackgroundPattern,
            color = config.BackgroundColor
        }, _jsonOpts);
        var script =
            $"window.loadBoard({EscapeForJs(config.ExcalidrawData)}, {EscapeForJs(checklistJson)}, " +
            $"{EscapeForJs(config.SelectedTemplate)}, {EscapeForJs(backgroundJson)});";
        try
        {
            await _webView.CoreWebView2.ExecuteScriptAsync(script);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "SendBoardDataAsync", LogLevel.Warning);
        }
    }

    public async Task SendSnapshotsAsync()
    {
        var snaps = await _snapshotRepository.GetByLinkIdAsync(_link.Id);
        var json = JsonSerializer.Serialize(snaps.Select(s => new { s.Id, s.Name, s.CreatedAt }), _jsonOpts);
        await ExecuteScriptSafeAsync($"window.onSnapshotsLoaded({json});");
    }

    public async Task AddLinkCardAsync(int linkId, string name, string type, string icon)
    {
        var card = new { id = linkId, name, type, icon };
        var json = JsonSerializer.Serialize(card, _jsonOpts);
        await ExecuteScriptSafeAsync($"window.addLinkCard({json});");
    }

    /// <summary>
    /// Insert a captured screenshot (data URL) onto the canvas as an image element.
    /// </summary>
    public async Task AddCapturedImageAsync(string dataUrl, int pixelWidth, int pixelHeight)
    {
        var payload = JsonSerializer.Serialize(new { dataUrl, width = pixelWidth, height = pixelHeight }, _jsonOpts);
        await ExecuteScriptSafeAsync($"window.addImageFromCapture({payload});");
    }

    public async Task SendAiDiagramResultAsync(string elementsJson)
    {
        await ExecuteScriptSafeAsync($"window.onAiDiagramResult({EscapeForJs(elementsJson)});");
    }

    public async Task SendAiSummaryResultAsync(string markdown)
    {
        await ExecuteScriptSafeAsync($"window.onAiSummaryResult({EscapeForJs(markdown)});");
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // Intercept winwork:// protocol for WinWork Link card clicks
        if (e.Uri.StartsWith("winwork://link/", StringComparison.OrdinalIgnoreCase))
        {
            e.Cancel = true;
            if (int.TryParse(e.Uri["winwork://link/".Length..], out var linkId))
            {
                _ = Task.Run(async () =>
                {
                    try { await _linkService.OpenLinkAsync(linkId); }
                    catch (Exception ex) { FileLogger.LogException(ex, $"OpenWinWorkLink {linkId}", LogLevel.Warning); }
                });
            }
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        var rawJson = e.WebMessageAsJson;
        try
        {
            var msg = JsonSerializer.Deserialize<BridgeMsg>(rawJson, _jsonOpts);
            if (msg == null) return;

            switch (msg.Type)
            {
                case "boardChanged":
                    HandleBoardChanged(msg.Data);
                    break;

                case "saveSnapshot":
                    _ = HandleSaveSnapshotAsync(msg.Data);
                    break;

                case "getSnapshots":
                    _ = SendSnapshotsAsync();
                    break;

                case "deleteSnapshot":
                    _ = HandleDeleteSnapshotAsync(msg.Data);
                    break;

                case "export":
                    HandleExport(msg.Data);
                    break;

                case "aiGenerateDiagram":
                    HandleAiDiagramRequest(msg.Data);
                    break;

                case "aiSummarize":
                    HandleAiSummarizeRequest(msg.Data);
                    break;

                case "openLink":
                    HandleOpenLink(msg.Data);
                    break;

                case "screenSnip":
                    HandleScreenSnipRequest();
                    break;
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, $"WhiteboardBridge.OnWebMessageReceived: {rawJson}", LogLevel.Warning);
        }
    }

    private void HandleBoardChanged(object? data)
    {
        if (data is not JsonElement je) return;
        _pendingSceneJson = je.TryGetProperty("excalidrawData", out var ed) ? ed.GetString() : null;
        _pendingChecklistJson = je.TryGetProperty("checklistItems", out var cl) ? cl.GetRawText() : "[]";
        if (je.TryGetProperty("background", out var bg) && bg.ValueKind == JsonValueKind.Object)
        {
            if (bg.TryGetProperty("pattern", out var pattern) && pattern.ValueKind == JsonValueKind.String)
                _pendingBackgroundPattern = pattern.GetString();
            if (bg.TryGetProperty("color", out var color) && color.ValueKind == JsonValueKind.String)
                _pendingBackgroundColor = color.GetString();
        }

        // Debounce: reset 2-second timer on every change
        _autoSaveDebounceTimer?.Change(2000, Timeout.Infinite);
        if (_autoSaveDebounceTimer == null)
        {
            _autoSaveDebounceTimer = new Timer(_ => _ = FlushAutoSaveAsync(), null, 2000, Timeout.Infinite);
        }
    }

    private async Task FlushAutoSaveAsync()
    {
        try
        {
            var sceneJson = _pendingSceneJson;
            var checklistJson = _pendingChecklistJson;
            if (sceneJson == null) return;

            var config = WhiteboardConfig.FromJson(_link.WhiteboardConfigJson) ?? WhiteboardConfig.CreateDefault();
            config.ExcalidrawData = StripLegacySceneMetadata(sceneJson);
            try
            {
                config.ChecklistItems = JsonSerializer.Deserialize<System.Collections.Generic.List<WhiteboardChecklistItem>>(checklistJson ?? "[]", _jsonOpts) ?? new();
            }
            catch { /* ignore bad checklist JSON */ }
            if (!string.IsNullOrWhiteSpace(_pendingBackgroundPattern))
                config.BackgroundPattern = _pendingBackgroundPattern;
            if (!string.IsNullOrWhiteSpace(_pendingBackgroundColor))
                config.BackgroundColor = _pendingBackgroundColor;
            _link.WhiteboardConfigJson = config.ToJson();
            _link.WhiteboardSearchText = config.GetSearchText();
            _link.UpdatedAt = DateTime.UtcNow;

            await _linkService.UpdateLinkAsync(_link);

            await _webView.Dispatcher.InvokeAsync(async () =>
                await ExecuteScriptSafeAsync("window.setSaveStatus('saved');"));
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "WhiteboardBridge.FlushAutoSaveAsync", LogLevel.Warning);
        }
    }

    private async Task HandleSaveSnapshotAsync(object? data)
    {
        if (data is not JsonElement je) return;
        var name = je.TryGetProperty("name", out var n) ? n.GetString() ?? "Snapshot" : "Snapshot";
        var sceneJson = je.TryGetProperty("sceneJson", out var sj) ? sj.GetString() ?? "{}" : "{}";

        var snap = await _snapshotRepository.CreateAsync(new WhiteboardSnapshot
        {
            LinkId = _link.Id,
            Name = name,
            SceneJson = sceneJson,
            CreatedAt = DateTime.UtcNow
        });

        var resultJson = JsonSerializer.Serialize(new { snap.Id, snap.Name, snap.CreatedAt }, _jsonOpts);
        await _webView.Dispatcher.InvokeAsync(async () =>
            await ExecuteScriptSafeAsync($"window.onSnapshotSaved({resultJson});"));
    }

    private async Task HandleDeleteSnapshotAsync(object? data)
    {
        if (data is not JsonElement je) return;
        if (je.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var id))
            await _snapshotRepository.DeleteAsync(id);
    }

    private void HandleExport(object? data)
    {
        if (data is not JsonElement je) return;
        var format = je.TryGetProperty("format", out var f) ? f.GetString() ?? "png" : "png";
        var b64 = je.TryGetProperty("data", out var d) ? d.GetString() ?? "" : "";
        ExportRequested?.Invoke(this, new ExportRequestEventArgs(format, b64));
    }

    private void HandleAiDiagramRequest(object? data)
    {
        if (data is not JsonElement je) return;
        var prompt = je.TryGetProperty("prompt", out var p) ? p.GetString() ?? "" : "";
        AiDiagramRequested?.Invoke(this, prompt);
    }

    public event EventHandler<string>? AiDiagramRequested;

    private void HandleAiSummarizeRequest(object? data)
    {
        if (data is not JsonElement je) return;
        System.Collections.Generic.List<string> texts = new();
        if (je.TryGetProperty("texts", out var arr))
            foreach (var el in arr.EnumerateArray())
                texts.Add(el.GetString() ?? "");
        AiSummarizeRequested?.Invoke(this, texts);
    }

    public event EventHandler<System.Collections.Generic.List<string>>? AiSummarizeRequested;

    private void HandleOpenLink(object? data)
    {
        if (data is not JsonElement je) return;
        if (je.TryGetProperty("linkId", out var idEl) && idEl.TryGetInt32(out var linkId))
            _ = Task.Run(async () => { try { await _linkService.OpenLinkAsync(linkId); } catch { } });
    }

    private void HandleScreenSnipRequest()
    {
        _webView.Dispatcher.Invoke(() => ScreenSnipRequested?.Invoke(this, EventArgs.Empty));
    }

    private async Task ExecuteScriptSafeAsync(string script)
    {
        try { await _webView.CoreWebView2.ExecuteScriptAsync(script); }
        catch (Exception ex) { FileLogger.LogException(ex, $"ExecuteScript: {script[..Math.Min(80, script.Length)]}", LogLevel.Warning); }
    }

    private static string EscapeForJs(string? value)
    {
        if (value == null) return "null";
        var escaped = JsonSerializer.Serialize(value);
        return escaped;
    }

    /// <summary>Remove legacy winworkBackground from scene JSON (now stored on WhiteboardConfig).</summary>
    private static string StripLegacySceneMetadata(string? sceneJson)
    {
        if (string.IsNullOrWhiteSpace(sceneJson)) return sceneJson ?? "{}";
        try
        {
            using var doc = JsonDocument.Parse(sceneJson);
            if (!doc.RootElement.TryGetProperty("winworkBackground", out _))
                return sceneJson;

            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.NameEquals("winworkBackground")) continue;
                    prop.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }
        catch
        {
            return sceneJson;
        }
    }

    private static string GetDistPath()
    {
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        return Path.Combine(baseDir, "wwwroot", "whiteboard-app", "dist");
    }

    /// <summary>
    /// Pull the current board state directly from JS and persist it immediately.
    /// Called by the WPF Save button — must run on the UI thread (WebView2 requirement).
    /// </summary>
    public async Task ForceSaveAsync()
    {
        _autoSaveDebounceTimer?.Change(Timeout.Infinite, Timeout.Infinite);

        try
        {
            // window.getBoardData() returns a JSON string; ExecuteScriptAsync wraps it in JSON again.
            var result = await _webView.CoreWebView2.ExecuteScriptAsync(
                "typeof window.getBoardData === 'function' ? window.getBoardData() : null");
            if (!string.IsNullOrEmpty(result) && result != "null")
            {
                var inner = JsonSerializer.Deserialize<string>(result);
                if (!string.IsNullOrEmpty(inner))
                {
                    using var doc = JsonDocument.Parse(inner);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("excalidrawData", out var ed))
                        _pendingSceneJson = ed.GetString();
                    if (root.TryGetProperty("checklistItems", out var cl))
                        _pendingChecklistJson = cl.GetRawText();
                    if (root.TryGetProperty("background", out var bg) && bg.ValueKind == JsonValueKind.Object)
                    {
                        if (bg.TryGetProperty("pattern", out var pattern) && pattern.ValueKind == JsonValueKind.String)
                            _pendingBackgroundPattern = pattern.GetString();
                        if (bg.TryGetProperty("color", out var color) && color.ValueKind == JsonValueKind.String)
                            _pendingBackgroundColor = color.GetString();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "WhiteboardBridge.ForceSaveAsync getBoardData", LogLevel.Warning);
        }

        await FlushAutoSaveAsync();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _autoSaveDebounceTimer?.Dispose();
        // Flush any pending changes synchronously on close
        if (_pendingSceneJson != null)
            _ = FlushAutoSaveAsync();
    }

    private record BridgeMsg([property: JsonPropertyName("type")] string Type, [property: JsonPropertyName("data")] object? Data);
}

public class ExportRequestEventArgs : EventArgs
{
    public string Format { get; }
    public string Base64Data { get; }

    public ExportRequestEventArgs(string format, string base64Data)
    {
        Format = format;
        Base64Data = base64Data;
    }
}
