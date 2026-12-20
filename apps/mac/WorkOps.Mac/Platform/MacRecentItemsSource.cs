using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.Sqlite;
using WinWork.Core.Services;

namespace WorkOps.Mac.Platform;

/// <summary>Best-effort, read-only Spotlight and explicitly opted-in Chromium history.</summary>
public sealed class MacRecentItemsSource(IMacProcess process) : IRecentItemsSource
{
    public static IReadOnlyList<string> ParseSpotlightPaths(string output) =>
        output.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathFullyQualified).Distinct(StringComparer.Ordinal).ToArray();

    public static DateTimeOffset? ParseLastUsedDate(string output) =>
        DateTimeOffset.TryParseExact(output.Trim().Trim('"'), "yyyy-MM-dd HH:mm:ss zzz",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public IReadOnlyList<RecentTarget> ReadRecentTargets()
    {
        var result = new List<RecentTarget>();
        try
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var found = process.RunAsync("/usr/bin/mdfind",
                ["-0", "-onlyin", home, "kMDItemLastUsedDate >= $time.today(-7)"]).GetAwaiter().GetResult();
            if (found.ExitCode != 0) return result;
            var budget = Stopwatch.StartNew();
            foreach (var path in ParseSpotlightPaths(found.Output).Take(200))
            {
                if (budget.Elapsed > TimeSpan.FromSeconds(5)) break;
                // Only show files and application bundles; not unrelated directories.
                if (!File.Exists(path) && !(path.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
                        && Directory.Exists(path))) continue;
                var date = process.RunAsync("/usr/bin/mdls",
                    ["-raw", "-name", "kMDItemLastUsedDate", path]).GetAwaiter().GetResult();
                if (date.ExitCode == 0 && ParseLastUsedDate(date.Output) is { } lastUsed)
                    result.Add(new(Path.GetFileName(path), path, lastUsed, true));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or OperationCanceledException or PlatformNotSupportedException) { }
        return result;
    }

    // RecentItemsService calls this method ONLY when RecentItems.IncludeWebsites is true.
    // No Safari access: Full Disk Access is not requested.
    public IReadOnlyList<BrowserHistoryEntry> ReadBrowserHistory()
    {
        var rows = new List<BrowserHistoryEntry>();
        var support = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        foreach (var root in MacPaths.BrowserRoots(support))
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (var profile in Directory.EnumerateDirectories(root)
                             .Where(p => Path.GetFileName(p) == "Default" ||
                                 Path.GetFileName(p).StartsWith("Profile ", StringComparison.Ordinal)))
                    rows.AddRange(ReadHistorySnapshot(Path.Combine(profile, "History")));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return rows;
    }

    public static IReadOnlyList<BrowserHistoryEntry> ReadHistorySnapshot(string history)
    {
        var rows = new List<BrowserHistoryEntry>();
        if (!File.Exists(history)) return rows;
        var temp = Path.Combine(Path.GetTempPath(), "WorkOps-History-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var input = new FileStream(history, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                input.CopyTo(output);
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = temp, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT url, COALESCE(title, ''), last_visit_time FROM urls
                WHERE last_visit_time > 0 ORDER BY last_visit_time DESC LIMIT 200
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
                rows.Add(new(reader.GetString(0), reader.GetString(1), reader.GetInt64(2)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException) { }
        finally { try { File.Delete(temp); } catch (IOException) { } }
        return rows;
    }
}
