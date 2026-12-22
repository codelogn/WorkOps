using WinWork.Core.Services;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WorkOps.Mac.Platform;

/// <summary>
/// Opens shared WorkOps items the macOS way: <c>open</c> for URLs, files, folders and apps, the terminal
/// app for Terminal, Terminal Workspace and SSH Server items, Microsoft's Windows App (rdp://) for RDP
/// servers and the default browser for Web View and Slideshow URLs. Notes, sticky notes, whiteboards,
/// spreadsheets and web services raise events or run in the Mac windows.
/// </summary>
public sealed class MacLinkOpener(IMacProcess process, MacTerminalLauncher? terminals = null,
    ILinkRepository? repository = null, ISettingsService? settings = null, WinWork.Core.Interfaces.ISecretStorage? secrets = null) : ILinkOpenerService
{
    /// <summary>How long an RDP password stays on the clipboard before WorkOps clears it.</summary>
    public static readonly TimeSpan ClipboardLifetime = TimeSpan.FromSeconds(60);
    /// <summary>A line for the status bar about what the last open did beyond opening (for example, a copied password).</summary>
    public string? Notice { get; private set; }
    public const string TerminalAppSetting = "Mac.Terminal.App";
    private readonly MacTerminalLauncher _terminals = terminals ?? new MacTerminalLauncher(process);

    /// <summary>Every item type the Mac app can create, edit and open.</summary>
    public static readonly LinkType[] SupportedTypes =
        [LinkType.Folder, LinkType.WebUrl, LinkType.FilePath, LinkType.FolderPath, LinkType.Application,
         LinkType.Notes, LinkType.StickyNote, LinkType.ToDo, LinkType.Terminal, LinkType.Terminals,
         LinkType.Server, LinkType.WebService, LinkType.WebView, LinkType.Slideshow,
         LinkType.Whiteboard, LinkType.Spreadsheet];

    /// <summary>Types whose main value is a URL or path in <see cref="Link.Url"/>.</summary>
    public static bool UsesUrl(LinkType type) => type is LinkType.WebUrl or LinkType.FilePath or LinkType.FolderPath
        or LinkType.Application or LinkType.WebView;

    public bool CanOpen(LinkType type) => SupportedTypes.Contains(type);
    public bool ValidateLink(string url, LinkType type) =>
        type is LinkType.WebUrl or LinkType.WebView
            ? Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            : type is LinkType.FilePath or LinkType.FolderPath or LinkType.Application &&
              !string.IsNullOrWhiteSpace(url) && Path.IsPathFullyQualified(url) && !url.Contains('\0');
    public Task<bool> OpenAsync(Link link) => OpenAsync(link, null, null);
    public async Task<bool> OpenAsync(Link link, SpreadsheetOpenContext? context, string? query)
    {
        switch (link.Type)
        {
            case LinkType.Notes: NotesOpenRequested?.Invoke(this, new(link)); return true;
            case LinkType.StickyNote: StickyNoteOpenRequested?.Invoke(this, new(link)); return true;
            case LinkType.Whiteboard:
                WhiteboardOpenRequested?.Invoke(this, new(link, WhiteboardConfig.FromJson(link.WhiteboardConfigJson) ?? WhiteboardConfig.CreateDefault()));
                return true;
            case LinkType.Spreadsheet:
                SpreadsheetOpenRequested?.Invoke(this, new(link, SpreadsheetConfig.FromJson(link.SpreadsheetConfigJson) ?? SpreadsheetConfig.CreateDefault(), context, query));
                return true;
            case LinkType.Terminal:
                await _terminals.OpenAsync([new(link.Name, MacTerminalLauncher.MapShell(link.TerminalType ?? link.Url),
                    MacTerminalLauncher.MacPathOrNull(link.Url), link.Command)], await TerminalAppAsync());
                return true;
            case LinkType.Terminals:
                var config = TerminalsConfig.FromJson(link.TerminalsConfigJson) ?? TerminalsConfig.CreateDefault();
                var servers = new Dictionary<int, ServerConfig?>();
                if (repository != null)
                    foreach (var id in config.Profiles.Where(p => p.ServerLinkId != null).Select(p => p.ServerLinkId!.Value).Distinct())
                        servers[id] = ServerConfig.FromJson((await repository.GetByIdAsync(id))?.ServerConfigJson);
                await _terminals.OpenAsync(MacTerminalLauncher.SessionsFor(config, id => servers.GetValueOrDefault(id)), await TerminalAppAsync());
                return true;
            case LinkType.Server:
                var server = ServerConfig.FromJson(link.ServerConfigJson)
                    ?? throw new InvalidOperationException("This server has no connection details yet. Edit it first.");
                if (server.OS == ServerOS.Windows)
                {
                    // rdp:// links cannot carry a password, so a saved one goes on the clipboard for Windows App's prompt.
                    var password = server.CredentialKey != null && secrets != null ? await secrets.RetrieveAsync(server.CredentialKey) : null;
                    var opened = await OpenUrlAsync(MacTerminalLauncher.RdpUrl(server),
                        "Install Microsoft's Windows App from the App Store to open RDP servers.");
                    if (opened && !string.IsNullOrEmpty(password))
                    {
                        await CopyForAWhileAsync(password, ClipboardLifetime);
                        Notice = $"Your saved password is on the clipboard for {ClipboardLifetime.TotalSeconds:0} seconds. Paste it when Windows App asks.";
                    }
                    return opened;
                }
                await _terminals.OpenAsync([new(link.Name, Ssh: MacTerminalLauncher.ForServer(server))], await TerminalAppAsync());
                return true;
            case LinkType.Slideshow:
                var urls = SlideshowUrls(link);
                if (urls.Count == 0) throw new InvalidOperationException("Add at least one http(s) URL to this slideshow.");
                foreach (var url in urls) await OpenAsync(url, LinkType.WebUrl);
                return true;
            case LinkType.FolderPath:
                return await OpenFolderAsync(link);
            default:
                return await OpenAsync(link.Url ?? "", link.Type);
        }
    }

    /// <summary>Puts text on the clipboard, then clears it after <paramref name="lifetime"/> if it is still there.</summary>
    private async Task CopyForAWhileAsync(string text, TimeSpan lifetime)
    {
        if ((await process.RunAsync("/usr/bin/pbcopy", [], text)).ExitCode != 0) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(lifetime);
            try
            {
                var current = await process.RunAsync("/usr/bin/pbpaste", []);
                if (current.ExitCode == 0 && current.Output == text) await process.RunAsync("/usr/bin/pbcopy", [], "");
            }
            catch (Exception) { /* Best effort: the app may be quitting. */ }
        });
    }

    /// <summary>Distinct http(s) URLs from every slideshow panel, in panel order.</summary>
    public static IReadOnlyList<string> SlideshowUrls(Link link) =>
        (SlideshowConfig.FromJson(link.SlideshowConfigJson ?? "") ?? SlideshowConfig.CreateDefault()).Panels
            .SelectMany(p => p.Urls).Select(u => u.Trim())
            .Where(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            .Distinct().ToArray();

    /// <summary>
    /// Folder Path open targets: Explorer maps to Finder and every Windows shell target (PowerShell,
    /// Git Bash, CMD) maps to one terminal window at that folder.
    /// </summary>
    private async Task<bool> OpenFolderAsync(Link link)
    {
        var path = link.Url ?? "";
        if (!ValidateLink(path, LinkType.FolderPath) || !Directory.Exists(path))
            throw new DirectoryNotFoundException("This folder is not available on this Mac.");
        var targets = FolderOpenTargetsHelper.Parse(link.FolderOpenTargets);
        var finder = targets.Count == 0 || targets.Contains(FolderOpenTargetsHelper.Explorer);
        if (finder) await OpenAsync(path, LinkType.FolderPath);
        if (targets.Any(t => t != FolderOpenTargetsHelper.Explorer))
            await _terminals.OpenAsync([new(link.Name, Directory: path)], await TerminalAppAsync());
        return true;
    }

    private async Task<string> TerminalAppAsync() =>
        settings == null ? MacTerminalLauncher.DefaultTerminalApp
            : await settings.GetSettingAsync(TerminalAppSetting) is { Length: > 0 } app ? app : MacTerminalLauncher.DefaultTerminalApp;

    private async Task<bool> OpenUrlAsync(string url, string failure)
    {
        var result = await process.RunAsync("/usr/bin/open", [url]);
        if (result.ExitCode != 0) throw new IOException(failure);
        return true;
    }

    public async Task<bool> OpenAsync(string url, LinkType type)
    {
        if (type == LinkType.WebView) type = LinkType.WebUrl; // No embedded browser on Mac: use the default one.
        if (!ValidateLink(url, type)) return false;
        if (type != LinkType.WebUrl && !File.Exists(url) && !Directory.Exists(url))
            throw new FileNotFoundException("This path is not available on this Mac.", url);
        var result = await process.RunAsync("/usr/bin/open", [url]);
        if (result.ExitCode != 0) throw new IOException("macOS could not open this item.");
        return true;
    }
    public event EventHandler<NotesOpenRequestEventArgs>? NotesOpenRequested;
    public event EventHandler<StickyNoteOpenRequestEventArgs>? StickyNoteOpenRequested;
    public event EventHandler<WhiteboardOpenRequestEventArgs>? WhiteboardOpenRequested;
    public event EventHandler<SpreadsheetOpenRequestEventArgs>? SpreadsheetOpenRequested;
#pragma warning disable CS0067 // These Windows UI requests are served differently on Mac (browser / terminal app).
    public event EventHandler<WebViewOpenRequestEventArgs>? WebViewOpenRequested;
    public event EventHandler<SlideshowOpenRequestEventArgs>? SlideshowOpenRequested;
    public event EventHandler<TerminalsOpenRequestEventArgs>? TerminalsOpenRequested;
    public event EventHandler<ServerSshOpenRequestEventArgs>? ServerSshOpenRequested;
#pragma warning restore CS0067
}
