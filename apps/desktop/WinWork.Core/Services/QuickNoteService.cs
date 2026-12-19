using System.Globalization;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>Creates independent, searchable sticky notes in the root Quick Notes folder.</summary>
public sealed class QuickNoteService
{
    private readonly ILinkService _links;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    public QuickNoteService(ILinkService links, TimeProvider? clock = null)
    {
        _links = links;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<Link> SaveAsync(string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(content);
        await _saveLock.WaitAsync();
        try
        {
            // Re-query instead of caching an ID: the folder may have been moved or deleted.
            var roots = await _links.GetRootLinksAsync();
            var folder = roots.FirstOrDefault(l => l.Type == LinkType.Folder &&
                string.Equals(l.Name, "Quick Notes", StringComparison.OrdinalIgnoreCase));
            folder ??= await _links.CreateLinkAsync(new Link
            {
                Name = "Quick Notes",
                Type = LinkType.Folder,
                SortOrder = await _links.GetMaxSortOrderAsync(null) + 1
            });

            var firstLine = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .First(line => !string.IsNullOrWhiteSpace(line)).Trim();
            if (firstLine.Length > 80)
                firstLine = firstLine[..80];
            var timestamp = _clock.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            return await _links.CreateLinkAsync(new Link
            {
                Name = $"{firstLine} · {timestamp}",
                Type = LinkType.StickyNote,
                ParentId = folder.Id,
                SortOrder = await _links.GetMaxSortOrderAsync(folder.Id) + 1,
                // Plain/Markdown is one of the supported Notes formats. StickyNoteWindow
                // falls back to displaying it verbatim and can later save it as rich text.
                Notes = content,
                NotesSearchText = content
            });
        }
        finally
        {
            _saveLock.Release();
        }
    }
}
