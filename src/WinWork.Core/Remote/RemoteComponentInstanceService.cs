using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of IComponentInstanceService.
/// </summary>
public class RemoteComponentInstanceService : IComponentInstanceService
{
    private readonly IRemoteApiClient _api;
    public RemoteComponentInstanceService(IRemoteApiClient api) => _api = api;

    public async Task<List<ComponentInstance>> GetAllAsync()
    {
        var resp = await _api.GetJsonAsync("api/component-instances");
        return resp.Success
            ? resp.Data!.GetProperty("instances").EnumerateArray().Select(DeserializeInstance).ToList()
            : new List<ComponentInstance>();
    }

    public async Task<ComponentInstance?> GetByIdAsync(int id)
    {
        var resp = await _api.GetJsonAsync($"api/component-instances/{id}");
        return resp.Success ? DeserializeInstance(resp.Data!.GetProperty("instance")) : null;
    }

    public async Task<ComponentInstance> CreateAsync(
        int componentTypeId, string name, string description,
        string configuration, string icon, string color)
    {
        var body = new
        {
            component_type_id = componentTypeId,
            name,
            description,
            configuration,
            icon,
            color,
        };
        var resp = await _api.PostJsonAsync("api/component-instances", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create instance: {resp.Error}");
        return DeserializeInstance(resp.Data!.GetProperty("instance"));
    }

    public async Task<ComponentInstance> UpdateAsync(int id, string name, string description, string configuration)
    {
        var body = new { name, description, configuration };
        var resp = await _api.PutAsync<JsonElement>($"api/component-instances/{id}", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to update instance: {resp.Error}");
        return DeserializeInstance(resp.Data!.GetProperty("instance"));
    }

    public async Task<ComponentInstance> DuplicateAsync(int id, string newName)
    {
        var body = new { new_name = newName };
        var resp = await _api.PostJsonAsync($"api/component-instances/{id}/duplicate", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to duplicate instance: {resp.Error}");
        return DeserializeInstance(resp.Data!.GetProperty("instance"));
    }

    public async Task<bool> IsNameUniqueAsync(string name, int? excludeId = null)
    {
        var url = $"api/component-instances/check-name?name={Uri.EscapeDataString(name)}";
        if (excludeId.HasValue) url += $"&exclude_id={excludeId}";
        var resp = await _api.GetJsonAsync(url);
        return resp.Success && resp.Data!.GetProperty("is_unique").GetBoolean();
    }

    public async Task<string> GetNextAvailableNameAsync(string baseName)
    {
        // Try names like "baseName", "baseName (2)", "baseName (3)", etc.
        if (await IsNameUniqueAsync(baseName)) return baseName;
        for (int i = 2; i <= 100; i++)
        {
            var candidate = $"{baseName} ({i})";
            if (await IsNameUniqueAsync(candidate)) return candidate;
        }
        return $"{baseName} ({Guid.NewGuid():N[..6]})";
    }

    public async Task<int> GetUsageCountAsync(int id)
    {
        var resp = await _api.GetJsonAsync($"api/component-instances/{id}/usage-count");
        return resp.Success ? resp.Data!.GetProperty("count").GetInt32() : 0;
    }

    public async Task<int> DeleteAsync(int id, bool convertToIndependent)
    {
        var url = $"api/component-instances/{id}?convert_to_independent={convertToIndependent.ToString().ToLower()}";
        var resp = await _api.DeleteAsync<JsonElement>(url);
        if (!resp.Success) throw new InvalidOperationException($"Failed to delete instance {id}: {resp.Error}");
        return resp.Data!.TryGetProperty("affected_workflows", out var aw) ? aw.GetInt32() : 0;
    }

    public async Task ConvertToIndependentAsync(int appStepId)
    {
        var resp = await _api.PostAsync<JsonElement>($"api/app-steps/{appStepId}/convert-to-independent");
        if (!resp.Success)
            throw new InvalidOperationException($"Failed to convert step {appStepId}: {resp.Error}");
    }

    public async Task<List<InstanceVersion>> GetVersionHistoryAsync(int instanceId)
    {
        var resp = await _api.GetJsonAsync($"api/component-instances/{instanceId}/versions");
        return resp.Success
            ? resp.Data!.GetProperty("versions").EnumerateArray().Select(DeserializeVersion).ToList()
            : new List<InstanceVersion>();
    }

    public async Task<ComponentInstance> RollbackToVersionAsync(int instanceId, int targetVersionId, string? changeNotes = null)
    {
        var body = new { change_notes = changeNotes };
        var resp = await _api.PostJsonAsync(
            $"api/component-instances/{instanceId}/rollback/{targetVersionId}", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to rollback: {resp.Error}");
        return DeserializeInstance(resp.Data!.GetProperty("instance"));
    }

    public async Task<InstanceVersion?> GetVersionAsync(int versionId)
    {
        var resp = await _api.GetJsonAsync($"api/instance-versions/{versionId}");
        return resp.Success ? DeserializeVersion(resp.Data!.GetProperty("version")) : null;
    }

    // ─── Serialization helpers ──────────────────────────────────────

    private static ComponentInstance DeserializeInstance(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        ComponentTypeId = el.TryGetProperty("component_type_id", out var ctid) ? ctid.GetInt32() : 0,
        Name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
        Description = el.TryGetProperty("description", out var d) ? d.GetString() : null,
        Configuration = el.TryGetProperty("configuration", out var cfg) ? cfg.GetString() ?? "{}" : "{}",
        Icon = el.TryGetProperty("icon", out var ic) ? ic.GetString() : null,
        Color = el.TryGetProperty("color", out var c) ? c.GetString() : null,
        Version = el.TryGetProperty("version", out var v) ? v.GetInt32() : 1,
        CreatedAt = el.TryGetProperty("created_at", out var ca) && ca.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ca.GetString()!) : DateTime.UtcNow,
        UpdatedAt = el.TryGetProperty("updated_at", out var ua) && ua.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ua.GetString()!) : DateTime.UtcNow,
    };

    private static InstanceVersion DeserializeVersion(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        ComponentInstanceId = el.TryGetProperty("component_instance_id", out var cii) ? cii.GetInt32() : 0,
        VersionNumber = el.TryGetProperty("version_number", out var vn) ? vn.GetInt32() : 0,
        Configuration = el.TryGetProperty("configuration", out var cfg) ? cfg.GetString() ?? "{}" : "{}",
        ChangeNotes = el.TryGetProperty("change_notes", out var cn) ? cn.GetString() : null,
        CreatedAt = el.TryGetProperty("created_at", out var ca) && ca.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ca.GetString()!) : DateTime.UtcNow,
    };
}
