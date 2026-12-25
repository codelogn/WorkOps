using System.Globalization;

namespace WorkOps.Mac.Sync;

public enum SyncLight { Off, Green, Amber, Red }

/// <summary>What the menu bar shows about LAN sync: a coloured light, one line of text and a tooltip.</summary>
public sealed record SyncStatusDisplay(SyncLight Light, string Text, string ToolTip)
{
    public string Dot => Light switch { SyncLight.Green => "🟢", SyncLight.Amber => "🟡", SyncLight.Red => "🔴", _ => "⚪" };
    public string MenuText => Dot + " " + Text;

    /// <summary>Pure, so the wording is tested without a Mac. Times are UTC; <paramref name="local"/> turns them into the Mac's time zone.</summary>
    public static SyncStatusDisplay For(bool paired, bool sharing, string status, DateTime? lastSyncUtc, DateTime nowUtc,
        Func<DateTime, DateTime>? local = null)
    {
        local ??= t => t.ToLocalTime();
        if (!paired)
            return sharing
                ? new(SyncLight.Green, "Sharing on the local network", "WorkOps · other devices sync to this Mac")
                : new(SyncLight.Off, "LAN sync off", "WorkOps · LAN sync is off");
        var last = lastSyncUtc is { } t ? "Last synced " + Ago(t, nowUtc, local) : "Not synced yet";
        var s = status ?? "";
        if (s.StartsWith("Sync failed", StringComparison.OrdinalIgnoreCase))
            return new(SyncLight.Red, "Sync failed · " + last, "WorkOps · " + s);
        if (s.Contains("conflict", StringComparison.OrdinalIgnoreCase) && !s.StartsWith("Conflict resolved", StringComparison.OrdinalIgnoreCase))
            return new(SyncLight.Amber, "Conflicts to review · " + last, "WorkOps · " + s);
        if (lastSyncUtc == null)
            return new(SyncLight.Amber, "Waiting for the first sync", "WorkOps · " + s);
        // Syncing happens on demand, so an old sync is not a problem: green, with its age.
        if (s.StartsWith("Up to date", StringComparison.OrdinalIgnoreCase))
            return new(SyncLight.Green, last, "WorkOps · last sync went well");
        return new(SyncLight.Amber, s.Length == 0 ? last : s + " · " + last, "WorkOps · " + s);
    }

    /// <summary>"just now", "3 min ago", "at 2:14 PM" (today) or the date and time.</summary>
    public static string Ago(DateTime thenUtc, DateTime nowUtc, Func<DateTime, DateTime> local)
    {
        var age = nowUtc - thenUtc;
        if (age < TimeSpan.FromMinutes(1)) return "just now";
        if (age < TimeSpan.FromHours(1)) return $"{(int)age.TotalMinutes} min ago";
        var then = local(thenUtc);
        return then.Date == local(nowUtc).Date
            ? "at " + then.ToString("t", CultureInfo.CurrentCulture)
            : "on " + then.ToString("g", CultureInfo.CurrentCulture);
    }
}
