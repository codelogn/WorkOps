using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of IAppTriggerService.
/// </summary>
public class RemoteAppTriggerService : IAppTriggerService
{
    private readonly IRemoteApiClient _api;
    public RemoteAppTriggerService(IRemoteApiClient api) => _api = api;

    public async Task<List<AppTrigger>> GetTriggersAsync(int appId)
    {
        var resp = await _api.GetJsonAsync($"api/apps/{appId}/triggers");
        return resp.Success
            ? resp.Data!.GetProperty("triggers").EnumerateArray().Select(DeserializeTrigger).ToList()
            : new List<AppTrigger>();
    }

    public async Task<List<AppTrigger>> GetActiveCronTriggersAsync()
    {
        var resp = await _api.GetJsonAsync("api/triggers/active-cron");
        return resp.Success
            ? resp.Data!.GetProperty("triggers").EnumerateArray().Select(DeserializeTrigger).ToList()
            : new List<AppTrigger>();
    }

    public async Task<List<AppTrigger>> GetStartupTriggersAsync()
    {
        var resp = await _api.GetJsonAsync("api/triggers/startup");
        return resp.Success
            ? resp.Data!.GetProperty("triggers").EnumerateArray().Select(DeserializeTrigger).ToList()
            : new List<AppTrigger>();
    }

    public async Task<AppTrigger?> GetTriggerAsync(int triggerId)
    {
        var resp = await _api.GetJsonAsync($"api/triggers/{triggerId}");
        return resp.Success ? DeserializeTrigger(resp.Data!.GetProperty("trigger")) : null;
    }

    public async Task<AppTrigger> CreateTriggerAsync(AppTrigger trigger)
    {
        var body = TriggerToDict(trigger);
        var resp = await _api.PostJsonAsync($"api/apps/{trigger.AppId}/triggers", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create trigger: {resp.Error}");
        return DeserializeTrigger(resp.Data!.GetProperty("trigger"));
    }

    public async Task<bool> UpdateTriggerAsync(AppTrigger trigger)
    {
        var body = TriggerToDict(trigger);
        var resp = await _api.PutAsync<JsonElement>($"api/triggers/{trigger.Id}", body);
        return resp.Success;
    }

    public async Task<bool> DeleteTriggerAsync(int triggerId)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/triggers/{triggerId}");
        return resp.Success;
    }

    public async Task<bool> EnableTriggerAsync(int triggerId, bool enabled)
    {
        var resp = await _api.PostAsync<JsonElement>($"api/triggers/{triggerId}/enable",
            new { enabled });
        return resp.Success;
    }

    // ─── Serialization helpers ──────────────────────────────────────

    private static Dictionary<string, object?> TriggerToDict(AppTrigger t) => new()
    {
        ["app_id"] = t.AppId,
        ["trigger_type"] = t.TriggerType,
        ["trigger_config"] = t.TriggerConfig,
        ["cron_expression"] = t.CronExpression,
        ["hotkey_combo"] = t.HotkeyCombo,
        ["is_enabled"] = t.IsEnabled,
        ["local_id"] = t.Id,
    };

    private static AppTrigger DeserializeTrigger(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        AppId = el.TryGetProperty("app_id", out var aid) ? aid.GetInt32() : 0,
        TriggerType = el.TryGetProperty("trigger_type", out var tt) ? tt.GetString() ?? "" : "",
        TriggerConfig = el.TryGetProperty("trigger_config", out var tc) ? tc.GetString() ?? "{}" : "{}",
        CronExpression = el.TryGetProperty("cron_expression", out var ce) ? ce.GetString() : null,
        HotkeyCombo = el.TryGetProperty("hotkey_combo", out var hk) ? hk.GetString() : null,
        IsEnabled = !el.TryGetProperty("is_enabled", out var ie) || ie.GetBoolean(),
        CreatedAt = el.TryGetProperty("created_at", out var ca) && ca.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ca.GetString()!) : DateTime.UtcNow,
    };
}
