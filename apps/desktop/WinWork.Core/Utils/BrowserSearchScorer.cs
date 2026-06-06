namespace WinWork.Core.Utils;

/// <summary>
/// Pure scoring logic for browser tab search. No WPF or P/Invoke dependencies.
/// </summary>
public static class BrowserSearchScorer
{
    /// <summary>
    /// Scores how well a browser tab matches a query.
    /// Returns 0 for no match; higher = better.
    /// Tiers:
    ///   50000 exact domain match
    ///   40000 domain substring
    ///   10000 title exact substring
    ///    5000 URL path substring
    ///   1-9999 fuzzy title
    /// </summary>
    public static int ScoreMatch(string title, string url, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return 0;

        var q = query.Trim();

        if (!string.IsNullOrEmpty(url) &&
            Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var domain = uri.Host.ToLowerInvariant();
            if (domain.StartsWith("www.")) domain = domain[4..];

            if (domain.Equals(q, StringComparison.OrdinalIgnoreCase))
                return 50000;

            var domainIdx = domain.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (domainIdx >= 0)
                return 40000 - domainIdx;

            var path = uri.PathAndQuery.ToLowerInvariant();
            var pathIdx = path.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (pathIdx >= 0)
                return Math.Max(0, 5000 - pathIdx);
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            var idx = title.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
                return 10000 - idx;

            return FuzzyScore(title.ToLowerInvariant(), q.ToLowerInvariant());
        }

        return 0;
    }

    private static int FuzzyScore(string title, string query)
    {
        int qi = 0, consecutive = 0, bonus = 0, ti = 0;

        while (ti < title.Length && qi < query.Length)
        {
            if (title[ti] == query[qi])
            {
                consecutive++;
                bonus += consecutive * consecutive;
                qi++;
            }
            else
            {
                consecutive = 0;
            }
            ti++;
        }

        if (qi < query.Length)
            return 0;

        return Math.Min(9999, 100 + bonus);
    }
}
