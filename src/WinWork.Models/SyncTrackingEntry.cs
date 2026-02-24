using System;

namespace WinWork.Models;

/// <summary>
/// Tracks the sync state of every local entity with the remote server.
/// Stored in local SQLite — one row per tracked entity.
/// </summary>
public class SyncTrackingEntry
{
    public int Id { get; set; }
    
    /// <summary>Entity type name, e.g. "link", "tag", "app".</summary>
    public string EntityType { get; set; } = string.Empty;
    
    /// <summary>Local SQLite ID of the entity.</summary>
    public int LocalId { get; set; }
    
    /// <summary>Server-side ID (null until first push).</summary>
    public int? ServerId { get; set; }
    
    /// <summary>Current sync status.</summary>
    public SyncStatus Status { get; set; } = SyncStatus.PendingPush;
    
    /// <summary>Last known server sync version for this entity.</summary>
    public long ServerSyncVersion { get; set; } = 0;
    
    /// <summary>When this entity was last successfully pushed to the server.</summary>
    public DateTime? LastPushedAt { get; set; }
    
    /// <summary>When this entity was last successfully pulled from the server.</summary>
    public DateTime? LastPulledAt { get; set; }
    
    /// <summary>When the entity was locally modified (triggers PendingPush).</summary>
    public DateTime? LocalModifiedAt { get; set; }
    
    /// <summary>Server data snapshot when a conflict is detected (JSON).</summary>
    public string? ConflictServerData { get; set; }
    
    /// <summary>Local data snapshot when a conflict is detected (JSON).</summary>
    public string? ConflictLocalData { get; set; }
    
    /// <summary>Action that caused the conflict: create, update, delete.</summary>
    public string? ConflictAction { get; set; }
    
    /// <summary>Which action should be synced: create, update, delete.</summary>
    public string PendingAction { get; set; } = "create";
    
    /// <summary>Whether this entity has been soft-deleted locally and needs a delete push.</summary>
    public bool IsDeleted { get; set; } = false;
}

/// <summary>
/// Sync status for a tracked entity.
/// </summary>
public enum SyncStatus
{
    /// <summary>Synced with server — no local changes pending.</summary>
    Synced = 0,
    
    /// <summary>Local changes exist that haven't been pushed yet.</summary>
    PendingPush = 1,
    
    /// <summary>Conflict detected — server and client differ.</summary>
    Conflicted = 2,
    
    /// <summary>Entity was just pulled from server and hasn't been locally modified.</summary>
    PulledFromServer = 3,
    
    /// <summary>New entity created locally, never pushed.</summary>
    NewLocal = 4,
}
