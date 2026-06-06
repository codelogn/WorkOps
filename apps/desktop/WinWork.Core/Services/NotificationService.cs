using System;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Services;

public class NotificationService : INotificationService
{
    private readonly INotificationRepository _repo;

    public NotificationService(INotificationRepository repo)
    {
        _repo = repo;
    }

    public Task<Notification> LogAsync(string title, string message, int notificationType, int? linkId = null, string? status = null)
    {
        var notification = new Notification
        {
            Title = title ?? string.Empty,
            Message = message ?? string.Empty,
            NotificationType = notificationType,
            LinkId = linkId,
            Status = status
        };
        return _repo.AddAsync(notification);
    }

    public Task<IEnumerable<Notification>> GetRecentAsync(int count = 50) => _repo.GetRecentAsync(count);

    public Task<int> GetUnreadCountAsync() => _repo.GetUnreadCountAsync();

    public Task MarkReadAsync(int id) => _repo.MarkReadAsync(id);

    public Task MarkAllReadAsync() => _repo.MarkAllReadAsync();

    public Task DeleteAsync(int id) => _repo.DeleteAsync(id);

    public Task ClearAsync() => _repo.ClearAsync();
}
