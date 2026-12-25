using System.Net;
using System.Net.Sockets;
using WinWork.Core.PeerSync;

namespace WorkOps.Mac.Tests;

/// <summary>Pairs two workspaces the way people do: the host presses Allow, both codes match.</summary>
internal static class MacPairing
{
    /// <summary>A free port: a running WorkOps already uses the default one.</summary>
    public static async Task ShareAsync(MacWorkspace host)
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        await host.PeerSync.Manager.SetEnabledAsync(true, port, "Host");
    }

    public static async Task<string> PairAsync(MacWorkspace host, MacWorkspace client, FakeProcess clientKeychain)
    {
        var info = await host.PeerSync.GetInfoAsync();
        var peer = new DiscoveredPeer($"https://127.0.0.1:{info.Port}", new(info.InstanceName, info.InstanceId, "test", "test", info.Fingerprint));
        string? shown = null;
        async void Allow()
        {
            if (host.PeerSync.Manager.Pairing.Current is not { } ask) return;
            shown = ask.Code;
            await host.PeerSync.Manager.AllowAsync(ask);
        }
        host.PeerSync.Manager.Pairing.Changed += Allow;
        try
        {
            using var attempt = await client.PeerSync.Manager.AskToPairAsync(peer);
            var key = await attempt.WaitForApprovalAsync();
            Assert.Equal(shown, attempt.Code);
            clientKeychain.Result = new(0, key + "\n", ""); // What the Keychain gives back.
            await client.PeerSync.Client.CompletePairingAsync(attempt, key);
            return key;
        }
        finally { host.PeerSync.Manager.Pairing.Changed -= Allow; }
    }
}
