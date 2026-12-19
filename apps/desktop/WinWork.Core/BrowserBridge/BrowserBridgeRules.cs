using System.Security.Cryptography;
using System.Text;
using WinWork.Models;

namespace WinWork.Core.BrowserBridge;

/// <summary>
/// Pure, side-effect-free rules used by the Browser Bridge local API:
/// request guards (host / origin / key), URL normalisation, search ranking and folder paths.
/// Kept separate from the Kestrel host so every branch can be unit-tested.
/// </summary>
public static class BrowserBridgeRules
{
    public const int DefaultPort = 5838;
    public const string DefaultFolderName = "Browser";
    public const int MaxNameLength = 300;
    public const int MaxDescriptionLength = 2000;
    public const int MaxSearchResults = 50;
    public const int DefaultSearchResults = 12;

    // ---------------------------------------------------------------- request guards

    /// <summary>
    /// Only loopback host names are accepted. This defeats DNS-rebinding, where a web page
    /// points its own domain at 127.0.0.1 and then calls the API with its own Host header.
    /// </summary>
    public static bool IsAllowedHost(string? hostHeader)
    {
        if (string.IsNullOrWhiteSpace(hostHeader)) return false;
        var host = hostHeader.Trim();

        if (host.StartsWith('['))
        {
            // IPv6 literal: [::1] or [::1]:5838
            var close = host.IndexOf(']');
            if (close < 0) return false;
            host = host[1..close];
        }
        else
        {
            var colon = host.IndexOf(':');
            if (colon >= 0) host = host[..colon];
        }

        return host.Equals("127.0.0.1", StringComparison.Ordinal)
            || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("::1", StringComparison.Ordinal);
    }

    /// <summary>
    /// Browsers always attach an Origin to cross-origin fetches. Web pages therefore can never
    /// pass this check; only browser extensions (Chrome / Edge / Brave all use
    /// <c>chrome-extension://</c>) and non-browser local tools (no Origin) can.
    /// </summary>
    public static bool IsAllowedOrigin(string? origin)
    {
        if (string.IsNullOrEmpty(origin)) return true;
        return origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase)
            && origin.Length > "chrome-extension://".Length;
    }

    /// <summary>Validates an <c>Authorization: Bearer &lt;key&gt;</c> header in constant time.</summary>
    public static bool IsKeyValid(string? authorizationHeader, string? expectedKey)
    {
        if (string.IsNullOrEmpty(expectedKey) || string.IsNullOrEmpty(authorizationHeader)) return false;
        const string prefix = "Bearer ";
        if (!authorizationHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;

        var supplied = Encoding.UTF8.GetBytes(authorizationHeader[prefix.Length..].Trim());
        var expected = Encoding.UTF8.GetBytes(expectedKey);
        return CryptographicOperations.FixedTimeEquals(supplied, expected);
    }

    /// <summary>Generates a 32-character URL-safe pairing key.</summary>
    public static string GenerateKey()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        var sb = new StringBuilder(32);
        foreach (var b in bytes) sb.Append(alphabet[b % alphabet.Length]);
        return sb.ToString();
    }

    // ---------------------------------------------------------------- URL helpers

    /// <summary>True for absolute http(s) URLs — the only kind the extension may save.</summary>
    public static bool IsWebUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    /// <summary>
    /// Canonical form used for duplicate detection: lower-case scheme/host, no default port,
    /// no "www.", no fragment, no trailing slash, http == https. Query is kept (it often
    /// identifies the page). Returns the trimmed input unchanged when it is not a web URL.
    /// </summary>
    public static string NormalizeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return string.Empty;
        var trimmed = url.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return trimmed;

        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        var port = uri.IsDefaultPort ? "" : ":" + uri.Port;
        var path = uri.AbsolutePath.TrimEnd('/');
        return host + port + path + uri.Query;
    }

    /// <summary>Host name without "www." for display, or empty when not a web URL.</summary>
    public static string HostOf(string? url)
    {
        if (!IsWebUrl(url)) return string.Empty;
        var host = new Uri(url!.Trim()).Host.ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    /// <summary>Trims, collapses whitespace runs and clips to <paramref name="max"/> characters.</summary>
    public static string Clip(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        var lastWasSpace = false;
        foreach (var ch in value.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!lastWasSpace) sb.Append(' ');
                lastWasSpace = true;
            }
            else
            {
                sb.Append(ch);
                lastWasSpace = false;
            }
        }
        var s = sb.ToString();
        return s.Length <= max ? s : s[..max].TrimEnd();
    }

    public static int ClampLimit(int? requested)
    {
        if (requested is null or <= 0) return DefaultSearchResults;
        return Math.Min(requested.Value, MaxSearchResults);
    }

    // ---------------------------------------------------------------- links & folders

    /// <summary>A link the extension can open: a WebUrl with an http(s) URL.</summary>
    public static bool IsSearchableWebLink(Link link) =>
        link.Type == LinkType.WebUrl && IsWebUrl(link.Url);

    /// <summary>
    /// Builds "Parent / Child" display paths for every folder, sorted case-insensitively.
    /// Cycles and missing parents are tolerated (the chain simply stops).
    /// </summary>
    public static IReadOnlyList<BridgeFolder> BuildFolderPaths(IEnumerable<Link> allLinks)
    {
        var folders = allLinks.Where(l => l.Type == LinkType.Folder).ToList();
        var byId = folders.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First());
        return folders
            .Select(f => new BridgeFolder(f.Id, FolderPath(f.Id, byId)))
            .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Path of folder <paramref name="folderId"/> using a pre-built folder map.</summary>
    public static string FolderPath(int? folderId, IReadOnlyDictionary<int, Link> foldersById)
    {
        if (folderId is null) return string.Empty;
        var parts = new List<string>();
        var seen = new HashSet<int>();
        int? current = folderId;
        while (current is int id && foldersById.TryGetValue(id, out var folder) && seen.Add(id))
        {
            parts.Add(folder.Name);
            current = folder.ParentId;
        }
        parts.Reverse();
        return string.Join(" / ", parts);
    }

    /// <summary>
    /// Ranks web links against a free-text query. Every whitespace-separated token must match
    /// somewhere (name, URL, description or notes); matches in the name weigh most.
    /// An empty query returns favourites and most-used links first.
    /// </summary>
    public static IReadOnlyList<Link> RankWebLinks(IEnumerable<Link> links, string? query, int limit)
    {
        var candidates = links.Where(IsSearchableWebLink);
        var tokens = (query ?? string.Empty)
            .ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length == 0)
        {
            return candidates
                .OrderByDescending(l => l.IsFavorite)
                .ThenByDescending(l => l.AccessCount)
                .ThenByDescending(l => l.LastAccessedAt ?? l.UpdatedAt)
                .ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
                .Take(limit)
                .ToList();
        }

        var scored = new List<(Link Link, double Score)>();
        foreach (var link in candidates)
        {
            var score = Score(link, tokens);
            if (score > 0) scored.Add((link, score));
        }

        return scored
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Link.Name, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(s => s.Link)
            .ToList();
    }

    /// <summary>Score for one link; 0 means at least one token did not match anywhere.</summary>
    public static double Score(Link link, IReadOnlyList<string> tokens)
    {
        var name = link.Name?.ToLowerInvariant() ?? string.Empty;
        var url = link.Url?.ToLowerInvariant() ?? string.Empty;
        var host = HostOf(link.Url);
        var description = link.Description?.ToLowerInvariant() ?? string.Empty;
        var notes = (link.NotesSearchText ?? link.Notes)?.ToLowerInvariant() ?? string.Empty;

        double total = 0;
        foreach (var token in tokens)
        {
            double best = 0;
            if (name.StartsWith(token, StringComparison.Ordinal)) best = 40;
            else if (ContainsAtWordStart(name, token)) best = 25;
            else if (name.Contains(token, StringComparison.Ordinal)) best = 15;

            if (best < 10 && host.Contains(token, StringComparison.Ordinal)) best = 10;
            if (best < 6 && url.Contains(token, StringComparison.Ordinal)) best = 6;
            if (best < 3 && description.Contains(token, StringComparison.Ordinal)) best = 3;
            if (best < 1 && notes.Contains(token, StringComparison.Ordinal)) best = 1;

            if (best == 0) return 0;
            total += best;
        }

        if (link.IsFavorite) total += 5;
        total += Math.Log(1 + Math.Max(0, link.AccessCount)) * 2;
        return total;
    }

    private static bool ContainsAtWordStart(string haystack, string token)
    {
        var index = haystack.IndexOf(token, StringComparison.Ordinal);
        while (index > 0)
        {
            if (!char.IsLetterOrDigit(haystack[index - 1])) return true;
            index = haystack.IndexOf(token, index + 1, StringComparison.Ordinal);
        }
        return false;
    }
}
