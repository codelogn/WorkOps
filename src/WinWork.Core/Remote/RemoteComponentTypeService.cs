using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of IComponentTypeService.
/// CRUD operations go through the API. GetComponentExecutor() still uses
/// local IServiceProvider since component executors run on the desktop.
/// </summary>
public class RemoteComponentTypeService : IComponentTypeService
{
    private readonly IRemoteApiClient _api;
    private readonly IServiceProvider? _serviceProvider;

    public RemoteComponentTypeService(IRemoteApiClient api, IServiceProvider? serviceProvider = null)
    {
        _api = api;
        _serviceProvider = serviceProvider;
    }

    public async Task<ComponentType> GetComponentTypeAsync(int id)
    {
        var resp = await _api.GetJsonAsync($"api/component-types/{id}");
        if (!resp.Success) throw new InvalidOperationException($"Failed to get component type {id}: {resp.Error}");
        return DeserializeType(resp.Data!.GetProperty("component_type"));
    }

    public async Task<ComponentType?> GetComponentByNameAsync(string name)
    {
        var resp = await _api.GetJsonAsync($"api/component-types/by-name/{Uri.EscapeDataString(name)}");
        return resp.Success ? DeserializeType(resp.Data!.GetProperty("component_type")) : null;
    }

    public async Task<IEnumerable<ComponentType>> GetAllComponentTypesAsync()
    {
        var resp = await _api.GetJsonAsync("api/component-types");
        return resp.Success
            ? resp.Data!.GetProperty("component_types").EnumerateArray().Select(DeserializeType).ToList()
            : Enumerable.Empty<ComponentType>();
    }

    public async Task<IEnumerable<ComponentType>> GetComponentTypesByCategoryAsync(string category)
    {
        var resp = await _api.GetJsonAsync($"api/component-types?category={Uri.EscapeDataString(category)}");
        return resp.Success
            ? resp.Data!.GetProperty("component_types").EnumerateArray().Select(DeserializeType).ToList()
            : Enumerable.Empty<ComponentType>();
    }

    public async Task<ComponentType> CreateComponentTypeAsync(ComponentType componentType)
    {
        var body = TypeToDict(componentType);
        var resp = await _api.PostJsonAsync("api/component-types", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create component type: {resp.Error}");
        return DeserializeType(resp.Data!.GetProperty("component_type"));
    }

    public async Task<ComponentType> UpdateComponentTypeAsync(ComponentType componentType)
    {
        var body = TypeToDict(componentType);
        var resp = await _api.PutAsync<JsonElement>($"api/component-types/{componentType.Id}", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to update component type: {resp.Error}");
        return DeserializeType(resp.Data!.GetProperty("component_type"));
    }

    public async Task DeleteComponentTypeAsync(int id)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/component-types/{id}");
        if (!resp.Success) throw new InvalidOperationException($"Failed to delete component type {id}: {resp.Error}");
    }

    public IAppComponent GetComponentExecutor(string executorClass)
    {
        // Component executors always run locally on the desktop.
        // Resolve from local IServiceProvider even in remote mode.
        if (_serviceProvider == null)
            throw new InvalidOperationException(
                "ServiceProvider is required for component execution in remote mode.");

        var executorType = Type.GetType(executorClass)
            ?? AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a =>
                {
                    try { return a.GetTypes(); }
                    catch { return Array.Empty<Type>(); }
                })
                .FirstOrDefault(t => t.Name == executorClass || t.FullName == executorClass);

        if (executorType == null)
            throw new InvalidOperationException($"Component executor class '{executorClass}' not found.");

        var executor = _serviceProvider.GetService(executorType)
            ?? ActivatorUtilities.CreateInstance(_serviceProvider, executorType);

        return (IAppComponent)executor;
    }

    // ─── Serialization helpers ──────────────────────────────────────

    private static Dictionary<string, object?> TypeToDict(ComponentType ct) => new()
    {
        ["name"] = ct.Name,
        ["category"] = ct.Category,
        ["display_name"] = ct.DisplayName,
        ["description"] = ct.Description,
        ["icon"] = ct.Icon,
        ["config_schema"] = ct.ConfigSchema,
        ["is_built_in"] = ct.IsBuiltIn,
        ["is_enabled"] = ct.IsEnabled,
        ["executor_class"] = ct.ExecutorClass,
        ["local_id"] = ct.Id,
    };

    private static ComponentType DeserializeType(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        Name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
        Category = el.TryGetProperty("category", out var c) ? c.GetString() ?? "" : "",
        DisplayName = el.TryGetProperty("display_name", out var dn) ? dn.GetString() ?? "" : "",
        Description = el.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "",
        Icon = el.TryGetProperty("icon", out var ic) ? ic.GetString() ?? "" : "",
        ConfigSchema = el.TryGetProperty("config_schema", out var cs) ? cs.GetString() ?? "{}" : "{}",
        IsBuiltIn = el.TryGetProperty("is_built_in", out var ib) && ib.GetBoolean(),
        IsEnabled = !el.TryGetProperty("is_enabled", out var ie) || ie.GetBoolean(),
        ExecutorClass = el.TryGetProperty("executor_class", out var ec) ? ec.GetString() ?? "" : "",
        CreatedAt = el.TryGetProperty("created_at", out var ca) && ca.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ca.GetString()!) : DateTime.UtcNow,
        UpdatedAt = el.TryGetProperty("updated_at", out var ua) && ua.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ua.GetString()!) : DateTime.UtcNow,
    };
}
