using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WinWork.Models;

namespace WinWork.Data.Repositories;

public class WhiteboardSnapshotRepository : IWhiteboardSnapshotRepository
{
    private readonly WinWorkDbContext _context;

    public WhiteboardSnapshotRepository(WinWorkDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<WhiteboardSnapshot>> GetByLinkIdAsync(int linkId)
    {
        return await _context.WhiteboardSnapshots
            .Where(s => s.LinkId == linkId)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync();
    }

    public async Task<WhiteboardSnapshot> CreateAsync(WhiteboardSnapshot snapshot)
    {
        _context.WhiteboardSnapshots.Add(snapshot);
        await _context.SaveChangesAsync();
        return snapshot;
    }

    public async Task DeleteAsync(int snapshotId)
    {
        var snap = await _context.WhiteboardSnapshots.FindAsync(snapshotId);
        if (snap != null)
        {
            _context.WhiteboardSnapshots.Remove(snap);
            await _context.SaveChangesAsync();
        }
    }
}
