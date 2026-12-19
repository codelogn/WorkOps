using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;

namespace WinWork.Core.Services;

/// <summary>
/// Best-effort local reads only. No history is written to WorkOps, logged, or transmitted.
/// Missing profiles, inaccessible files and corrupt shortcuts must not break other sources.
/// </summary>
public sealed class WindowsRecentItemsSource : IRecentItemsSource
{
    public IReadOnlyList<RecentTarget> ReadRecentTargets()
    {
        // Refreshes run on the thread pool. Resolve shell COM objects on an STA thread.
        IReadOnlyList<RecentTarget> result = Array.Empty<RecentTarget>();
        var thread = new Thread(() => result = ReadRecentTargetsOnSta());
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }

    private static IReadOnlyList<RecentTarget> ReadRecentTargetsOnSta()
    {
        var result = new List<RecentTarget>();
        object? shell = null;
        try
        {
            var recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
            if (!Directory.Exists(recent)) return result;
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return result;
            shell = Activator.CreateInstance(type);
            if (shell == null) return result;
            foreach (var shortcut in Directory.EnumerateFiles(recent, "*.lnk"))
            {
                try
                {
                    var target = ResolveShortcut(shell, shortcut);
                    if (string.IsNullOrWhiteSpace(target)) continue;
                    result.Add(new RecentTarget(Path.GetFileName(target.TrimEnd('\\', '/')),
                        target, File.GetLastWriteTimeUtc(shortcut),
                        File.Exists(target) || Directory.Exists(target)));
                }
                catch { /* A malformed shortcut cannot hide the remaining items. */ }
            }
        }
        catch { /* Windows may disable or restrict Recent Items. */ }
        finally { ReleaseCom(shell); }
        return result;
    }

    private static string? ResolveShortcut(object shell, string path)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            if (!seen.Add(path) || seen.Count > 8 || !File.Exists(path)) return null;
            object? link = null;
            try
            {
                link = ((dynamic)shell).CreateShortcut(path);
                path = Environment.ExpandEnvironmentVariables((string)((dynamic)link).TargetPath);
            }
            finally { ReleaseCom(link); }
        }
        return path;
    }

    private static void ReleaseCom(object? value)
    {
        if (value != null && Marshal.IsComObject(value))
            Marshal.FinalReleaseComObject(value);
    }

    public IReadOnlyList<BrowserHistoryEntry> ReadBrowserHistory()
    {
        var rows = new List<BrowserHistoryEntry>();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var root in new[]
        {
            Path.Combine(local, "Google", "Chrome", "User Data"),
            Path.Combine(local, "Microsoft", "Edge", "User Data")
        })
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (var profile in Directory.EnumerateDirectories(root))
                    ReadProfile(Path.Combine(profile, "History"), rows);
            }
            catch { /* A missing or restricted browser must not hide the other browser. */ }
        }
        return rows;
    }

    private static void ReadProfile(string historyPath, List<BrowserHistoryEntry> rows)
    {
        if (!File.Exists(historyPath)) return;
        var temp = Path.Combine(Path.GetTempPath(), "WorkOps-History-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Browsers keep History locked. Never query or modify the live database.
            using (var input = new FileStream(historyPath, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                input.CopyTo(output);
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = temp,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT url, COALESCE(title, ''), last_visit_time FROM urls
                WHERE last_visit_time > 0 ORDER BY last_visit_time DESC LIMIT 200
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
                rows.Add(new BrowserHistoryEntry(reader.GetString(0), reader.GetString(1), reader.GetInt64(2)));
        }
        catch { /* Busy, encrypted or uncheckpointed history may be unavailable this refresh. */ }
        finally
        {
            try { File.Delete(temp); } catch { }
        }
    }
}
