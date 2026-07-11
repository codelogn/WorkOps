using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Event args for Notes opening request
/// </summary>
public class NotesOpenRequestEventArgs : EventArgs
{
    public Link Link { get; }

    public NotesOpenRequestEventArgs(Link link)
    {
        Link = link;
    }
}

/// <summary>
/// Event args for WebView opening request
/// </summary>
public class WebViewOpenRequestEventArgs : EventArgs
{
    public Link Link { get; }

    public WebViewOpenRequestEventArgs(Link link)
    {
        Link = link;
    }
}

/// <summary>
/// Event args for Slideshow opening request
/// </summary>
public class SlideshowOpenRequestEventArgs : EventArgs
{
    public Link Link { get; }
    public SlideshowConfig Config { get; }

    public SlideshowOpenRequestEventArgs(Link link, SlideshowConfig config)
    {
        Link = link;
        Config = config;
    }
}

/// <summary>
/// Event args for StickyNote opening request
/// </summary>
public class StickyNoteOpenRequestEventArgs : EventArgs
{
    public Link Link { get; }

    public StickyNoteOpenRequestEventArgs(Link link)
    {
        Link = link;
    }
}

/// <summary>
/// Event args for Terminals workspace opening request
/// </summary>
public class TerminalsOpenRequestEventArgs : EventArgs
{
    public Link Link { get; }
    public TerminalsConfig? Config { get; }

    public TerminalsOpenRequestEventArgs(Link link, TerminalsConfig? config)
    {
        Link = link;
        Config = config;
    }
}

/// <summary>
/// Event args for a Linux Server's SSH session opening request
/// </summary>
public class ServerSshOpenRequestEventArgs : EventArgs
{
    public Link Link { get; }
    public TerminalProfile Profile { get; }

    public ServerSshOpenRequestEventArgs(Link link, TerminalProfile profile)
    {
        Link = link;
        Profile = profile;
    }
}

/// <summary>
/// Event args for a Whiteboard opening request
/// </summary>
public class WhiteboardOpenRequestEventArgs : EventArgs
{
    public Link Link { get; }
    public WhiteboardConfig Config { get; }

    public WhiteboardOpenRequestEventArgs(Link link, WhiteboardConfig config)
    {
        Link = link;
        Config = config;
    }
}

/// <summary>
/// Event args for a Spreadsheet opening request
/// </summary>
public class SpreadsheetOpenRequestEventArgs : EventArgs
{
    public Link Link { get; }
    public SpreadsheetConfig Config { get; }
    public SpreadsheetOpenContext? OpenContext { get; }
    public string? SearchQuery { get; }

    public SpreadsheetOpenRequestEventArgs(
        Link link,
        SpreadsheetConfig config,
        SpreadsheetOpenContext? openContext = null,
        string? searchQuery = null)
    {
        Link = link;
        Config = config;
        OpenContext = openContext;
        SearchQuery = searchQuery;
    }
}

/// <summary>
/// Service interface for opening various types of links
/// </summary>
public interface ILinkOpenerService
{
    /// <summary>
    /// Event fired when a Notes link needs to be opened (requires UI interaction)
    /// </summary>
    event EventHandler<NotesOpenRequestEventArgs>? NotesOpenRequested;
    
    /// <summary>
    /// Event fired when a WebView link needs to be opened (requires UI interaction)
    /// </summary>
    event EventHandler<WebViewOpenRequestEventArgs>? WebViewOpenRequested;
    
    /// <summary>
    /// Event fired when a Slideshow link needs to be opened (requires UI interaction)
    /// </summary>
    event EventHandler<SlideshowOpenRequestEventArgs>? SlideshowOpenRequested;
    
    /// <summary>
    /// Event fired when a StickyNote link needs to be opened (requires UI interaction)
    /// </summary>
    event EventHandler<StickyNoteOpenRequestEventArgs>? StickyNoteOpenRequested;

    /// <summary>
    /// Event fired when a Terminals workspace needs to be opened (requires UI interaction)
    /// </summary>
    event EventHandler<TerminalsOpenRequestEventArgs>? TerminalsOpenRequested;

    /// <summary>
    /// Event fired when a Linux Server's SSH session needs to be opened (requires UI interaction)
    /// </summary>
    event EventHandler<ServerSshOpenRequestEventArgs>? ServerSshOpenRequested;

    /// <summary>
    /// Event fired when a Whiteboard link needs to be opened (requires UI interaction)
    /// </summary>
    event EventHandler<WhiteboardOpenRequestEventArgs>? WhiteboardOpenRequested;

    /// <summary>
    /// Event fired when a Spreadsheet link needs to be opened (requires UI interaction)
    /// </summary>
    event EventHandler<SpreadsheetOpenRequestEventArgs>? SpreadsheetOpenRequested;

    Task<bool> OpenAsync(Link link);
    Task<bool> OpenAsync(Link link, SpreadsheetOpenContext? spreadsheetOpenContext, string? searchQuery);
    Task<bool> OpenAsync(string url, LinkType type);
    bool CanOpen(LinkType type);
    bool ValidateLink(string url, LinkType type);
}
