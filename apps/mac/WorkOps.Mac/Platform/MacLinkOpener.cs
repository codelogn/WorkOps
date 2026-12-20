using WinWork.Core.Services;
using WinWork.Models;

namespace WorkOps.Mac.Platform;

public sealed class MacLinkOpener(IMacProcess process) : ILinkOpenerService
{
    public static readonly LinkType[] SupportedTypes =
        [LinkType.WebUrl, LinkType.FilePath, LinkType.Application, LinkType.FolderPath,
         LinkType.Folder, LinkType.Notes, LinkType.StickyNote];
    public bool CanOpen(LinkType type) => SupportedTypes.Contains(type);
    public bool ValidateLink(string url, LinkType type) =>
        type == LinkType.WebUrl
            ? Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            : type is LinkType.FilePath or LinkType.FolderPath or LinkType.Application &&
              !string.IsNullOrWhiteSpace(url) && Path.IsPathFullyQualified(url) && !url.Contains('\0');
    public Task<bool> OpenAsync(Link link) => OpenAsync(link, null, null);
    public async Task<bool> OpenAsync(Link link, SpreadsheetOpenContext? context, string? query)
    {
        if (link.Type == LinkType.Notes) { NotesOpenRequested?.Invoke(this, new(link)); return true; }
        if (link.Type == LinkType.StickyNote) { StickyNoteOpenRequested?.Invoke(this, new(link)); return true; }
        return await OpenAsync(link.Url ?? "", link.Type);
    }
    public async Task<bool> OpenAsync(string url, LinkType type)
    {
        if (!ValidateLink(url, type)) return false;
        if (type != LinkType.WebUrl && !File.Exists(url) && !Directory.Exists(url))
            throw new FileNotFoundException("This path is not available on this Mac.", url);
        var result = await process.RunAsync("/usr/bin/open", [url]);
        if (result.ExitCode != 0) throw new IOException("macOS could not open this item.");
        return true;
    }
    public event EventHandler<NotesOpenRequestEventArgs>? NotesOpenRequested;
    public event EventHandler<StickyNoteOpenRequestEventArgs>? StickyNoteOpenRequested;
#pragma warning disable CS0067 // Unsupported UI features are never advertised by this host.
    public event EventHandler<WebViewOpenRequestEventArgs>? WebViewOpenRequested;
    public event EventHandler<SlideshowOpenRequestEventArgs>? SlideshowOpenRequested;
    public event EventHandler<TerminalsOpenRequestEventArgs>? TerminalsOpenRequested;
    public event EventHandler<ServerSshOpenRequestEventArgs>? ServerSshOpenRequested;
    public event EventHandler<WhiteboardOpenRequestEventArgs>? WhiteboardOpenRequested;
    public event EventHandler<SpreadsheetOpenRequestEventArgs>? SpreadsheetOpenRequested;
#pragma warning restore CS0067
}
