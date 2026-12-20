namespace WinWork.Core.Services;

public enum RecentItemKind { File, App, Site }

public sealed record RecentItem(string Name, string Target, DateTimeOffset AccessedAt, RecentItemKind Kind);
public sealed record RecentTarget(string Name, string Target, DateTimeOffset AccessedAt, bool Exists);
public sealed record BrowserHistoryEntry(string Url, string Title, long LastVisitTime);

/// <summary>OS reads live behind this seam; merging never touches the filesystem or browser.</summary>
public interface IRecentItemsSource
{
    IReadOnlyList<RecentTarget> ReadRecentTargets();
    IReadOnlyList<BrowserHistoryEntry> ReadBrowserHistory();
}

public sealed class RecentItemsService(IRecentItemsSource source)
{
    public IReadOnlyList<RecentItem> Read(bool includeWebsites = false)
        => Merge(source.ReadRecentTargets(),
            includeWebsites ? source.ReadBrowserHistory() : Array.Empty<BrowserHistoryEntry>());

    /// <summary>Newest occurrence wins. File paths ignore case; URL paths retain case.</summary>
    public static IReadOnlyList<RecentItem> Merge(
        IEnumerable<RecentTarget> targets, IEnumerable<BrowserHistoryEntry> history)
    {
        var files = targets
            .Where(t => t.Exists && !string.IsNullOrWhiteSpace(t.Target))
            .Select(t => new RecentItem(
                string.IsNullOrWhiteSpace(t.Name) ? t.Target : t.Name, t.Target, t.AccessedAt,
                (t.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    || t.Target.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                    ? RecentItemKind.App : RecentItemKind.File))
            .OrderByDescending(t => t.AccessedAt)
            .DistinctBy(t => t.Target, StringComparer.OrdinalIgnoreCase);
        var sites = new List<RecentItem>();
        foreach (var row in history)
        {
            if (!Uri.TryCreate(row.Url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                FromWebKitTime(row.LastVisitTime) is not { } time)
                continue;
            sites.Add(new RecentItem(string.IsNullOrWhiteSpace(row.Title) ? uri.Host : row.Title,
                row.Url, time, RecentItemKind.Site));
        }

        return files.Concat(sites.OrderByDescending(t => t.AccessedAt)
                .DistinctBy(t => t.Target, StringComparer.Ordinal))
            .GroupBy(t => t.Kind)
            .SelectMany(g => g.OrderByDescending(t => t.AccessedAt).Take(50))
            .OrderByDescending(t => t.AccessedAt)
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Chromium stores microseconds since 1601-01-01 UTC, not the Unix epoch.</summary>
    public static DateTimeOffset? FromWebKitTime(long microseconds)
    {
        if (microseconds <= 0) return null;
        try
        {
            return new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.Zero)
                .AddTicks(checked(microseconds * 10));
        }
        catch (ArgumentOutOfRangeException) { return null; }
        catch (OverflowException) { return null; }
    }

    public static string RelativeTime(DateTimeOffset accessedAt, DateTimeOffset now)
    {
        var age = now - accessedAt;
        if (age.TotalMinutes < 1) return "Just now";
        if (age.TotalHours < 1) return $"{(int)age.TotalMinutes}m ago";
        if (age.TotalDays < 1) return $"{(int)age.TotalHours}h ago";
        return $"{(int)age.TotalDays}d ago";
    }
}
