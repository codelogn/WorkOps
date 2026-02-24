using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of IAppStepService.
/// </summary>
public class RemoteAppStepService : IAppStepService
{
    private readonly IRemoteApiClient _api;
    public RemoteAppStepService(IRemoteApiClient api) => _api = api;

    public async Task<AppStep> GetStepAsync(int id)
    {
        var resp = await _api.GetJsonAsync($"api/app-steps/{id}");
        if (!resp.Success) throw new InvalidOperationException($"Failed to get step {id}: {resp.Error}");
        return DeserializeStep(resp.Data!.GetProperty("step"));
    }

    public async Task<IEnumerable<AppStep>> GetAppStepsAsync(int appId)
    {
        var resp = await _api.GetJsonAsync($"api/apps/{appId}/steps");
        if (!resp.Success) return Enumerable.Empty<AppStep>();
        return resp.Data!.GetProperty("steps").EnumerateArray()
            .Select(DeserializeStep).ToList();
    }

    public async Task<AppStep> CreateStepAsync(AppStep step)
    {
        var body = StepToDict(step);
        var resp = await _api.PostJsonAsync($"api/apps/{step.AppId}/steps", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create step: {resp.Error}");
        return DeserializeStep(resp.Data!.GetProperty("step"));
    }

    public async Task<AppStep> UpdateStepAsync(AppStep step)
    {
        var body = StepToDict(step);
        var resp = await _api.PutAsync<JsonElement>($"api/app-steps/{step.Id}", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to update step: {resp.Error}");
        return DeserializeStep(resp.Data!.GetProperty("step"));
    }

    public async Task DeleteStepAsync(int id)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/app-steps/{id}");
        if (!resp.Success) throw new InvalidOperationException($"Failed to delete step {id}: {resp.Error}");
    }

    public async Task<StepConnection> CreateConnectionAsync(StepConnection connection)
    {
        var body = ConnectionToDict(connection);
        var resp = await _api.PostJsonAsync($"api/apps/{connection.AppId}/connections", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create connection: {resp.Error}");
        return DeserializeConnection(resp.Data!.GetProperty("connection"));
    }

    public async Task DeleteConnectionAsync(int id)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/connections/{id}");
        if (!resp.Success) throw new InvalidOperationException($"Failed to delete connection {id}: {resp.Error}");
    }

    public async Task<IEnumerable<StepConnection>> GetAppConnectionsAsync(int appId)
    {
        var resp = await _api.GetJsonAsync($"api/apps/{appId}/connections");
        if (!resp.Success) return Enumerable.Empty<StepConnection>();
        return resp.Data!.GetProperty("connections").EnumerateArray()
            .Select(DeserializeConnection).ToList();
    }

    // ─── Serialization helpers ──────────────────────────────────────

    private static Dictionary<string, object?> StepToDict(AppStep step) => new()
    {
        ["app_id"] = step.AppId,
        ["component_type_id"] = step.ComponentTypeId,
        ["step_name"] = step.StepName,
        ["step_order"] = step.StepOrder,
        ["configuration"] = step.Configuration,
        ["position_x"] = step.PositionX,
        ["position_y"] = step.PositionY,
        ["component_instance_id"] = step.ComponentInstanceId,
        ["instance_version"] = step.InstanceVersion,
        ["invoked_app_id"] = step.InvokedAppId,
        ["local_id"] = step.Id,
    };

    private static Dictionary<string, object?> ConnectionToDict(StepConnection c) => new()
    {
        ["app_id"] = c.AppId,
        ["from_step_id"] = c.FromStepId,
        ["to_step_id"] = c.ToStepId,
        ["output_mappings_json"] = c.OutputMappingsJson,
        ["connection_condition"] = c.ConnectionCondition,
        ["priority"] = c.Priority,
        ["local_id"] = c.Id,
    };

    private static AppStep DeserializeStep(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        AppId = el.TryGetProperty("app_id", out var aid) ? aid.GetInt32() : 0,
        ComponentTypeId = el.TryGetProperty("component_type_id", out var ctid) ? ctid.GetInt32() : 0,
        StepName = el.TryGetProperty("step_name", out var sn) ? sn.GetString() ?? "" : "",
        StepOrder = el.TryGetProperty("step_order", out var so) ? so.GetInt32() : 0,
        Configuration = el.TryGetProperty("configuration", out var cfg) ? cfg.GetString() ?? "{}" : "{}",
        PositionX = el.TryGetProperty("position_x", out var px) ? px.GetDouble() : 0,
        PositionY = el.TryGetProperty("position_y", out var py) ? py.GetDouble() : 0,
        ComponentInstanceId = el.TryGetProperty("component_instance_id", out var cii)
            && cii.ValueKind != JsonValueKind.Null ? cii.GetInt32() : null,
        InstanceVersion = el.TryGetProperty("instance_version", out var iv)
            && iv.ValueKind != JsonValueKind.Null ? iv.GetInt32() : null,
        InvokedAppId = el.TryGetProperty("invoked_app_id", out var iai)
            && iai.ValueKind != JsonValueKind.Null ? iai.GetInt32() : null,
    };

    private static StepConnection DeserializeConnection(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        AppId = el.TryGetProperty("app_id", out var aid) ? aid.GetInt32() : 0,
        FromStepId = el.TryGetProperty("from_step_id", out var fid) ? fid.GetInt32() : 0,
        ToStepId = el.TryGetProperty("to_step_id", out var tid) ? tid.GetInt32() : 0,
        OutputMappingsJson = el.TryGetProperty("output_mappings_json", out var om)
            ? om.GetString() ?? "[]" : "[]",
        ConnectionCondition = el.TryGetProperty("connection_condition", out var cc) ? cc.GetString() : null,
        Priority = el.TryGetProperty("priority", out var p) ? p.GetInt32() : 0,
    };
}
