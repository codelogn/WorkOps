using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of ISettingsRepository.
/// </summary>
public class RemoteSettingsRepository : ISettingsRepository
{
    private readonly IRemoteApiClient _api;
    public RemoteSettingsRepository(IRemoteApiClient api) => _api = api;

    public async Task<IEnumerable<AppSettings>> GetAllAsync()
    {
        var resp = await _api.GetJsonAsync("api/settings");
        if (!resp.Success) return Enumerable.Empty<AppSettings>();
        return resp.Data!.GetProperty("settings").EnumerateArray()
            .Select(DeserializeSetting).ToList();
    }

    public async Task<AppSettings?> GetByKeyAsync(string key)
    {
        var resp = await _api.GetJsonAsync($"api/settings/key/{Uri.EscapeDataString(key)}");
        return resp.Success ? DeserializeSetting(resp.Data!.GetProperty("setting")) : null;
    }

    public async Task<string?> GetValueAsync(string key)
    {
        var resp = await _api.GetJsonAsync($"api/settings/key/{Uri.EscapeDataString(key)}/value");
        if (!resp.Success) return null;
        var val = resp.Data!.GetProperty("value");
        return val.ValueKind == JsonValueKind.Null ? null : val.GetString();
    }

    public async Task<T?> GetValueAsync<T>(string key) where T : struct
    {
        var stringVal = await GetValueAsync(key);
        if (stringVal == null) return null;

        var type = typeof(T);
        try
        {
            if (type == typeof(bool)) return (T)(object)bool.Parse(stringVal);
            if (type == typeof(int)) return (T)(object)int.Parse(stringVal);
            if (type == typeof(double)) return (T)(object)double.Parse(stringVal);
            if (type == typeof(DateTime)) return (T)(object)DateTime.Parse(stringVal);
            return null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> SetValueAsync(string key, string value)
    {
        var resp = await _api.PostAsync<JsonElement>("api/settings", new { key, value });
        return resp.Success;
    }

    public async Task<bool> SetValueAsync<T>(string key, T value) where T : struct
    {
        return await SetValueAsync(key, value.ToString() ?? "");
    }

    public async Task<AppSettings> CreateAsync(AppSettings settings)
    {
        var body = new { key = settings.Key, value = settings.Value, description = settings.Description, local_id = settings.Id };
        var resp = await _api.PostJsonAsync("api/settings", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create setting: {resp.Error}");
        return DeserializeSetting(resp.Data!.GetProperty("setting"));
    }

    public async Task<AppSettings> UpdateAsync(AppSettings settings)
    {
        var body = new { key = settings.Key, value = settings.Value, description = settings.Description };
        var resp = await _api.PostJsonAsync("api/settings", body); // Upsert endpoint
        if (!resp.Success) throw new InvalidOperationException($"Failed to update setting: {resp.Error}");
        return DeserializeSetting(resp.Data!.GetProperty("setting"));
    }

    public async Task<bool> DeleteAsync(string key)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/settings/key/{Uri.EscapeDataString(key)}");
        return resp.Success;
    }

    private static AppSettings DeserializeSetting(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        Key = el.TryGetProperty("key", out var k) ? k.GetString() ?? "" : "",
        Value = el.TryGetProperty("value", out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() ?? "" : "",
        Description = el.TryGetProperty("description", out var d) ? d.GetString() : null,
    };
}
