# WinWork Sync — Developer Technical Documentation

## LAN desktop peer path

The desktop settings page also supports a LAN peer host, independently of the
legacy Flask/JWT server described in the remainder of this document. A paired
client uses the existing `LocalWithSync` mode and existing sync UI after restart;
hosting and pairing are separate actions. Hosting is restricted to `LocalOnly`;
`RemoteOnly` and upstream `LocalWithSync` cannot host, avoiding source-of-truth loops. The peer modules must be registered
even when starting in local-only mode. Settings uses `TryGetService` and shows an
unavailable state if the manager/discovery module is absent.

### Settings-to-core interface

Namespace: `WinWork.Core.PeerSync`.

```csharp
// PeerSyncManager
Task<PeerHostInfo> GetInfoAsync();
Task<PeerHostInfo> SetEnabledAsync(bool enabled, int port, string instanceName);
Task<string> RegenerateApiKeyAsync();
Task PairAsync(string baseUrl, string apiKey, CancellationToken ct = default,
    string? expectedFingerprint = null);

// PeerDiscoveryService
Task<IReadOnlyList<DiscoveredPeer>> FindAsync(
    int port = 47820, CancellationToken ct = default);
```

- `PeerHostInfo`: `Enabled`, `Running`, `Port`, `InstanceName`, `InstanceId`,
  `Fingerprint`, nullable `Error`. The UI distinguishes configured/enabled from
  a listener actually running. Hosting accepts ports 1024–65535 (discovery accepts 1–65535), default 47820.
- `DiscoveredPeer`: `BaseUrl`, `Hello`. The UI displays
  `Hello.InstanceName`, `InstanceId`, `Platform`, `AppVersion`, and
  `CertFingerprint`.
- `SetEnabledAsync` owns persistence and start/stop/reconfigure lifecycle; the
  view does not maintain a second settings store. First enable asks the user
  to confirm private-network firewall / macOS Local Network permission guidance.
- `RegenerateApiKeyAsync` is an explicit confirmed replacement operation.
  The host persists only a hash; the return value is the only plaintext display
  opportunity. Settings keeps it in the current page only, offers copy, and
  clears it on navigation/close. Lost keys require regeneration and re-pairing.
- `FindAsync` and pairing use linked cancellation tokens for **Cancel** and
  page/window lifetime. The view does not log key-bearing exception details.
- `PairAsync` tests host authentication using `X-WorkOps-Api-Key` at
  `/api/peer/status`, verifies/pins the actual TLS certificate, saves client
  credentials via `ISecretStorage`, and persists `LocalWithSync`.
  The view passes `expectedFingerprint: peer.Hello.CertFingerprint` after an
  explicit user verification prompt, then tells the user to restart. Settings
  never stores the API key in generic key/value settings or the Flask password
  field.

### Trust and operational constraints

Discovery hello is **unauthenticated advisory data**, not an authenticated
identity assertion. Users must compare the complete advertised fingerprint with
the host's Settings via a trusted channel. The manager must bind the pairing TLS
connection to the passed expected fingerprint before using/saving the credential;
merely pinning whatever certificate is first observed is not sufficient to honor
the confirmation. The prompt defaults to **No**. Fingerprint mismatches must fail,
not silently rotate trust.

LAN sharing is for trusted private networks. Do not expose the host port to the
internet. Windows Firewall permission and macOS Local Network permission are
operating-system actions, not permissions the Windows UI can grant itself.
The host must remain running and reachable. A successful pairing only verifies
connection/authentication/configuration; it does not prove data convergence.

`IStorageConfiguration.UsePeerSync` distinguishes a paired LAN connection from
Flask/JWT mode; `PeerFingerprint` and `PeerInstanceId` identify the pinned peer.
The manager uses `SetPeerConfigAsync(baseUrl, fingerprint, instanceId)` and stores
the key separately. Settings disables the legacy bulk buttons for peer mode and
requires restart before using sync after a new pairing.

The peer path uses the existing sync entity allowlist; `PeerSync.*` local
configuration must not be replicated as application settings. Legacy Flask bulk
upload/download actions are not the LAN initial-sync protocol. Do not infer LAN
payload, delete, relationship, conflict-resolution, lock or convergence
guarantees from the historical Flask descriptions below.

### LAN data contract (separate from Flask)

- HTTPS is required; there is no cleartext HTTP fallback.
- The peer path supports the 16 existing `SyncEntityTypes` listed in the legacy
  section below, excluding machine-local `PeerSync.*` appsettings.
- The LAN SyncService adapter maintains host/local ID mapping rather than
  assuming that independent SQLite databases share integer primary keys.
- Pull cursors are independent of push acknowledgements: acknowledging a local
  push must not advance a pull cursor past unseen host changes.
- LAN conflict resolution supports KeepServer, KeepClient and Merge. SaveAsCopy
  is explicitly rejected. KeepClient is rejected for a host-deleted item; the
  user must copy locally before accepting deletion if they want to retain it.

These are peer-path contracts, not a claim that the legacy Flask adapter was
repaired or that the manual acceptance cases below have passed.

### Schema, endpoints and automated verification

`DatabaseConfiguration.EnsureSchemaUpdatesAsync` (SchemaRevision 6) installs
`PeerSyncSchema`: a global monotonic `PeerSyncClock`, latest per-entity
`PeerSyncVersions` including deletion tombstones, per-client `PeerSyncClientIds`,
independent `PeerSyncCursors`, and a database-bound `PeerSyncPairing` identity.
SQLite INSERT/UPDATE/DELETE triggers version host-local EF or SQL writes in the
same transaction, including synchronous SaveChanges; rollbacks publish nothing.
No EF migrations are added. Existing rows are bootstrapped once, idempotently.
Changing a database's source of truth with existing remote mappings is refused;
use a separate/backed-up database rather than reusing another server's IDs.

The host implements POST `/api/sync/push`, `/pull`, `/lock`,
`/lock/heartbeat`, `/resolve-conflict`; GET `/status`, `/lock/status`;
and DELETE `/lock?client_id=...`. Mutations require the caller's live lock;
TTL is clamped to 5–120 seconds. Each pushed entity is an independent atomic
transaction and errors do not acknowledge failed writes. Pull is a consistent
SQLite snapshot. Optional peer push fields `server_id` and `references` carry
explicit identity/FK mappings; Flask mode is unchanged. `/api/peer/hello` is the
only unauthenticated route and returns exactly five public identity fields;
`/api/peer/status` returns that same shape after API-key authentication.
Browser Origin requests and non-private/non-loopback sources are rejected.

Run the complete supplemental Linux suite from the checkout root:

```bash
DOTNET_BIN=/tmp/dotnet/dotnet bash scripts/peer-sync-portable-tests.sh
```

It compiles exact production PeerSync, SyncService, WinWorkApiClient, and Data
context/schema sources as **plain net9.0**, then runs committed xUnit tests with
real SQLite and HTTPS Kestrel loopback. It covers create/update/delete in both
directions, ID collisions, FK mapping, stale-version conflicts, KeepServer,
KeepClient, Merge, host deletions, independent pull cursors, local version bumps
and rollback, schema idempotence, hello/auth/locks, key throttling, pin changes,
transport/discovery bounds and JWT compatibility. This supplements—not replaces—
the full Windows suite run by Build and Release CI. mDNS is a small bounded IPv4
DNS-SD responder/browser with no external package; see
[`../lan-peer-transport.md`](../lan-peer-transport.md) for limits.

### Verification boundary

The Windows settings code-behind is exempt from xUnit tests under the repository
test policy. A Linux WPF cross-build can check references but cannot exercise
native controls, firewall prompts, discovery or a two-device pairing. Before
release, verify on real supported desktops:

- Enable/disable/reconfigure, restart, occupied-port error and status refresh.
- First enable warning, one-time key display/copy, navigation/close clearing,
  regeneration invalidating the old key, and fingerprint copy.
- Empty discovery results, cancellation (including navigation/close), host
  selection, incorrect key, fingerprint mismatch, and successful pairing.
- Restart into LocalWithSync; exercise the implemented entity/data sync contract
  separately from pairing and retain the ordinary Flask/JWT UI path.

This checklist is an acceptance plan, **not a claim these runtime cases passed**.
The remaining sections document the legacy Flask implementation and protocol.

---


## Architecture Overview

WinWork's sync system implements a **local-first, bidirectional sync** architecture with server-side locking, per-entity conflict tracking, and 3 configurable storage modes. The design prioritizes offline resilience and data safety.

```
┌──────────────────────────────────────────────────────────────────┐
│  Client (WPF Desktop)                                            │
│                                                                  │
│  ┌──────────────┐   ┌──────────────┐   ┌──────────────────────┐ │
│  │ Local SQLite  │◄──│ SyncService  │──►│ SyncTrackingEntries  │ │
│  │ (EF Core)     │   │ (ISyncService│   │ (per-entity status)  │ │
│  └──────┬───────┘   └──────┬───────┘   └──────────────────────┘ │
│         │                  │                                     │
│         │                  │ HTTP (JWT auth)                     │
└─────────┼──────────────────┼─────────────────────────────────────┘
          │                  ▼
          │         ┌──────────────────┐
          │         │  Flask API       │
          │         │  /api/sync/*     │
          │         │  MySQL 8.0       │
          │         │  Docker Compose  │
          │         └──────────────────┘
```

---

## Storage Modes

Defined in `WinWork.Core.Interfaces.StorageMode`:

| Mode | Enum Value | Local SQLite | Remote API | Sync Tracking |
|------|-----------|-------------|------------|---------------|
| `LocalOnly` | 0 | Yes | No | No |
| `RemoteOnly` | 1 | No | Yes (direct) | No |
| `LocalWithSync` | 2 | Yes | Yes (via sync) | Yes |

### DI Wiring per Mode

Configured in `App.xaml.cs` during startup:

```csharp
// LocalOnly — pure offline
services.AddWinWorkDatabase(dbPath);  // EF Core + SQLite repos
services.AddWinWorkCore();             // business services

// RemoteOnly — direct API calls
services.AddWinWorkRemoteFull(config); // API client + remote repos + services

// LocalWithSync — hybrid
services.AddWinWorkDatabase(dbPath);  // local SQLite repos
services.AddWinWorkCore();             // business services
services.AddWinWorkSync(config);       // API client + sync tracking + SyncService
```

**Extension method locations:**
- `AddWinWorkDatabase()` → `WinWork.Data`
- `AddWinWorkCore()` → `WinWork.Core.ServiceCollectionExtensions`
- `AddWinWorkSync()` → `WinWork.Core.RemoteServiceCollectionExtensions`
- `AddWinWorkRemoteFull()` → `WinWork.Core.RemoteServiceCollectionExtensions`

---

## Configuration

### StorageConfiguration

- **File**: `apps/desktop/WinWork.Core/Remote/StorageConfiguration.cs`
- **Interface**: `IStorageConfiguration`
- **Persistence**: JSON file at `%APPDATA%/WinWork/storage-config.json` (NOT SQLite — avoids circular dependency since mode must be known before deciding to use SQLite)

```csharp
public class StorageConfigData
{
    public StorageMode Mode { get; set; } = StorageMode.LocalOnly;
    public string? ApiBaseUrl { get; set; }
    public string? ApiUsername { get; set; }
    public string? ApiPassword { get; set; }
    public string? ClientId { get; set; }           // auto-generated 12-char GUID prefix
    public bool AutoSyncEnabled { get; set; }
    public int AutoSyncIntervalSeconds { get; set; } = 300;
}
```

Key helper properties on `IStorageConfiguration`:
- `UsesLocalStorage` → true for `LocalOnly` and `LocalWithSync`
- `UsesRemoteApi` → true for `RemoteOnly` and `LocalWithSync`
- `IsSyncMode` → true only for `LocalWithSync`

---

## Project Dependency Chain

```
WinWork.Models  (no dependencies)
      ↓
WinWork.Data    (references Models)
      ↓
WinWork.Core    (references Data + Models)
      ↓
WinWork.UI      (references Core)
```

**Important**: `WinWork.Data` does NOT reference `WinWork.Core`. This is why `ISyncTrackingRepository` lives in `WinWork.Data.Repositories` rather than `WinWork.Core.Interfaces` — placing it in Core would create a circular dependency.

---

## Sync Tracking

### SyncTrackingEntry Model

- **File**: `apps/desktop/WinWork.Models/SyncTrackingEntry.cs`
- **Table**: `SyncTrackingEntries` (local SQLite)
- **Purpose**: One row per tracked entity, recording its sync state

| Column | Type | Description |
|--------|------|-------------|
| `Id` | int (PK) | Auto-increment |
| `EntityType` | string(50) | Entity type name (e.g. "link", "app") |
| `LocalId` | int | Local SQLite ID of the entity |
| `ServerId` | int? | Server-side ID (null until first push) |
| `Status` | SyncStatus (int) | Current sync state |
| `ServerSyncVersion` | long | Last known server version |
| `LastPushedAt` | DateTime? | When last successfully pushed |
| `LastPulledAt` | DateTime? | When last successfully pulled |
| `LocalModifiedAt` | DateTime? | When locally modified |
| `ConflictServerData` | string? | Server JSON snapshot on conflict |
| `ConflictLocalData` | string? | Local JSON snapshot on conflict |
| `ConflictAction` | string?(20) | Action that caused conflict |
| `PendingAction` | string(20) | Queued action: "create", "update", "delete" |
| `IsDeleted` | bool | Soft-deleted locally, needs delete push |

**Indexes:**
- Unique: `(EntityType, LocalId)`
- Non-unique: `Status`
- Non-unique: `(EntityType, Status)`

### SyncStatus Enum

```csharp
public enum SyncStatus
{
    Synced = 0,          // In agreement with server
    PendingPush = 1,     // Local changes not yet pushed
    Conflicted = 2,      // Server and client differ
    PulledFromServer = 3,// Just pulled, not locally modified
    NewLocal = 4,        // Created locally, never pushed
}
```

### ISyncTrackingRepository

- **File**: `apps/desktop/WinWork.Data/Repositories/ISyncTrackingRepository.cs`
- **Implementation**: `apps/desktop/WinWork.Data/Repositories/SyncTrackingRepository.cs`
- **Registration**: Scoped (per-request), injects `WinWorkDbContext`

Key methods:
```csharp
Task<List<SyncTrackingEntry>> GetDirtyEntriesAsync();          // PendingPush + NewLocal
Task<List<SyncTrackingEntry>> GetConflictedEntriesAsync();     // Conflicted
Task MarkDirtyAsync(string entityType, int localId, string action);
Task MarkSyncedAsync(string entityType, int localId, int serverId, long version);
Task MarkConflictedAsync(string entityType, int localId, string? serverData, string? localData, string? action);
Task<Dictionary<string, Dictionary<SyncStatus, int>>> GetSummaryAsync();  // Grouped counts
```

### Schema Migration

The `SyncTrackingEntries` table is created via two mechanisms:
1. **EF Core auto-migration**: `WinWorkDbContext.OnModelCreating()` defines the entity configuration.
2. **Safety net**: `DatabaseConfiguration.EnsureSchemaUpdatesAsync()` includes `CREATE TABLE IF NOT EXISTS SyncTrackingEntries` with all columns and indexes, ensuring the table exists even if EF migrations are skipped.

---

## SyncService

- **File**: `apps/desktop/WinWork.Core/Remote/SyncService.cs` (~579 lines)
- **Interface**: `ISyncService`
- **Registration**: Singleton
- **Dependencies**: `IRemoteApiClient`, `IStorageConfiguration`, `ISyncTrackingRepository`, `ILogger<SyncService>`

### Lifecycle Note

`SyncService` is registered as a singleton but `ISyncTrackingRepository` is scoped (depends on `WinWorkDbContext`). The current implementation injects the repository directly — this works at startup but may need a `IServiceScopeFactory` pattern if lifetime issues arise at runtime. Monitor for `ObjectDisposedException` on the `DbContext`.

### Push Flow

```
PushChangesAsync()
│
├── 1. Acquire local semaphore (_syncLock, 5s timeout)
│
├── 2. POST /api/sync/lock {client_id, ttl_seconds: 60}
│   ├── 200 OK → lock acquired, proceed
│   └── 409 Conflict → return LockedByOtherClient result
│
├── 3. Query ISyncTrackingRepository.GetDirtyEntriesAsync()
│   └── Returns entries with Status = PendingPush or NewLocal
│
├── 4. Build changes array:
│   [{entity_type, action, local_id, client_sync_version}, ...]
│
├── 5. POST /api/sync/push {client_id, changes}
│
├── 6. Process results array:
│   ├── "applied" → MarkSyncedAsync(entityType, localId, serverId, version)
│   ├── "conflict" → MarkConflictedAsync() + raise ConflictDetected event
│   └── "error" → add to result.Errors
│
├── 7. SaveChangesAsync() on tracking
│
└── 8. DELETE /api/sync/lock?client_id=xxx (finally block, always runs)
```

### Pull Flow

```
PullChangesAsync()
│
├── 1. Acquire local semaphore
│
├── 2. Build last_sync_versions dict from tracking:
│   {"link": 42, "tag": 17, ...}  (max ServerSyncVersion per entity type)
│
├── 3. POST /api/sync/pull {client_id, last_sync_versions}
│
├── 4. For each change from server:
│   ├── Check local tracking for (entity_type, entity_id)
│   ├── If local entry is dirty (PendingPush/NewLocal) → mark conflicted
│   └── If clean or missing → MarkSyncedAsync + increment PulledCount
│
└── 5. SaveChangesAsync()
```

### Full Bidirectional Sync

```csharp
public async Task<SyncResult> SyncAsync()
{
    var pushResult = await PushChangesAsync();
    // Pull continues even if push was locked (we can still receive updates)
    var pullResult = await PullChangesAsync();
    // Merge results...
}
```

### Conflict Resolution

```csharp
public async Task ResolveConflictAsync(SyncConflict conflict, ConflictResolution resolution, object? mergedData = null)
```

| Resolution | Server Call | Local Tracking |
|---|---|---|
| `KeepServer` | POST /api/sync/resolve-conflict `{resolution: "keepserver"}` | `MarkSyncedAsync` with server version |
| `KeepClient` | POST /api/sync/resolve-conflict `{resolution: "keepclient"}` | `MarkDirtyAsync` → queued for next push |
| `Merge` | POST /api/sync/resolve-conflict `{resolution: "merge", merged_data: {...}}` | `MarkSyncedAsync` with new merged version |

### Auto-Sync Timer

```csharp
public void StartAutoSync(int intervalSeconds = 300)  // min 30s
public void StopAutoSync()
```

Uses `System.Timers.Timer`. On each tick, calls `SyncAsync()` inside a try/catch. Timer is `AutoReset = true`.

### Events

```csharp
event EventHandler<SyncResultEventArgs>? SyncCompleted;     // after every push/pull/sync
event EventHandler<SyncConflictEventArgs>? ConflictDetected; // per conflict during push
```

### Entity Types

All 16 entity types that participate in sync:

```csharp
private static readonly string[] SyncEntityTypes =
[
    "link", "tag", "app", "app_step", "app_trigger",
    "app_version", "app_execution_log", "app_setting", "app_settings",
    "notification", "hot_nav", "hot_nav_root", "component_type",
    "component_instance", "instance_version", "step_connection"
];
```

---

## Server-Side Locking

### SyncLock Model (Backend)

- **File**: `apps/web/app/models/sync_lock.py`
- **Table**: `sync_locks`

| Column | Type | Description |
|--------|------|-------------|
| `id` | int (PK) | Auto-increment |
| `user_id` | int (FK→users) | Lock owner |
| `client_id` | string(100) | Client identifier |
| `entity_type` | string(50) nullable | null = global lock |
| `acquired_at` | datetime | When lock was acquired |
| `expires_at` | datetime | TTL expiry |
| `heartbeat_at` | datetime | Last heartbeat |

Default TTL: **60 seconds**. Expired locks are auto-cleaned before every acquire attempt.

### Lock API Endpoints

All require JWT authentication.

| Method | Endpoint | Purpose | Key Responses |
|--------|----------|---------|---------------|
| POST | `/api/sync/lock` | Acquire lock | 200 (acquired), 409 (held by other client) |
| POST | `/api/sync/lock/heartbeat` | Extend lock TTL | 200 (refreshed), 404 (no lock) |
| DELETE | `/api/sync/lock` | Release lock | 200 (released) |
| GET | `/api/sync/lock/status` | List active locks | 200 (lock array) |

**Acquire lock request:**
```json
{
    "client_id": "abc123def456",
    "ttl_seconds": 60,
    "entity_type": null
}
```

**409 Conflict response** (lock held by another):
```json
{
    "error": "Lock held by another client",
    "held_by": "other-client-id",
    "retry_after_seconds": 45,
    "lock": { ... }
}
```

**Re-acquisition**: If the same `client_id` already holds the lock, the server refreshes it instead of rejecting.

**Release** accepts `client_id` and `entity_type` from either JSON body or query parameters:
```
DELETE /api/sync/lock?client_id=abc123def456
```

---

## Backend Sync Endpoints

All under `/api/sync/` prefix. JWT required.

### Push: `POST /api/sync/push`

```json
{
    "client_id": "abc123def456",
    "changes": [
        {
            "entity_type": "link",
            "action": "update",
            "local_id": 42,
            "client_sync_version": 5
        }
    ]
}
```

Response:
```json
{
    "results": [
        {
            "entity_type": "link",
            "local_id": 42,
            "status": "applied",
            "server_id": 100,
            "server_sync_version": 6
        }
    ],
    "sync_token": "...",
    "server_time": "2026-02-24T12:00:00Z"
}
```

Status values: `"applied"`, `"conflict"`, `"error"`.

For conflicts, the result includes `conflict_data` with the server's current version.

### Pull: `POST /api/sync/pull`

```json
{
    "client_id": "abc123def456",
    "last_sync_versions": {
        "link": 5,
        "tag": 3
    }
}
```

### Resolve Conflict: `POST /api/sync/resolve-conflict`

```json
{
    "entity_type": "link",
    "entity_id": 100,
    "resolution": "keepserver",
    "merged_data": null
}
```

### Full Export: `GET /api/sync/full-export`

Returns all data for the authenticated user — used for initial full download.

---

## Backend CRUD Endpoints (Non-Sync)

In addition to the sync-specific routes above, the backend provides standard CRUD endpoints under `/api/links/`:

### Toggle Favorite: `POST /api/links/<id>/toggle-favorite`

Toggles the `is_favorite` flag on the specified link and returns the updated link.

### List Links with Favorites Filter: `GET /api/links?favorites=true`

When `favorites=true` query param is provided, returns only links marked as favorites.

### Link Model Fields

The backend `to_dict()` serialization includes all sync-relevant fields:
- `menu_placement` — comma-separated placement list (e.g., `"Dock"`)
- `sticky_note_font_color` — hex color string for sticky note text
- `is_favorite`, `is_hotclick`, `is_win_start_enabled`, `tray_menu_placement`

---

## IRemoteApiClient

- **Interface**: `apps/desktop/WinWork.Core/Interfaces/IRemoteApiClient.cs`
- **Implementation**: `apps/desktop/WinWork.Core/Remote/WinWorkApiClient.cs`

Generic JSON API client with JWT token management:

```csharp
public interface IRemoteApiClient
{
    bool IsAuthenticated { get; }
    Task<bool> LoginAsync(string username, string password);
    Task<ApiResponse<JsonElement>> GetJsonAsync(string endpoint);
    Task<ApiResponse<JsonElement>> PostJsonAsync(string endpoint, object? data = null);
    Task<ApiResponse<JsonElement>> PutJsonAsync(string endpoint, object? data = null);
    Task<ApiResponse<JsonElement>> DeleteJsonAsync(string endpoint);
}
```

`ApiResponse<T>` is a generic wrapper:
```csharp
public class ApiResponse<T>
{
    public bool Success { get; set; }
    public T? Data { get; set; }     // JsonElement for JSON responses
    public string? Error { get; set; }
    public int StatusCode { get; set; }
}
```

**Note on `JsonElement`**: When `T = JsonElement`, `T?` resolves to plain `JsonElement` (value type, not `Nullable<JsonElement>`). Use `data.ValueKind == JsonValueKind.Object` to check validity, NOT `.HasValue`.

---

## Database Schema (Local SQLite)

### Auto-Migration

Two-layer safety approach in `DatabaseConfiguration.cs`:

1. **EF Core**: `WinWorkDbContext.OnModelCreating()` defines entity configurations and EF handles table creation via `Database.EnsureCreated()` / migrations.
2. **Manual SQL**: `EnsureSchemaUpdatesAsync()` runs `CREATE TABLE IF NOT EXISTS` statements as a fallback for:
   - Schema changes that bypass EF migration history
   - First-time table creation when EF migrations aren't run

The `SyncTrackingEntries` table is covered by both mechanisms.

### SyncTrackingEntries DDL

```sql
CREATE TABLE IF NOT EXISTS SyncTrackingEntries (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    EntityType TEXT NOT NULL,
    LocalId INTEGER NOT NULL,
    ServerId INTEGER,
    Status INTEGER NOT NULL DEFAULT 1,
    ServerSyncVersion INTEGER NOT NULL DEFAULT 0,
    LastPushedAt TEXT,
    LastPulledAt TEXT,
    LocalModifiedAt TEXT,
    ConflictServerData TEXT,
    ConflictLocalData TEXT,
    ConflictAction TEXT,
    PendingAction TEXT NOT NULL DEFAULT 'create',
    IsDeleted INTEGER NOT NULL DEFAULT 0
);

CREATE UNIQUE INDEX IF NOT EXISTS IX_SyncTracking_EntityType_LocalId
    ON SyncTrackingEntries(EntityType, LocalId);
CREATE INDEX IF NOT EXISTS IX_SyncTracking_Status
    ON SyncTrackingEntries(Status);
CREATE INDEX IF NOT EXISTS IX_SyncTracking_EntityType_Status
    ON SyncTrackingEntries(EntityType, Status);
```

---

## Sequence Diagrams

### Push Sync

```
Client                          Server
  │                               │
  ├── POST /sync/lock ──────────►│
  │◄──── 200 {lock_id} ─────────┤
  │                               │
  ├── POST /sync/push ──────────►│
  │   {changes: [...]}            │── compare client_sync_version
  │                               │   vs server version
  │◄──── 200 {results} ─────────┤
  │   [applied/conflict/error]    │
  │                               │
  ├── DELETE /sync/lock ────────►│
  │◄──── 200 ────────────────────┤
```

### Conflict Resolution

```
Client                          Server
  │                               │
  │  (user picks KeepServer)      │
  ├── POST /sync/resolve ───────►│
  │   {resolution: "keepserver"}  │── update entity
  │◄──── 200 {sync_version} ────┤
  │                               │
  │  update local tracking        │
  │  (MarkSynced)                 │
```

### Lock Contention

```
Client A                Server              Client B
  │                       │                    │
  ├─ POST /sync/lock ───►│                    │
  │◄─ 200 (acquired) ────┤                    │
  │                       │◄── POST /sync/lock ┤
  │                       ├── 409 (locked) ───►│
  │                       │   {retry_after: N}  │
  │  ... push ...         │                    │
  ├─ DELETE /sync/lock ──►│                    │
  │◄─ 200 ───────────────┤                    │
  │                       │◄── POST /sync/lock ┤
  │                       ├── 200 (acquired) ─►│
```

---

## Integrating Sync into Repositories

To make a local repository sync-aware, call `ISyncService.MarkDirtyAsync()` after any local save:

```csharp
public class LinkRepository : ILinkRepository
{
    private readonly ISyncService? _sync;

    public async Task<Link> SaveAsync(Link link)
    {
        // Save to SQLite as normal
        _db.Links.Update(link);
        await _db.SaveChangesAsync();

        // Mark for sync (only does something in LocalWithSync mode)
        if (_sync != null)
            await _sync.MarkDirtyAsync("link", link.Id, "update");

        return link;
    }
}
```

---

## Key Design Decisions

1. **Local-first**: In hybrid mode, all writes go to SQLite first. The user never waits for the network. Sync is async and non-blocking.

2. **Server-side locking**: Prevents simultaneous pushes from corrupting data. Client-side only uses a `SemaphoreSlim(1,1)` to prevent overlapping local sync operations.

3. **Version-based conflict detection**: Each entity has a `sync_version` counter on the server. The client sends its last-known version with each push. If stale, the server returns a conflict.

4. **Config before DB**: `StorageConfiguration` uses a JSON file, not SQLite, because the storage mode must be known before deciding whether to open the database.

5. **ISyncTrackingRepository in WinWork.Data**: Placed in the Data layer (not Core) to avoid a circular project dependency (Data → Core → Data).

6. **60-second lock TTL**: Short enough to recover from crashes quickly, long enough for normal sync operations. Heartbeat extends the lock during long operations.

7. **Singleton SyncService**: A single service instance manages the auto-sync timer, semaphore, and events. Be aware of the scoped `ISyncTrackingRepository` dependency — may need `IServiceScopeFactory` if `DbContext` lifetime issues arise.

---

## File Index

| File | Layer | Purpose |
|------|-------|---------|
| `WinWork.Models/SyncTrackingEntry.cs` | Models | Sync tracking entity + SyncStatus enum |
| `WinWork.Core/Interfaces/IStorageConfiguration.cs` | Core | Storage mode interface + StorageMode enum |
| `WinWork.Core/Interfaces/ISyncService.cs` | Core | Sync service interface + result/conflict types |
| `WinWork.Core/Remote/StorageConfiguration.cs` | Core | JSON-file config implementation + StorageConfigData |
| `WinWork.Core/Remote/SyncService.cs` | Core | Full sync implementation (~579 lines) |
| `WinWork.Core/Remote/RemoteServiceCollectionExtensions.cs` | Core | DI registration: AddWinWorkSync, AddWinWorkRemoteFull |
| `WinWork.Data/Repositories/ISyncTrackingRepository.cs` | Data | Tracking repository interface |
| `WinWork.Data/Repositories/SyncTrackingRepository.cs` | Data | EF Core tracking implementation |
| `WinWork.Data/WinWorkDbContext.cs` | Data | DbSet + OnModelCreating for SyncTrackingEntries |
| `WinWork.Data/DatabaseConfiguration.cs` | Data | CREATE TABLE IF NOT EXISTS safety net |
| `WinWork.UI/App.xaml.cs` | UI | DI mode switching at startup |
| `WinWork.UI/Views/SettingsWindow.xaml.cs` | UI | Storage mode selection UI |
| `apps/web/app/models/sync_lock.py` | Backend | SyncLock SQLAlchemy model |
| `apps/web/app/routes/sync.py` | Backend | All sync + lock endpoints |
