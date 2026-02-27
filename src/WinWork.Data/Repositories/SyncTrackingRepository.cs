using Microsoft.EntityFrameworkCore;
using WinWork.Models;

namespace WinWork.Data.Repositories;

/// <summary>
/// EF Core implementation of ISyncTrackingRepository.
/// Manages the SyncTrackingEntries table in local SQLite.
/// </summary>
public class SyncTrackingRepository : ISyncTrackingRepository
{
    private readonly WinWorkDbContext _db;

    public SyncTrackingRepository(WinWorkDbContext db)
    {
        _db = db;
    }

    public async Task<SyncTrackingEntry?> GetAsync(string entityType, int localId)
    {
        return await _db.SyncTrackingEntries
            .FirstOrDefaultAsync(e => e.EntityType == entityType && e.LocalId == localId);
    }

    public async Task<List<SyncTrackingEntry>> GetByEntityTypeAsync(string entityType)
    {
        return await _db.SyncTrackingEntries
            .Where(e => e.EntityType == entityType)
            .ToListAsync();
    }

    public async Task<List<SyncTrackingEntry>> GetByStatusAsync(SyncStatus status)
    {
        return await _db.SyncTrackingEntries
            .Where(e => e.Status == status)
            .ToListAsync();
    }

    public async Task<List<SyncTrackingEntry>> GetDirtyEntriesAsync()
    {
        return await _db.SyncTrackingEntries
            .Where(e => e.Status == SyncStatus.PendingPush || e.Status == SyncStatus.NewLocal)
            .ToListAsync();
    }

    public async Task<List<SyncTrackingEntry>> GetConflictedEntriesAsync()
    {
        return await _db.SyncTrackingEntries
            .Where(e => e.Status == SyncStatus.Conflicted)
            .ToListAsync();
    }

    public async Task UpsertAsync(SyncTrackingEntry entry)
    {
        var existing = await _db.SyncTrackingEntries
            .FirstOrDefaultAsync(e => e.EntityType == entry.EntityType && e.LocalId == entry.LocalId);

        if (existing != null)
        {
            existing.ServerId = entry.ServerId;
            existing.Status = entry.Status;
            existing.ServerSyncVersion = entry.ServerSyncVersion;
            existing.LastPushedAt = entry.LastPushedAt;
            existing.LastPulledAt = entry.LastPulledAt;
            existing.LocalModifiedAt = entry.LocalModifiedAt;
            existing.ConflictServerData = entry.ConflictServerData;
            existing.ConflictLocalData = entry.ConflictLocalData;
            existing.ConflictAction = entry.ConflictAction;
            existing.PendingAction = entry.PendingAction;
            existing.IsDeleted = entry.IsDeleted;
        }
        else
        {
            _db.SyncTrackingEntries.Add(entry);
        }
    }

    public async Task MarkDirtyAsync(string entityType, int localId, string action = "update")
    {
        var entry = await GetAsync(entityType, localId);
        if (entry != null)
        {
            entry.Status = SyncStatus.PendingPush;
            entry.PendingAction = action;
            entry.LocalModifiedAt = DateTime.UtcNow;
            // Clear any previous conflict data
            entry.ConflictServerData = null;
            entry.ConflictLocalData = null;
            entry.ConflictAction = null;
        }
        else
        {
            _db.SyncTrackingEntries.Add(new SyncTrackingEntry
            {
                EntityType = entityType,
                LocalId = localId,
                Status = SyncStatus.NewLocal,
                PendingAction = action,
                LocalModifiedAt = DateTime.UtcNow,
            });
        }
    }

    public async Task MarkSyncedAsync(string entityType, int localId, int serverId, long serverSyncVersion)
    {
        var entry = await GetAsync(entityType, localId);
        if (entry != null)
        {
            entry.ServerId = serverId;
            entry.Status = SyncStatus.Synced;
            entry.ServerSyncVersion = serverSyncVersion;
            entry.LastPushedAt = DateTime.UtcNow;
            entry.ConflictServerData = null;
            entry.ConflictLocalData = null;
            entry.ConflictAction = null;
        }
        else
        {
            _db.SyncTrackingEntries.Add(new SyncTrackingEntry
            {
                EntityType = entityType,
                LocalId = localId,
                ServerId = serverId,
                Status = SyncStatus.Synced,
                ServerSyncVersion = serverSyncVersion,
                LastPushedAt = DateTime.UtcNow,
            });
        }
    }

    public async Task MarkConflictedAsync(string entityType, int localId, string? serverData, string? localData, string? action)
    {
        var entry = await GetAsync(entityType, localId);
        if (entry != null)
        {
            entry.Status = SyncStatus.Conflicted;
            entry.ConflictServerData = serverData;
            entry.ConflictLocalData = localData;
            entry.ConflictAction = action;
        }
        else
        {
            _db.SyncTrackingEntries.Add(new SyncTrackingEntry
            {
                EntityType = entityType,
                LocalId = localId,
                Status = SyncStatus.Conflicted,
                ConflictServerData = serverData,
                ConflictLocalData = localData,
                ConflictAction = action,
            });
        }
    }

    public async Task RemoveAsync(string entityType, int localId)
    {
        var entry = await GetAsync(entityType, localId);
        if (entry != null)
        {
            _db.SyncTrackingEntries.Remove(entry);
        }
    }

    public async Task<Dictionary<string, Dictionary<SyncStatus, int>>> GetSummaryAsync()
    {
        var entries = await _db.SyncTrackingEntries
            .GroupBy(e => new { e.EntityType, e.Status })
            .Select(g => new { g.Key.EntityType, g.Key.Status, Count = g.Count() })
            .ToListAsync();

        var result = new Dictionary<string, Dictionary<SyncStatus, int>>();
        foreach (var entry in entries)
        {
            if (!result.ContainsKey(entry.EntityType))
                result[entry.EntityType] = new Dictionary<SyncStatus, int>();
            result[entry.EntityType][entry.Status] = entry.Count;
        }
        return result;
    }

    public async Task SaveChangesAsync()
    {
        await _db.SaveChangesAsync();
    }

    public async Task<long> GetMaxServerVersionAsync(string entityType)
    {
        return await _db.SyncTrackingEntries
            .Where(e => e.EntityType == entityType)
            .MaxAsync(e => (long?)e.ServerSyncVersion) ?? 0;
    }
}
