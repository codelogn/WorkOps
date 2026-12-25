# LAN peer transport contracts

`WinWork.Core.PeerSync` is plain cross-platform .NET 9, used by the Windows and Mac apps. The user guide is
[LAN sync](user/LAN_SYNC.md).

| Class | Role |
|---|---|
| `LanSyncModel`, `LanSyncText` | What the settings page shows and allows, and its words. Both apps only draw it. |
| `PeerSyncClient` | The paired device: find, test, finish pairing, sync now, conflicts. |
| `PeerSyncManager`, `PeerSyncHost` | Sharing, allowed devices, the HTTPS host. |
| `PeerPairingDesk`, `PeerJoinAttempt`, `PeerPairingCode` | Pairing by code: host side, joining side, the code itself. |
| `PeerFirstSync` | Backup, and marking every existing item for the first merge. |

## Host hook

Only on explicit host enable:

```csharp
using var certificate =
    new PeerCertificateStore(PeerLocalPaths.GetDefaultDirectory()).LoadOrCreate();
var hello = new PeerHello(instanceName, instanceId, appVersion, platform,
    PeerCertificatePin.GetFingerprint(certificate));
using var advertiser = new PeerMdnsAdvertiser(hello, port: 47820);
```

The store constructor accepts the **exact absolute local directory** containing
`host.pfx`. It creates a private directory and a private PFX on Unix; on Windows
use the default per-user local application-data directory and its inherited
profile ACL. This is local-user storage, not a defense against a compromised
account or administrator. Existing invalid, expired, redirected, or keyless
certificates fail closed; they are never silently replaced. Protect and back up
the local profile accordingly. Explicitly deleting/rotating a certificate
requires clients to verify and pair again.

Advertiser construction can throw `SocketException` if multicast is unavailable.
Catch/log this without preventing the HTTPS host from running: discovery still
has its bounded `/24` fallback. Dispose the advertiser when hosting stops.

Expose public `GET /api/peer/hello` with **exactly** these five fields:

```json
{
  "instance_name": "Office PC",
  "instance_id": "persistent-installation-id",
  "app_version": "1.0.0",
  "platform": "Windows",
  "cert_fingerprint": "<64 SHA-256 hex digits>"
}
```

`GET /api/peer/status` must require `X-WorkOps-Api-Key` and return the same
`PeerHello` shape. Keep database paths, counts, keys, and all private status off
the public hello.

Generate keys with `PeerApiKey.Generate()` (32 cryptographically random bytes,
base64url without padding). Persist only `PeerApiKey.Hash(key)`. Authenticate
with `PeerApiKey.Verify(candidate, storedHash)`, which compares fixed-size
SHA-256 digests using `CryptographicOperations.FixedTimeEquals`.

Before authentication, call `PeerFailedAttemptThrottle.IsAllowed(remoteIp)`;
record failed keys with `RecordFailure`, successful authentication with
`RecordSuccess`. A rejected request should receive HTTP 429. Default budget:
five failures per remote IP per monotonic one-minute window, at most 1,024
tracked addresses. IPv4-mapped IPv6 addresses share the IPv4 bucket. A full
table fails closed for new IPs until entries expire instead of evicting blocked
addresses. Use the actual socket remote address, **not** an untrusted forwarded
header. This in-process limiter resets on restart and is not a distributed
or volumetric-DDoS defense.

## Pairing and later connections

```csharp
var status = await new PeerPairingClient().PairAsync(
    baseUrl, enteredKey, savedFingerprint, cancellationToken);
// Only now persist status.CertFingerprint, status.InstanceId and the user's key.
using var handler = PeerCertificatePin.CreateHandler(status.CertFingerprint);
```

`savedFingerprint` is null for deliberate first-use pairing. First-use pairing
captures a certificate only on a public hello request, then sends the key on a
fresh, strictly pinned authenticated status request. It verifies both the TLS
fingerprint and the returned identity. No key, pin, or peer record is persisted
by this module. A changed saved pin throws `PeerCertificateChangedException`;
do not retry by clearing the pin. Explicit re-pairing should require user action.
Redirects and HTTP proxies are disabled so keys cannot follow redirects to
another origin. Only HTTPS origins are accepted.

That first-use step alone does **not** defeat an active attacker, so the apps only call it after pairing by code.

### Pairing by code

Unauthenticated `POST /api/peer/pair/{start,reveal,result,cancel}` on the host:

1. `start`: the joining device sends its id, name, platform and a SHA-256 **commitment** to a random nonce. The host answers with its own nonce.
2. `reveal`: the joining device sends the nonce. The host checks it against the commitment.
3. Both sides compute `SHA-256(host certificate fingerprint, both nonces) mod 1,000,000` and show the six digits.
   The joining device uses the certificate it actually connected to, so somebody in the middle produces another
   code. The commitment stops them from searching for nonces that match: they get one guess in a million.
4. A person presses **Allow** on the host **and** **The codes match** on the joining device. Allow alone is not enough.
5. `result`: the host hands out a new API key for that device, once.

The host holds one request at a time, in memory: 15 seconds to reveal, 2 minutes to answer, and a refused address
waits 30 seconds. The host stores only key hashes, in the setting `PeerSync.Devices`. Removing a device drops its hash.

### First sync and data

Pairing backs up both databases (`Backups` beside the file). Ids left by an earlier sync partner are dropped and
every item counts as new, so the libraries merge. During the first sync identical folders, links and Hot Navs are
linked, not doubled; tags and component types are always matched by name. `app_settings` rows never travel.
Tag assignments on links are not synced yet. Changes are pushed in batches of up to 200 items or 2 MB.
A sync runs only when someone asks for it.

## Discovery

`await new PeerDiscoveryService().FindAsync(port: 47820, cancellationToken: ct)`
returns `IReadOnlyList<DiscoveredPeer>`; each result has a string `BaseUrl` and
`PeerHello Hello`. These are untrusted hints, never trusted pairings.

The dependency-free IPv4 DNS-SD responder advertises `_workops._tcp.local`
using PTR, SRV, TXT, and A records, unique installation-derived labels,
120-second TTLs, refresh announcements, QU responses, and best-effort TTL-zero
goodbyes. The browser supports compressed DNS names, bounded parsing/cache
sizes, separate DNS-SD records, and expiration. DNS TXT is not trusted for peer
identity. This is a bounded IPv4 subset, not a general mDNS stack: IPv6,
cross-subnet routing, arbitrary service types, and full RFC conflict-probing/
tie-break machinery are not implemented. Installation IDs must be unique.

In parallel, fallback probes up to four local IPv4 `/24` networks (up to eight
interface addresses), excluding the machine's own addresses, network `.0`, and
broadcast `.255`. It performs only unauthenticated
`GET https://ip:port/api/peer/hello`. Combined probe concurrency is at most 32,
per-probe deadline 500 ms, overall search deadline 12 seconds; cancellation
propagates. Hello bodies are bounded to 8 KiB and must match the presented
certificate's fingerprint. Multicast browsing is limited to two seconds.
Larger, slower, IPv6-only, VLAN-isolated, or firewall-blocked peers may need
manual entry. The `.local` service does not open any firewall rule.

No NuGet package was added; the implementation uses the .NET standard
cryptography, networking, and JSON libraries.

## Verification

Run the committed exact-source portable tests without Windows desktop:

```bash
DOTNET_BIN=/path/to/dotnet \
  bash tests/WinWork.Core.Tests/PeerSync/run-portable-tests.sh
```

The script compiles the actual production sources and unchanged committed xUnit
tests into a temporary `net9.0` project. Tests include real loopback Kestrel TLS
pairing, wrong keys, saved-pin mismatch, certificate changes between requests,
payload limits, redirects, serialization, monotonic throttling, bounded
discovery concurrency/cancellation, DNS compression, and malformed datagrams.
This supplements rather than replaces the Windows-targeted full suite and
real multi-machine/firewall testing.

## Windows TLS private-key lifetime

The host PFX is imported using `UserKeySet` on Windows because Schannel cannot
serve TLS using an `EphemeralKeySet` import (clients observe a TLS handshake EOF).
`PersistKeySet` is deliberately omitted: the runtime owns cleanup when the
certificate is disposed. Unix continues using `EphemeralKeySet`. This changes
key-provider lifetime, not the certificate bytes, fingerprint, or pin validation.
The Windows CI real-Kestrel pairing/sync tests exercise the native Schannel path;
the Linux portable harness alone cannot verify it.


## macOS app

Avalonia Settings → **LAN sync** uses the same manager, client and page model, with device keys in the Keychain.
Either Windows or Mac may share. Choose one sharing device and pair the others with it; this is not multi-master
mesh replication. Sharing restores at launch and stops at exit. See `apps/mac/README.md` for native validation limits.

## When a device can't find the other one

Discovery tries mDNS and a scan of this device's local /24 networks at the same time. A device that
doesn't show up is almost always blocked, not missing:

- **The sharing device** must have *Share on local network* turned on. Its LAN sync settings show
  its address (for example `192.168.1.20:47820`).
- **Windows PC sharing:** Windows Firewall must let WorkOps in. Its first prompt allows only the
  network type ticked at the time, so a PC that was on a Public network then (or whose prompt was
  dismissed) silently blocks other devices. Press **Allow WorkOps through Windows Firewall**
  under More options on its LAN sync page (one administrator prompt; it adds inbound TCP on the LAN port
  and UDP 5353 for WorkOps only, Private profile only) and set the network to Private in Windows
  Settings → Network & internet → your network → Network profile type.
- **Mac finding others:** macOS asks once whether WorkOps may use the local network. If it was
  declined, allow WorkOps in System Settings → Privacy & Security → Local Network.
- **Different subnets, guest Wi-Fi or "client isolation"** on the router block both mDNS and the scan.

If discovery still lists nothing, type the other device's address and press **Test connection**. It says exactly what failed: nothing listening (sharing off or a
wrong port), no answer (firewall, Public network or wrong address), unreachable (different network
or Local Network permission), or not WorkOps. A device found this way is still an untrusted hint
until it is paired.

Probes first open a TCP connection (at most 700 ms, so empty addresses are skipped quickly) and then
allow up to 4 seconds for the HTTPS hello, so a host whose LAN server just started (first TLS
handshake) isn't missed. On macOS the mDNS socket also sets `SO_REUSEPORT`, which it needs to share
UDP 5353 with the system's mDNSResponder.

## Troubleshooting mode

Both apps have **Troubleshooting mode (record LAN sync steps)** under More options on their LAN sync
page, off by default. When on, WorkOps records:

- each search: this device's addresses and interfaces, the mDNS socket (bind, group joins, sends),
  devices that answered mDNS, how many addresses the /24 scan tried, the first few addresses that
  answered with an error, and a tally of probe results (no answer, refused, unreachable, TLS failed,
  not WorkOps, found);
- each **Test connection**, with the exact socket or TLS error;
- each pairing step (request, code, answer, key test) and why it failed;
- the sharing device's LAN host: start, port, mDNS advertising and every request it receives
  (address, route and status code only, never headers or bodies), and answers to mDNS queries;
- Windows Firewall button results, and sync pushes and pulls with their errors.

API keys and passwords are never written: the code logs no headers or bodies, every key WorkOps
generates or is given is masked, and anything shaped like `password=…`, `api_key: …` or
`Authorization: …` is replaced with `[redacted]`. The last 3,000 lines stay in memory for **Copy
log**; the file `lan-sync.log` (beside the LAN sync certificate, in the local app data `WorkOps/PeerSync`
folder) is kept to about 1 MB plus one older file. **Open log file** (Windows) and **Show log file**
(Mac) open it; **Clear log** deletes it. The setting is `PeerSync.Troubleshooting`.

To troubleshoot a Mac that can't find a Windows PC, turn the mode on on both devices, press Find
devices (and Test connection with the PC's address) on the Mac, then copy both logs. The PC's log shows
whether the Mac's requests reached it at all; the Mac's log shows what each attempt got back.
