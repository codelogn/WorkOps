using WinWork.Models;

namespace WorkOps.Mac;

/// <summary>
/// Something another app asked WorkOps to save: a web page from Safari (the Share menu shortcut or the
/// bookmarklet open a <c>workops://add</c> link) or a file or folder from Finder (dropped on the Dock icon or
/// Open With). Nothing is saved until the user confirms it in the Save to WorkOps window, so a web page that
/// opens a <c>workops://</c> link can never add items by itself.
/// </summary>
public sealed record ShareRequest(string Name, string Target, LinkType Type)
{
    public const string Scheme = "workops";
    public const int MaxNameLength = 200;
    public const int MaxTargetLength = 4096;

    /// <summary>
    /// Bookmarklet for Safari's Favorites bar (and any other browser): sends the open page's address and title.
    /// </summary>
    public const string Bookmarklet =
        "javascript:location.href='workops://add?url='+encodeURIComponent(location.href)+'&title='+encodeURIComponent(document.title)";

    /// <summary>
    /// Reads <c>workops://add?url=…&amp;title=…</c>, <c>workops://add?file=/path</c> or <c>workops://add?text=…</c>
    /// (what the Shortcuts share-sheet action sends: a URL, a path or text that holds a URL).
    /// </summary>
    public static ShareRequest? FromUri(Uri? uri, Func<string, bool>? isDirectory = null)
    {
        if (uri == null || !uri.IsAbsoluteUri || !string.Equals(uri.Scheme, Scheme, StringComparison.OrdinalIgnoreCase)) return null;
        var action = (uri.Host.Length > 0 ? uri.Host : uri.AbsolutePath.Trim('/')).ToLowerInvariant();
        if (action is not ("add" or "save")) return null;
        var query = ParseQuery(uri.Query);
        query.TryGetValue("title", out var title);
        if (query.TryGetValue("url", out var url) && FromWeb(url, title) is { } web) return web;
        if (query.TryGetValue("file", out var file) && FromPath(file, title, isDirectory) is { } path) return path;
        if (query.TryGetValue("text", out var text)) return FromText(text, title, isDirectory);
        return null;
    }

    /// <summary>A shared piece of text: a web address, a file path or URL, or text with a web address inside.</summary>
    public static ShareRequest? FromText(string? text, string? title = null, Func<string, bool>? isDirectory = null)
    {
        var value = (text ?? "").Trim();
        if (value.Length == 0 || value.Length > MaxTargetLength) return null;
        if (FromWeb(value, title) is { } web) return web;
        if (FromPath(value, title, isDirectory) is { } path) return path;
        var found = value.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => FromWeb(word.Trim('<', '>', '(', ')', '"', '\''), title)).FirstOrDefault(r => r != null);
        if (found == null) return null;
        // Text such as "Great article https://…" keeps the words as the name when no title came with it.
        var words = value.Replace(found.Target, "").Trim();
        return string.IsNullOrWhiteSpace(title) && words.Length > 0 ? found with { Name = Clip(words) } : found;
    }

    public static ShareRequest? FromWeb(string? url, string? title)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > MaxTargetLength ||
            !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0)
            return null;
        var name = string.IsNullOrWhiteSpace(title) ? uri.Host + (uri.AbsolutePath.Length > 1 ? uri.AbsolutePath.TrimEnd('/') : "") : title;
        return new(Clip(name), uri.AbsoluteUri, LinkType.WebUrl);
    }

    /// <summary>An absolute path (or file:// URL) becomes a File, Folder path or App item.</summary>
    public static ShareRequest? FromPath(string? path, string? title, Func<string, bool>? isDirectory = null)
    {
        var value = (path ?? "").Trim();
        if (value.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(value, UriKind.Absolute, out var fileUri))
            value = fileUri.LocalPath;
        if (value.Length == 0 || value.Length > MaxTargetLength || !value.StartsWith('/') || value.Contains('\0') ||
            value.Split('/').Contains("..")) return null;
        value = value.Length > 1 ? value.TrimEnd('/') : value;
        isDirectory ??= Directory.Exists;
        var type = value.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? LinkType.Application
            : isDirectory(value) ? LinkType.FolderPath : LinkType.FilePath;
        var name = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(value) : title;
        if (type == LinkType.Application && string.IsNullOrWhiteSpace(title)) name = Path.GetFileNameWithoutExtension(value);
        return new(Clip(string.IsNullOrEmpty(name) ? value : name), value, type);
    }

    private static string Clip(string name)
    {
        var clean = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > MaxNameLength ? clean[..MaxNameLength] : clean;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            var key = Uri.UnescapeDataString((eq < 0 ? pair : pair[..eq]).Replace('+', ' '));
            var value = eq < 0 ? "" : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            result.TryAdd(key, value); // The first value wins; a repeated key cannot override it.
        }
        return result;
    }
}
