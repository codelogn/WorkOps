namespace WinWork.Core.PeerSync;

/// <summary>The LAN sync page's wording, shared so the Windows and Mac apps say the same thing in the same order.</summary>
public static class LanSyncText
{
    public const string Title = "LAN sync";
    public const string Intro = "Keeps WorkOps the same on your computers on this network. One device shares, the others pair with it. " +
        "Nothing leaves your network, and nothing syncs until you press Sync now.";
    public const string Help = "How to set up LAN sync";
    public const string Step1 = "1. Test the connection";
    public const string Step2 = "2. Pair";
    public const string Step3 = "3. Sync";
    public const string Share = "Share on local network";
    public const string ShareHint = "Turn this on for one device only: the one the others will pair with.";
    public const string Find = "Find devices";
    public const string Test = "Test connection";
    public const string AddressLabel = "Other device's address (pick it above or type it):";
    public const string CodesMatch = "The codes match";
    public const string SyncNow = "Sync now";
    public const string ReviewConflicts = "Review conflicts";
    public const string SyncScope = "Copies links, folders, notes, to-dos, tag names, Hot Navs and apps both ways. Settings stay on each device. " +
        "WorkOps backs up both libraries when you pair.";
    public const string HostSync = "This device shares its library. Press Sync now on the paired device; its changes appear here by themselves.";
    public const string PairFirst = "Pair with a device first.";
    public const string NothingFound = "No devices found. On the other device, open WorkOps → Settings → LAN sync and turn on Share on local network. " +
        "If it is already on, type its address and press Test connection; that page shows it.";

    public static string PairButton(string? name) => name == null ? "Pair" : "Pair with " + name;

    public static string PairHint(bool paired, bool peerTested, string? name) =>
        paired ? "" : peerTested ? $"Both screens will show the same 6-digit code. Press Allow on {name}." : "First test the connection to the other device.";

    /// <summary>"just now", "5 minutes ago", "3 hours ago", "2 days ago". Times are UTC.</summary>
    public static string Ago(DateTime thenUtc, DateTime nowUtc)
    {
        static string Count(double value, string unit) => (int)value == 1 ? $"1 {unit} ago" : $"{(int)value} {unit}s ago";
        var age = nowUtc - thenUtc;
        return age.TotalMinutes < 1 ? "just now" : age.TotalHours < 1 ? Count(age.TotalMinutes, "minute")
            : age.TotalDays < 1 ? Count(age.TotalHours, "hour") : Count(age.TotalDays, "day");
    }

    /// <summary>Syncing is on demand, so a paired device reminds after this long.</summary>
    public static readonly TimeSpan RemindAfter = TimeSpan.FromDays(3);

    /// <summary>The reminder to show now, or null. At most one a day, and none before the first sync.</summary>
    public static string? Reminder(string? name, DateTime? lastSyncUtc, DateTime? lastReminderUtc, DateTime nowUtc) =>
        lastSyncUtc is not { } last || nowUtc - last < RemindAfter || nowUtc - lastReminderUtc < TimeSpan.FromDays(1) ? null
        : $"Last sync with {name ?? "the paired device"} was {Ago(last, nowUtc)}. Open Settings → LAN sync and press Sync now.";

    /// <summary>The line at the top of the page.</summary>
    public static string Headline(bool paired, string? pairedName, PeerHostInfo info, int devices) =>
        paired ? $"Paired with {pairedName ?? "another device"}"
        : info.Running ? devices == 0 ? "Sharing. No device has paired yet." : devices == 1 ? "Sharing with 1 paired device" : $"Sharing with {devices} paired devices"
        : info.Enabled ? "Sharing is on, but could not start" + (info.Error == null ? "" : ": " + info.Error)
        : "Not set up yet";
}

/// <summary>
/// Pairing from the joining device's screen, step by step. Finishes only when the other device pressed Allow and the
/// person here confirmed the codes match, in either order. Both are needed: Allow alone could come from an impostor.
/// </summary>
public static class PeerPairingFlow
{
    public static async Task RunAsync(PeerSyncManager manager, PeerSyncClient client, DiscoveredPeer peer,
        Action<string> showCode, Action<string> status, Task codesMatch, CancellationToken ct)
    {
        var name = peer.Hello.InstanceName;
        status($"Asking {name}…");
        using var attempt = await manager.AskToPairAsync(peer, ct);
        try
        {
            showCode(PeerPairingCode.Display(attempt.Code));
            status($"Is the same code on {name}? Press “{LanSyncText.CodesMatch}” here and Allow there.");
            var allowed = attempt.WaitForApprovalAsync(ct);
            var first = await Task.WhenAny(allowed, codesMatch.WaitAsync(ct));
            await first;
            status(first == allowed ? $"{name} allowed it. Press “{LanSyncText.CodesMatch}” to finish." : $"Waiting for Allow on {name}…");
            var key = await allowed;
            await codesMatch.WaitAsync(ct);
            status("Backing up this library and saving the pairing…");
            await client.CompletePairingAsync(attempt, key, ct);
            status($"Paired with {name}. Press {LanSyncText.SyncNow} to copy everything both ways.");
        }
        catch { await attempt.CancelAsync(); throw; }
    }

    /// <summary>What to show when pairing fails.</summary>
    public static string Explain(Exception ex, DiscoveredPeer peer) => ex is OperationCanceledException
        ? "Pairing cancelled. Nothing was changed."
        : ex is IOException ? ex.Message : PeerPairingClient.Explain(ex, new Uri(peer.BaseUrl).Authority);
}
