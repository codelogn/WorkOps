using System.Text.Json;
using System.Text.RegularExpressions;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services.Components;

public class WebSearchComponent : IAppComponent
{
    private static readonly HttpClient _httpClient = new HttpClient();

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<WebSearchConfig>(configuration) ?? new WebSearchConfig();
        var outputs = new Dictionary<string, object>();

        try
        {
            // Replace variables in query
            var query = ReplaceVariables(config.Query ?? "", inputs);

            if (string.IsNullOrEmpty(query))
            {
                outputs["Success"] = false;
                outputs["Error"] = "Query is required";
                return outputs;
            }

            var searchEngine = config.SearchEngine?.ToLower() ?? "google";
            var maxResults = config.MaxResults > 0 ? config.MaxResults : 10;

            // Get search URL based on engine
            var searchUrl = GetSearchUrl(searchEngine, query);

            // Fetch search results
            var results = await FetchSearchResultsAsync(searchUrl, maxResults, cancellationToken);

            outputs["Success"] = true;
            outputs["Results"] = results;
            outputs["ResultCount"] = results.Count;
            outputs["SearchUrl"] = searchUrl;
        }
        catch (Exception ex)
        {
            outputs["Success"] = false;
            outputs["Error"] = ex.Message;
        }

        return outputs;
    }

    private string GetSearchUrl(string engine, string query)
    {
        var encodedQuery = Uri.EscapeDataString(query);
        
        return engine switch
        {
            "google" => $"https://www.google.com/search?q={encodedQuery}",
            "bing" => $"https://www.bing.com/search?q={encodedQuery}",
            "duckduckgo" => $"https://duckduckgo.com/?q={encodedQuery}",
            _ => $"https://www.google.com/search?q={encodedQuery}"
        };
    }

    private async Task<List<SearchResult>> FetchSearchResultsAsync(
        string url, 
        int maxResults, 
        CancellationToken cancellationToken)
    {
        var results = new List<SearchResult>();

        try
        {
            // Set user agent to avoid being blocked
            _httpClient.DefaultRequestHeaders.Clear();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");

            var html = await _httpClient.GetStringAsync(url, cancellationToken);

            // Simple regex-based extraction (not perfect but works for basic cases)
            // For production, consider using HtmlAgilityPack or AngleSharp
            
            // Extract Google search results
            var titlePattern = @"<h3[^>]*>([^<]+)</h3>";
            var linkPattern = @"<a[^>]*href=""([^""]+)""[^>]*>";
            
            var titleMatches = Regex.Matches(html, titlePattern);
            var linkMatches = Regex.Matches(html, linkPattern);

            for (int i = 0; i < Math.Min(titleMatches.Count, maxResults); i++)
            {
                var title = titleMatches[i].Groups[1].Value;
                var link = i < linkMatches.Count ? linkMatches[i].Groups[1].Value : "";

                // Clean up link (remove Google redirect)
                if (link.Contains("/url?q="))
                {
                    var match = Regex.Match(link, @"/url\?q=([^&]+)");
                    if (match.Success)
                        link = Uri.UnescapeDataString(match.Groups[1].Value);
                }

                if (!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(link) && link.StartsWith("http"))
                {
                    results.Add(new SearchResult
                    {
                        Title = System.Net.WebUtility.HtmlDecode(title),
                        Url = link,
                        Position = results.Count + 1
                    });
                }
            }
        }
        catch
        {
            // If scraping fails, return URL only
            results.Add(new SearchResult
            {
                Title = "Search Results",
                Url = url,
                Position = 1
            });
        }

        return results;
    }

    private string ReplaceVariables(string text, Dictionary<string, object> variables)
    {
        foreach (var kvp in variables)
        {
            text = text.Replace($"{{{kvp.Key}}}", kvp.Value?.ToString() ?? "");
        }
        return text;
    }
}

public class WebSearchConfig
{
    public string? Query { get; set; }
    public string SearchEngine { get; set; } = "google"; // google, bing, duckduckgo
    public int MaxResults { get; set; } = 10;
}

public class SearchResult
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public int Position { get; set; }
}
