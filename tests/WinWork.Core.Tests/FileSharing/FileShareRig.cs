using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using WinWork.Core.FileSharing;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Tests.FileSharing;

/// <summary>A sharing device and paired devices on loopback: real files, real HTTPS, no database.</summary>
internal sealed class FileShareRig : IAsyncDisposable
{
    private readonly string _root = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "workops-files-" + Guid.NewGuid().ToString("N"));
    private readonly List<PeerDevice> _devices = [];
    private readonly X509Certificate2 _certificate;
    private WebApplication? _app;
    private int _port;
    public Computer Office { get; }
    public FileHub Hub { get; private set; }
    public List<Computer> Paired { get; } = [];
    /// <summary>Ends requests while this returns true, like a cable that was pulled out.</summary>
    public Func<Microsoft.AspNetCore.Http.HttpContext, bool> Broken { get; set; } = _ => false;
    /// <summary>The request is carried out, but its answer never gets back.</summary>
    public Func<Microsoft.AspNetCore.Http.HttpContext, bool> LoseAnswer { get; set; } = _ => false;

    /// <param name="chat">False for a computer that runs a WorkOps from before the chat.</param>
    internal sealed class Computer(string name, string folder, bool chat = true) : IAsyncDisposable
    {
        public string Name { get; } = name;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string Key { get; } = PeerApiKey.Generate();
        public string Disk { get; } = folder;
        public string Receive => Path.Combine(Disk, "Received");
        private static FileSharePaths PathsIn(string folder) => new(Path.Combine(folder, "data"), Path.Combine(folder, "Received"), Path.Combine(folder, "Shared"));
        public FileEngine Engine { get; private set; } = new(PathsIn(folder));
        public ChatEngine? OwnChat { get; private set; }
        public ChatEngine Chat => OwnChat ?? throw new InvalidOperationException("This computer has no chat.");
        public void StartChat() { if (chat) OwnChat = new(Engine); }
        /// <summary>WorkOps closes and opens again here. Connect it again afterwards.</summary>
        public async Task RestartAsync()
        {
            if (Link != null) await Link.DisposeAsync();
            Link = null; OwnChat?.Dispose(); Engine.Dispose();
            Engine = new(PathsIn(Disk)); StartChat();
        }
        public IReadOnlyList<ChatMessage> With(string conversation) => Chat.Messages(conversation);
        public string[] Texts(string conversation) => With(conversation).Select(m => m.Text ?? m.FileName!).ToArray();
        public FileLink? Link { get; set; }
        public SharedFolder? Shared { get; set; }
        public FilePeer Peer => new(Id, Name, "test", true);
        public SharedFolder ShareFolder() => Shared = SharedFolder.Open(Path.Combine(Disk, "Shared"), Path.Combine(Disk, "data"), create: true);
        public string Write(string path, string text) => Write(path, System.Text.Encoding.UTF8.GetBytes(text));
        public string Write(string path, byte[] bytes)
        {
            path = Path.Combine(Disk, path); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5).AddTicks(Random.Shared.Next(100_000_000))); // Settled, not being written.
            return path;
        }
        public string Read(string path) => File.ReadAllText(Path.Combine(Disk, path));
        public bool Has(string path) => File.Exists(Path.Combine(Disk, path));
        public string[] SharedFiles() => Directory.EnumerateFiles(Path.Combine(Disk, "Shared"), "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Path.Combine(Disk, "Shared"), f).Replace('\\', '/')).Where(f => !f.StartsWith(".workops")).Order().ToArray();
        public async ValueTask DisposeAsync() { if (Link != null) await Link.DisposeAsync(); Shared?.Dispose(); OwnChat?.Dispose(); Engine.Dispose(); }
    }

    public FileShareRig(bool chat = true)
    {
        Directory.CreateDirectory(_root);
        _certificate = new PeerCertificateStore(Path.Combine(_root, "certificate")).LoadOrCreate();
        Office = new("Office PC", Path.Combine(_root, "office"), chat); Office.StartChat();
        Hub = new(Office.Engine, chat: Office.OwnChat) { Enabled = true, Me = Office.Peer };
    }

    public async Task StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o => { o.Listen(IPAddress.Loopback, _port, l => l.UseHttps(_certificate)); o.Limits.MaxRequestBodySize = 32 * 1024 * 1024; });
        _app = builder.Build();
        _app.Use(async (ctx, next) => { if (Broken(ctx)) { ctx.Abort(); return; } await next(ctx); });
        _app.Use(async (ctx, next) =>
        {
            if (Caller(ctx) == null) { ctx.Response.StatusCode = 401; return; }
            await next(ctx);
        });
        _app.Use(async (ctx, next) =>
        {
            if (!LoseAnswer(ctx)) { await next(ctx); return; }
            var real = ctx.Response.Body; ctx.Response.Body = new MemoryStream(); await next(ctx); ctx.Response.Body = real; ctx.Abort();
        });
        FileRoutes.Map(_app, Hub, Caller);
        await _app.StartAsync();
        _port = new Uri(_app.Urls.Single()).Port;
    }
    private PeerDevice? Caller(Microsoft.AspNetCore.Http.HttpContext ctx) => _devices.FirstOrDefault(d => PeerApiKey.Verify(ctx.Request.Headers["X-WorkOps-Api-Key"].ToString(), d.KeyHash));

    /// <summary>The sharing device goes off. <see cref="StartAsync"/> brings it back at the same address.</summary>
    public async Task StopAsync() { if (_app == null) return; await _app.StopAsync(); await _app.DisposeAsync(); _app = null; }

    /// <summary>WorkOps closes and opens again on the sharing device.</summary>
    public async Task RestartOfficeAsync()
    {
        await StopAsync(); Hub.Dispose(); await Office.RestartAsync();
        Hub = new(Office.Engine, chat: Office.OwnChat) { Enabled = true, Me = Office.Peer }; Hub.SetDevices(_devices.ToArray());
        await StartAsync();
    }

    public Computer Pair(string name, bool connect = true, bool chat = true)
    {
        var computer = new Computer(name, Path.Combine(_root, name.Replace(' ', '-')), chat); computer.StartChat();
        _devices.Add(new(computer.Id, name, "osx-arm64", PeerApiKey.Hash(computer.Key), DateTime.UtcNow));
        Hub.SetDevices(_devices.ToArray()); Paired.Add(computer);
        if (connect) Connect(computer);
        return computer;
    }

    public void Connect(Computer computer, string? key = null) { computer.Link = LinkFor(computer, computer.OwnChat, key); computer.Link.Start(); }
    public FileLink LinkFor(Computer computer, ChatEngine? chat, string? key = null) =>
        new(computer.Engine, new($"https://127.0.0.1:{_port}/", PeerCertificatePin.GetFingerprint(_certificate), key ?? computer.Key, "Office PC"), computer.Name, chat)
        { Backoff = _ => TimeSpan.FromMilliseconds(100) };

    public void Remove(Computer computer) { _devices.RemoveAll(d => d.Id == computer.Id); Hub.SetDevices(_devices.ToArray()); }

    public HttpClient Http(Computer computer)
    {
        var http = new HttpClient(PeerCertificatePin.CreateHandler(PeerCertificatePin.GetFingerprint(_certificate))) { BaseAddress = new($"https://127.0.0.1:{_port}/api/files/") };
        http.DefaultRequestHeaders.Add("X-WorkOps-Api-Key", computer.Key);
        return http;
    }

    public static async Task Until(Func<bool> done, string what, int seconds = 25)
    {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; await Task.Delay(25)) if (done()) return;
        Assert.Fail("Timed out waiting: " + what);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var computer in Paired) await computer.DisposeAsync();
        await StopAsync();
        Hub.Dispose(); await Office.DisposeAsync(); _certificate.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
