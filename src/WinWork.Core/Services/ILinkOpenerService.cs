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
/// Service interface for opening various types of links
/// </summary>
public interface ILinkOpenerService
{
    /// <summary>
    /// Event fired when a Notes link needs to be opened (requires UI interaction)
    /// </summary>
    event EventHandler<NotesOpenRequestEventArgs>? NotesOpenRequested;
    
    Task<bool> OpenAsync(Link link);
    Task<bool> OpenAsync(string url, LinkType type);
    bool CanOpen(LinkType type);
    bool ValidateLink(string url, LinkType type);
}
