using System;
using Microsoft.EntityFrameworkCore;
using WinWork.Models;

namespace WinWork.Data.Repositories;

public class NotificationRepository : INotificationRepository
{
    private readonly IDbContextFactory<WinWorkDbContext> _contextFactory;

    public NotificationRepository(IDbContextFactory<WinWorkDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<Notification> AddAsync(Notification notification)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        notification.CreatedAt = DateTime.UtcNow;
        context.Notifications.Add(notification);
        await context.SaveChangesAsync();
        return notification;
    }

    public async Task<IEnumerable<Notification>> GetRecentAsync(int count = 50)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Notifications
            .OrderByDescending(n => n.CreatedAt)
            .Take(count)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<int> GetUnreadCountAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Notifications.CountAsync(n => n.ReadAt == null);
    }

    public async Task MarkReadAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var entity = await context.Notifications.FirstOrDefaultAsync(n => n.Id == id);
        if (entity != null && entity.ReadAt == null)
        {
            entity.ReadAt = DateTime.UtcNow;
            await context.SaveChangesAsync();
        }
    }

    public async Task MarkAllReadAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var unread = await context.Notifications.Where(n => n.ReadAt == null).ToListAsync();
        if (unread.Count == 0) return;
        foreach (var n in unread)
        {
            n.ReadAt = DateTime.UtcNow;
        }
        await context.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var entity = await context.Notifications.FirstOrDefaultAsync(n => n.Id == id);
        if (entity != null)
        {
            context.Notifications.Remove(entity);
            await context.SaveChangesAsync();
        }
    }

    public async Task ClearAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        context.Notifications.RemoveRange(context.Notifications);
        await context.SaveChangesAsync();
    }
}
