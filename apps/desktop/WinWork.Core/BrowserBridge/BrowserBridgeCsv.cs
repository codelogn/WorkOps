using System.Globalization;
using System.Text;
using WinWork.Models;

namespace WinWork.Core.BrowserBridge;

/// <summary>
/// Builds the CSV the browser extension downloads as "Export bookmarks". Pure and RFC 4180-style:
/// CRLF line endings, fields quoted when needed, embedded quotes doubled. Cells that a spreadsheet
/// would run as a formula (=, +, -, @, tab, CR) are prefixed with an apostrophe, because names and
/// descriptions come from arbitrary web pages.
/// </summary>
public static class BrowserBridgeCsv
{
    public static readonly IReadOnlyList<string> Columns = new[]
    {
        "Name", "URL", "Description", "Folder", "Favorite", "CreatedAt", "UpdatedAt", "LastOpenedAt", "OpenCount",
    };

    /// <summary>All web links (http/https WebUrl items) as CSV, ordered by folder path, then position, then name.</summary>
    public static string Build(IEnumerable<Link> allLinks, out int count)
    {
        var all = allLinks.ToList();
        var folders = all.Where(l => l.Type == LinkType.Folder)
                         .GroupBy(l => l.Id)
                         .ToDictionary(g => g.Key, g => g.First());

        var rows = all
            .Where(BrowserBridgeRules.IsSearchableWebLink)
            .Select(l => (Link: l, Folder: BrowserBridgeRules.FolderPath(l.ParentId, folders)))
            .OrderBy(r => r.Folder, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Link.SortOrder)
            .ThenBy(r => r.Link.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var sb = new StringBuilder();
        AppendRow(sb, Columns);
        foreach (var (link, folder) in rows)
        {
            AppendRow(sb, new[]
            {
                link.Name,
                link.Url,
                link.Description,
                folder,
                link.IsFavorite ? "Yes" : "No",
                IsoUtc(link.CreatedAt),
                IsoUtc(link.UpdatedAt),
                IsoUtc(link.LastAccessedAt),
                link.AccessCount.ToString(CultureInfo.InvariantCulture),
            });
        }

        count = rows.Count;
        return sb.ToString();
    }

    /// <summary>workops-bookmarks-2026-12-17.csv (the user's local date).</summary>
    public static string FileName(DateTime localNow) =>
        $"workops-bookmarks-{localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.csv";

    /// <summary>Escapes one cell: neutralises formula triggers, then quotes if it holds , " CR LF or edge spaces.</summary>
    public static string Field(string? value)
    {
        var v = value ?? string.Empty;
        if (v.Length > 0 && "=+-@\t\r".IndexOf(v[0]) >= 0)
            v = "'" + v;

        var needsQuotes = v.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0
                          || (v.Length > 0 && (v[0] == ' ' || v[^1] == ' '));
        return needsQuotes ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }

    /// <summary>ISO 8601 UTC ("2026-12-17T08:30:00Z"); empty for null. Unspecified kinds are stored UTC.</summary>
    public static string IsoUtc(DateTime? value)
    {
        if (value is not DateTime d) return string.Empty;
        var utc = d.Kind switch
        {
            DateTimeKind.Utc => d,
            DateTimeKind.Local => d.ToUniversalTime(),
            _ => DateTime.SpecifyKind(d, DateTimeKind.Utc),
        };
        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    private static void AppendRow(StringBuilder sb, IEnumerable<string?> cells)
    {
        sb.Append(string.Join(",", cells.Select(Field)));
        sb.Append("\r\n");
    }
}
