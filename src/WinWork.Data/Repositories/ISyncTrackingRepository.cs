using WinWork.Models;

namespace WinWork.Data.Repositories;

/// <summary>
/// Repository for the local SyncTrackingEntry table in SQLite.
/// Tracks sync state of every entity that participates in sync.
/// </summary>
public interface ISyncTrackingRepository
{
    /// <summary>Get tracking entry by entity type + local ID.</summary>
    Task<SyncTrackingEntry?> GetAsync(string entityType, int localId);
    
    /// <summary>Get all entries for an entity type.</summary>
    Task<List<SyncTrackingEntry>> GetByEntityTypeAsync(string entityType);
    
    /// <summary>Get all entries with a given status.</summary>
    Task<List<SyncTrackingEntry>> GetByStatusAsync(SyncStatus status);
    
    /// <summary>Get all entries that are dirty (PendingPush, NewLocal) and need to be pushed.</summary>
    Task<List<SyncTrackingEntry>> GetDirtyEntriesAsync();
    
    /// <summary>Get all entries in conflict.</summary>
    Task<List<SyncTrackingEntry>> GetConflictedEntriesAsync();
    
    /// <summary>Create or update a tracking entry.</summary>
    Task UpsertAsync(SyncTrackingEntry entry);
    
    /// <summary>Mark an entity as dirty (local change made).</summary>
    Task MarkDirtyAsync(string entityType, int localId, string action = "update");
    
    /// <summary>Mark an entity as synced after successful push.</summary>
    Task MarkSyncedAsync(string entityType, int localId, int serverId, long serverSyncVersion);
    
    /// <summary>Mark an entity as conflicted.</summary>
    Task MarkConflictedAsync(string entityType, int localId, string? serverData, string? localData, string? action);
    
    /// <summary>Remove tracking for a deleted entity.</summary>
    Task RemoveAsync(string entityType, int localId);
    
    /// <summary>Get summary counts grouped by entity type and status.</summary>
    Task<Dictionary<string, Dictionary<SyncStatus, int>>> GetSummaryAsync();
    
    /// <summary>Save all pending changes.</summary>
    Task SaveChangesAsync();
    
    /// <summary>Get the max ServerSyncVersion for a given entity type.</summary>
    Task<long> GetMaxServerVersionAsync(string entityType);
}
