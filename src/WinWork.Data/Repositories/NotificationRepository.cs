using System;
using Microsoft.EntityFrameworkCore;
using WinWork.Models;

namespace WinWork.Data.Repositories;

public class NotificationRepository : INotificationRepository
{
    private readonly WinWorkDbContext _context;

    public NotificationRepository(WinWorkDbContext context)
    {
        _context = context;
    }

    public async Task<Notification> AddAsync(Notification notification)
    {
        notification.CreatedAt = DateTime.UtcNow;
        _context.Notifications.Add(notification);
        await _context.SaveChangesAsync();
        return notification;
    }

    public async Task<IEnumerable<Notification>> GetRecentAsync(int count = 50)
    {
        return await _context.Notifications
            .OrderByDescending(n => n.CreatedAt)
            .Take(count)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<int> GetUnreadCountAsync()
    {
        return await _context.Notifications.CountAsync(n => n.ReadAt == null);
    }

    public async Task MarkReadAsync(int id)
    {
        var entity = await _context.Notifications.FirstOrDefaultAsync(n => n.Id == id);
        if (entity != null && entity.ReadAt == null)
        {
            entity.ReadAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }
    }

    public async Task MarkAllReadAsync()
    {
        var unread = await _context.Notifications.Where(n => n.ReadAt == null).ToListAsync();
        if (unread.Count == 0) return;
        foreach (var n in unread)
        {
            n.ReadAt = DateTime.UtcNow;
        }
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await _context.Notifications.FirstOrDefaultAsync(n => n.Id == id);
        if (entity != null)
        {
            _context.Notifications.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task ClearAsync()
    {
        _context.Notifications.RemoveRange(_context.Notifications);
        await _context.SaveChangesAsync();
    }
}
