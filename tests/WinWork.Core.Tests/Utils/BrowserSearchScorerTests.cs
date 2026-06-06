using WinWork.Core.Utils;

namespace WinWork.Core.Tests.Utils;

public class BrowserSearchScorerTests
{
    // ── Tier ordering ───────────────────────────────────────────────────────────

    [Fact]
    public void Domain_beats_title_beats_path_beats_fuzzy()
    {
        var domainScore  = BrowserSearchScorer.ScoreMatch("GitHub · Build software better", "https://github.com/user/repo", "github");
        var titleScore   = BrowserSearchScorer.ScoreMatch("GitHub Actions tutorial",          string.Empty,                   "github");
        var pathScore    = BrowserSearchScorer.ScoreMatch("Pull Requests",                    "https://example.com/github/pr", "github");
        var fuzzyScore   = BrowserSearchScorer.ScoreMatch("Git Hub repository info",          string.Empty,                   "github");

        Assert.True(domainScore > titleScore,  $"domain ({domainScore}) should beat title ({titleScore})");
        Assert.True(titleScore  > pathScore,   $"title ({titleScore}) should beat path ({pathScore})");
        Assert.True(pathScore   > fuzzyScore,  $"path ({pathScore}) should beat fuzzy ({fuzzyScore})");
        Assert.True(fuzzyScore  > 0,           $"fuzzy should match but got 0");
    }

    // ── Domain exact match ───────────────────────────────────────────────────

    [Fact]
    public void Exact_domain_returns_50000()
    {
        var score = BrowserSearchScorer.ScoreMatch("GitHub", "https://github.com/user/repo", "github.com");
        Assert.Equal(50000, score);
    }

    [Fact]
    public void Domain_without_www_prefix_is_matched()
    {
        var score = BrowserSearchScorer.ScoreMatch("Google", "https://www.google.com/", "google.com");
        Assert.Equal(50000, score);
    }

    // ── Domain substring match ───────────────────────────────────────────────

    [Fact]
    public void Domain_substring_is_in_40000_range()
    {
        var score = BrowserSearchScorer.ScoreMatch("Something", "https://stackoverflow.com/questions/123", "overflow");
        Assert.True(score >= 39000 && score < 50000, $"Expected domain-substring tier, got {score}");
    }

    // ── Title exact substring ────────────────────────────────────────────────

    [Fact]
    public void Title_exact_at_position_0_returns_10000()
    {
        var score = BrowserSearchScorer.ScoreMatch("GitHub: Where the world builds software", string.Empty, "github");
        Assert.Equal(10000, score);
    }

    [Fact]
    public void Title_exact_penalised_by_position()
    {
        var s0 = BrowserSearchScorer.ScoreMatch("github start", string.Empty, "git");
        var s1 = BrowserSearchScorer.ScoreMatch("My github page", string.Empty, "git");
        Assert.True(s0 > s1, "Match at position 0 should score higher than match at position 3");
    }

    // ── URL path substring ───────────────────────────────────────────────────

    [Fact]
    public void Path_match_is_in_5000_range()
    {
        var score = BrowserSearchScorer.ScoreMatch("Documentation", "https://docs.example.com/api/reference", "api");
        // "api" appears in domain? No — "docs.example.com" doesn't contain "api".
        // "api" appears in path? Yes — "/api/reference".
        Assert.True(score > 0 && score < 10000, $"Expected path tier, got {score}");
    }

    // ── Fuzzy match ──────────────────────────────────────────────────────────

    [Fact]
    public void Fuzzy_match_returns_positive_score()
    {
        var score = BrowserSearchScorer.ScoreMatch("Stack Overflow Questions", string.Empty, "stkovf");
        Assert.True(score > 0 && score < 10000);
    }

    [Fact]
    public void Fuzzy_no_match_returns_zero()
    {
        var score = BrowserSearchScorer.ScoreMatch("GitHub", string.Empty, "zzz");
        Assert.Equal(0, score);
    }

    // ── Edge cases ───────────────────────────────────────────────────────────

    [Fact]
    public void Empty_query_returns_zero()
    {
        Assert.Equal(0, BrowserSearchScorer.ScoreMatch("GitHub", "https://github.com", string.Empty));
        Assert.Equal(0, BrowserSearchScorer.ScoreMatch("GitHub", "https://github.com", "   "));
    }

    [Fact]
    public void Empty_title_and_url_returns_zero()
    {
        Assert.Equal(0, BrowserSearchScorer.ScoreMatch(string.Empty, string.Empty, "github"));
    }

    [Fact]
    public void Query_matched_in_url_but_not_title_still_scores()
    {
        var score = BrowserSearchScorer.ScoreMatch("My favourite site", "https://github.com/dashboard", "github");
        Assert.True(score >= 40000, $"Domain match expected, got {score}");
    }
}
