using WinWork.Models;

namespace WinWork.Core.Interfaces;

public interface INotificationService
{
    Task<Notification> LogAsync(string title, string message, int notificationType, int? linkId = null, string? status = null);
    Task<IEnumerable<Notification>> GetRecentAsync(int count = 50);
    Task<int> GetUnreadCountAsync();
    Task MarkReadAsync(int id);
    Task MarkAllReadAsync();
    Task DeleteAsync(int id);
    Task ClearAsync();
}
