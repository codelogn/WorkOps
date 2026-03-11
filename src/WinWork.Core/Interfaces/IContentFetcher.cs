using WinWork.Models;

namespace WinWork.Core.Interfaces;

public interface IContentFetcher
{
    bool CanFetch(LinkType type);
    Task<string?> FetchAsync(Link link);
}
