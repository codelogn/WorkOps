using System.Diagnostics;
using System.Text.RegularExpressions;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

public class ContentFetcher : IContentFetcher
{
    private static readonly HttpClient _httpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    private static readonly HashSet<LinkType> _fetchableTypes = new()
    {
        LinkType.WebUrl,
        LinkType.WebView,
        LinkType.FilePath,
        LinkType.Notes,
        LinkType.StickyNote
    };

    public bool CanFetch(LinkType type) => _fetchableTypes.Contains(type);

    public async Task<string?> FetchAsync(Link link)
    {
        if (!CanFetch(link.Type))
            return null;

        try
        {
            return link.Type switch
            {
                LinkType.Notes or LinkType.StickyNote => link.Notes,
                LinkType.FilePath => await FetchFileAsync(link.Url),
                LinkType.WebUrl or LinkType.WebView => await FetchWebAsync(link.Url),
                _ => null
            };
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"ContentFetcher.FetchAsync error for link {link.Id}: {ex.Message}");
            return null;
        }
    }

    private static async Task<string?> FetchFileAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        return await File.ReadAllTextAsync(path);
    }

    private static async Task<string?> FetchWebAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        // Validate URL to prevent SSRF - only allow http/https schemes
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https"))
            return null;

        var html = await _httpClient.GetStringAsync(uri);
        return StripHtml(html);
    }

    private static string StripHtml(string html)
    {
        // Remove script and style blocks
        html = Regex.Replace(html, @"<script[^>]*>[\s\S]*?</script>", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"<style[^>]*>[\s\S]*?</style>", "", RegexOptions.IgnoreCase);
        // Remove HTML tags
        html = Regex.Replace(html, @"<[^>]+>", " ");
        // Decode HTML entities
        html = System.Net.WebUtility.HtmlDecode(html);
        // Collapse whitespace
        html = Regex.Replace(html, @"\s+", " ").Trim();
        return html;
    }
}
