using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of INotificationRepository.
/// </summary>
public class RemoteNotificationRepository : INotificationRepository
{
    private readonly IRemoteApiClient _api;
    public RemoteNotificationRepository(IRemoteApiClient api) => _api = api;

    public async Task<Notification> AddAsync(Notification notification)
    {
        var body = new
        {
            title = notification.Title,
            message = notification.Message,
            notification_type = notification.NotificationType,
            link_id = notification.LinkId,
            status = notification.Status,
            local_id = notification.Id,
        };
        var resp = await _api.PostJsonAsync("api/notifications", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create notification: {resp.Error}");
        return DeserializeNotification(resp.Data!.GetProperty("notification"));
    }

    public async Task<IEnumerable<Notification>> GetRecentAsync(int count = 50)
    {
        var resp = await _api.GetJsonAsync($"api/notifications?count={count}");
        if (!resp.Success) return Enumerable.Empty<Notification>();
        return resp.Data!.GetProperty("notifications").EnumerateArray()
            .Select(DeserializeNotification).ToList();
    }

    public async Task<int> GetUnreadCountAsync()
    {
        var resp = await _api.GetJsonAsync("api/notifications/unread-count");
        return resp.Success ? resp.Data!.GetProperty("count").GetInt32() : 0;
    }

    public async Task MarkReadAsync(int id)
    {
        await _api.PostAsync<JsonElement>($"api/notifications/{id}/read");
    }

    public async Task MarkAllReadAsync()
    {
        await _api.PostAsync<JsonElement>("api/notifications/mark-all-read");
    }

    public async Task DeleteAsync(int id)
    {
        await _api.DeleteAsync<JsonElement>($"api/notifications/{id}");
    }

    public async Task ClearAsync()
    {
        await _api.DeleteAsync<JsonElement>("api/notifications/clear");
    }

    private static Notification DeserializeNotification(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        Title = el.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "",
        Message = el.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "",
        NotificationType = el.TryGetProperty("notification_type", out var nt) ? nt.GetInt32() : 0,
        LinkId = el.TryGetProperty("link_id", out var lid) && lid.ValueKind != JsonValueKind.Null ? lid.GetInt32() : null,
        Status = el.TryGetProperty("status", out var s) ? s.GetString() : null,
        CreatedAt = el.TryGetProperty("created_at", out var ca) && ca.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ca.GetString()!) : DateTime.UtcNow,
        ReadAt = el.TryGetProperty("read_at", out var ra) && ra.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ra.GetString()!) : null,
    };
}
