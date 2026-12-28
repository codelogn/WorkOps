using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

public sealed record FileId(string Id);
public sealed record FolderUpload(SharedFile File, string? Replaces);
public sealed record FolderDelete(string Path, string Hash);
public sealed record FolderAnswer(bool Done);

/// <summary>
/// The file sharing part of the LAN host. Runs behind the host's own checks (local network, no browsers, a valid key);
/// <c>caller</c> then names the device that key belongs to. Bodies are streamed, never held in memory.
/// </summary>
public static class FileRoutes
{
    public const string Root = "/api/files";
    /// <summary>One upload request. Small enough for the host's body limit, large enough to be quick.</summary>
    public const int ChunkBytes = 8 * 1024 * 1024;
    public const string Off = "off";
    public const string PairAgain = "pair-again";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void Map(WebApplication app, FileHub hub, Func<HttpContext, PeerDevice?> caller)
    {
        // Stopping the host ends open polls and downloads at once instead of waiting for them.
        var stopping = app.Lifetime.ApplicationStopping;

        void Route(string method, string path, Func<HttpContext, PeerDevice, CancellationToken, Task<object?>> action) =>
            app.MapMethods(Root + path, [method], async (HttpContext ctx) =>
            {
                using var ends = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, stopping);
                IResult? result;
                try
                {
                    if (caller(ctx) is not { } device) result = Problem(403, PairAgain);
                    else if (!hub.Enabled) result = Problem(403, Off);
                    else { var answer = await action(ctx, device, ends.Token); result = answer == null ? null : Results.Json(answer, Json); }
                }
                catch (OperationCanceledException) when (ends.IsCancellationRequested) { ctx.Abort(); return; }
                catch (FileRefusedException ex) { result = Problem(ex.Gone ? 410 : 409, ex.Message); }
                catch (Exception ex) when (ex is JsonException or ArgumentException or BadHttpRequestException) { result = Problem(400, "Invalid file request."); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    PeerSyncLog.Error("files", path, ex);
                    if (ctx.Response.HasStarted || ctx.RequestAborted.IsCancellationRequested) { ctx.Abort(); return; }
                    result = Problem(422, ex is UnauthorizedAccessException ? "The other device isn't allowed to save in its folder." : ex.Message);
                }
                if (result == null) return;
                ctx.Response.Headers.CacheControl = "no-store";
                await result.ExecuteAsync(ctx);
            });

        Route("POST", "/poll", async (ctx, from, ct) => await hub.PollAsync(from, await Read<FilePoll>(ctx, ct), ct));
        Route("POST", "/begin", async (ctx, from, ct) => await hub.BeginUploadAsync(from, await Read<FileOffer>(ctx, ct), ct));
        Route("POST", "/data", async (ctx, from, ct) => await hub.UploadAsync(from, Query(ctx, "id"), Offset(ctx), ctx.Request.Body, ct));
        Route("POST", "/finish", async (ctx, from, ct) => { await hub.FinishUploadAsync(from, (await Read<FileId>(ctx, ct)).Id, ct); return new FileOutcome(true); });
        Route("POST", "/stop", async (ctx, from, ct) => { await hub.StopUploadAsync(from, (await Read<FileId>(ctx, ct)).Id); return new FileOutcome(true); });
        Route("POST", "/take", async (ctx, from, ct) => { await hub.TakeAsync(from, (await Read<FileId>(ctx, ct)).Id); return new FileOutcome(true); });
        Route("POST", "/answered", async (ctx, from, ct) => { hub.Answered(from, await Read<ShelfWant>(ctx, ct)); return new FileOutcome(true); });
        Route("POST", "/received", async (ctx, from, ct) =>
        {
            var id = Query(ctx, "id");
            hub.Received(from, id, await Read<FileOutcome>(ctx, ct));
            return new FileOutcome(true);
        });
        Route("POST", "/chat/send", async (ctx, from, ct) => hub.ChatSend(from, await Read<ChatPost>(ctx, ct)));
        Route("POST", "/chat/taken", async (ctx, from, ct) => { hub.ChatTaken(from, await Read<ChatTaken>(ctx, ct)); return new FileOutcome(true); });
        Route("GET", "/content", async (ctx, from, ct) =>
        {
            var id = Query(ctx, "id"); var offset = Offset(ctx);
            var (content, size, own) = hub.Open(from, id, offset);
            await using (content)
            {
                if (own) hub.Sent(id, offset);
                try { await Send(ctx, content, size - offset, sent => { if (own) hub.Sent(id, offset + sent); }, ct); }
                catch when (own) { hub.Interrupted(id); throw; }
            }
            return null;
        });

        SharedFolder Folder() => hub.Folder ?? throw new FileRefusedException("The shared folder is off on the other device.");
        Route("GET", "/folder", async (ctx, from, ct) => await Folder().ScanAsync(ct));
        Route("GET", "/folder/content", async (ctx, from, ct) =>
        {
            var offset = Offset(ctx);
            await using var content = await Folder().OpenAsync(Query(ctx, "path"), Query(ctx, "hash"), offset, ct);
            await Send(ctx, content, content.Length - offset, null, ct);
            return null;
        });
        Route("POST", "/folder/begin", async (ctx, from, ct) =>
        {
            var upload = await Read<FolderUpload>(ctx, ct);
            if (!SharedNames.IsPortable(upload.File.Path) || !PartialFiles.IsHash(upload.File.Hash)) throw new ArgumentException("Invalid file details.");
            return new FileProgress(await Folder().Partials.BeginAsync(PartOf(upload.File), upload.File.Size, upload.File.Hash, ct));
        });
        Route("POST", "/folder/data", async (ctx, from, ct) =>
            new FileProgress(await Folder().Partials.AppendAsync(Query(ctx, "id"), Offset(ctx), ctx.Request.Body, null, ct)));
        Route("POST", "/folder/finish", async (ctx, from, ct) =>
        {
            var upload = await Read<FolderUpload>(ctx, ct); var folder = Folder(); var half = "";
            await folder.Partials.FinishAsync(PartOf(upload.File), path => { half = path + ".ready"; File.Move(path, half, overwrite: true); return true; }, ct);
            try { return new FolderAnswer(await folder.PutAsync(upload.File, half, upload.Replaces, ct)); }
            finally { if (File.Exists(half)) File.Delete(half); }
        });
        Route("POST", "/folder/delete", async (ctx, from, ct) =>
        {
            var delete = await Read<FolderDelete>(ctx, ct);
            return new FolderAnswer(await Folder().RemoveAsync(delete.Path, delete.Hash, ct));
        });
    }

    internal static string PartOf(SharedFile file) => file.Hash[..32].ToLowerInvariant();

    private static IResult Problem(int status, string message) => Results.Json(new FileProblem(message), Json, statusCode: status);
    private static string Query(HttpContext ctx, string name) => ctx.Request.Query[name].ToString() is { Length: > 0 and < 2000 } value ? value : throw new ArgumentException("Missing " + name);
    private static long Offset(HttpContext ctx) => long.TryParse(ctx.Request.Query["offset"], out var offset) && offset >= 0 ? offset : throw new ArgumentException("Invalid offset.");
    private static async Task<T> Read<T>(HttpContext ctx, CancellationToken ct)
    {
        var limit = ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = 1024 * 1024; // Lists of names, not files.
        return await JsonSerializer.DeserializeAsync<T>(ctx.Request.Body, Json, ct) ?? throw new ArgumentException("Empty request.");
    }

    private static async Task Send(HttpContext ctx, Stream content, long length, Action<long>? progress, CancellationToken ct)
    {
        ctx.Response.ContentType = "application/octet-stream";
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.ContentLength = Math.Max(0, length);
        var buffer = new byte[1 << 18]; long sent = 0; int read;
        while (sent < length && (read = await content.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, length - sent)), ct)) > 0)
        {
            await ctx.Response.Body.WriteAsync(buffer.AsMemory(0, read), ct);
            sent += read; progress?.Invoke(sent);
        }
    }
}
