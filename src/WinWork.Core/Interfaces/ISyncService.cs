namespace WinWork.Core.Interfaces;

/// <summary>
/// Bidirectional sync service between local SQLite and remote API.
/// Supports server-side locking, per-entity conflict tracking, and 3-mode storage.
/// </summary>
public interface ISyncService
{
    /// <summary>Whether a sync operation is currently running.</summary>
    bool IsSyncing { get; }
    
    /// <summary>Last sync timestamp.</summary>
    DateTime? LastSyncTime { get; }
    
    /// <summary>Event raised when sync completes.</summary>
    event EventHandler<SyncResultEventArgs>? SyncCompleted;
    
    /// <summary>Event raised when a conflict is detected during sync.</summary>
    event EventHandler<SyncConflictEventArgs>? ConflictDetected;
    
    /// <summary>Push local changes to server (acquires lock, pushes dirty entities, releases lock).</summary>
    Task<SyncResult> PushChangesAsync();
    
    /// <summary>Pull server changes to local.</summary>
    Task<SyncResult> PullChangesAsync();
    
    /// <summary>Full bidirectional sync: push → pull.</summary>
    Task<SyncResult> SyncAsync();
    
    /// <summary>Full export of local data to server (initial upload).</summary>
    Task<SyncResult> FullUploadAsync();
    
    /// <summary>Full import of server data to local (initial download).</summary>
    Task<SyncResult> FullDownloadAsync();
    
    /// <summary>Resolve a sync conflict.</summary>
    Task ResolveConflictAsync(SyncConflict conflict, ConflictResolution resolution, object? mergedData = null);
    
    /// <summary>Get sync status summary (per entity type counts).</summary>
    Task<SyncStatusSummary> GetSyncStatusAsync();
    
    /// <summary>Start auto-sync timer.</summary>
    void StartAutoSync(int intervalSeconds = 300);
    
    /// <summary>Stop auto-sync timer.</summary>
    void StopAutoSync();
    
    /// <summary>Mark a local entity as dirty (needs push). Called by local repos after save.</summary>
    Task MarkDirtyAsync(string entityType, int localId, string action = "update");
    
    /// <summary>Get all conflicts that need user resolution.</summary>
    Task<List<SyncConflict>> GetPendingConflictsAsync();
}

public class SyncResult
{
    public bool Success { get; set; }
    public int PushedCount { get; set; }
    public int PulledCount { get; set; }
    public int ConflictCount { get; set; }
    public int ErrorCount { get; set; }
    public List<SyncConflict> Conflicts { get; set; } = new();
    public List<string> Errors { get; set; } = new();
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    
    /// <summary>Whether the push was rejected because another client holds the lock.</summary>
    public bool LockedByOtherClient { get; set; }
    public string? LockHeldBy { get; set; }
    public int RetryAfterSeconds { get; set; }
    
    /// <summary>Convenience: first error message, or null.</summary>
    public string? Error
    {
        get => Errors.Count > 0 ? Errors[0] : null;
        set { if (value != null) { Errors.Clear(); Errors.Add(value); } }
    }
}

public class SyncConflict
{
    public string EntityType { get; set; } = "";
    public int LocalId { get; set; }
    public int ServerId { get; set; }
    public string? ServerData { get; set; }
    public string? ClientData { get; set; }
    public int ServerSyncVersion { get; set; }
    public string? ConflictAction { get; set; }
}

public enum ConflictResolution
{
    KeepServer,
    KeepClient,
    Merge,
    /// <summary>Accept server version AND keep local version as a separate copy.</summary>
    SaveAsCopy,
}

/// <summary>Per-entity-type sync status counts.</summary>
public class SyncStatusSummary
{
    public int TotalTracked { get; set; }
    public int Synced { get; set; }
    public int PendingPush { get; set; }
    public int Conflicted { get; set; }
    public Dictionary<string, EntitySyncStatus> ByEntityType { get; set; } = new();
}

public class EntitySyncStatus
{
    public string EntityType { get; set; } = "";
    public int Total { get; set; }
    public int Synced { get; set; }
    public int PendingPush { get; set; }
    public int Conflicted { get; set; }
}

public class SyncResultEventArgs : EventArgs
{
    public SyncResult Result { get; }
    public SyncResultEventArgs(SyncResult result) => Result = result;
}

public class SyncConflictEventArgs : EventArgs
{
    public SyncConflict Conflict { get; }
    public SyncConflictEventArgs(SyncConflict conflict) => Conflict = conflict;
}
