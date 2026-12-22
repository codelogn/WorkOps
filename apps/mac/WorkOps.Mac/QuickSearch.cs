using WinWork.Models;
using WorkOps.Mac.Views;

namespace WorkOps.Mac;

/// <summary>
/// Ranking for the global search box: the best few items for what has been typed so far. Pure, so it is
/// tested without a Mac. Name matches beat URL, tag and note matches; ties go to the item opened most recently.
/// </summary>
public static class QuickSearch
{
    public const int DefaultLimit = 12;

    public static IReadOnlyList<Link> Rank(IEnumerable<Link> library, string? query, int limit = DefaultLimit)
    {
        var q = (query ?? "").Trim();
        var candidates = library.Where(l => l.Type != LinkType.ToDo);
        if (q.Length == 0)
            return candidates.Where(l => l.Type != LinkType.Folder && l.LastAccessedAt != null)
                .OrderByDescending(l => l.LastAccessedAt).ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase).Take(limit).ToArray();
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return candidates.Select(l => (Link: l, Score: Score(l, q, words))).Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Link.LastAccessedAt ?? DateTime.MinValue)
            .ThenByDescending(x => x.Link.AccessCount)
            .ThenBy(x => x.Link.Name, StringComparer.OrdinalIgnoreCase)
            .Take(limit).Select(x => x.Link).ToArray();
    }

    /// <summary>0 means no match. Every typed word must appear somewhere in the item.</summary>
    public static int Score(Link link, string query, string[]? words = null)
    {
        words ??= query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return 0;
        var name = link.Name ?? "";
        if (!words.All(w => LinkTreeModel.Matches(link, w))) return 0;
        int score;
        if (name.Equals(query, StringComparison.OrdinalIgnoreCase)) score = 100;
        else if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase)) score = 80;
        else if (name.Split(' ', '-', '_', '.', '/').Any(part => part.StartsWith(query, StringComparison.OrdinalIgnoreCase))) score = 60;
        else if (name.Contains(query, StringComparison.OrdinalIgnoreCase)) score = 50;
        else if (words.All(w => name.Contains(w, StringComparison.OrdinalIgnoreCase))) score = 40;
        else if ((link.Url ?? "").Contains(query, StringComparison.OrdinalIgnoreCase)) score = 30;
        else score = 10; // Tags, note text, or words spread across fields.
        if (link.IsFavorite) score += 5;
        if (link.Type == LinkType.Folder) score -= 5;
        return Math.Max(score, 1);
    }

    /// <summary>The second line of a result: what kind of item it is and where it points.</summary>
    public static string Detail(Link link)
    {
        var kind = link.Type switch
        {
            LinkType.WebUrl => "Website", LinkType.FilePath => "File", LinkType.FolderPath => "Folder path",
            LinkType.Folder => "Folder", LinkType.StickyNote => "Sticky note", LinkType.Application => "App",
            LinkType.Server => "Server", var other => other.ToString()
        };
        var target = link.Type is LinkType.Notes or LinkType.StickyNote ? "" : link.Url ?? "";
        return target.Length == 0 ? kind : kind + " · " + target;
    }
}
