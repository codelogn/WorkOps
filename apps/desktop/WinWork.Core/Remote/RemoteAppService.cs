using System.Text.Json;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of IAppService.
/// Handles CRUD and versioning via the Flask API.
/// Execution is hybrid: fetches app data from API, then executes locally via IWorkflowExecutor.
/// </summary>
public class RemoteAppService : IAppService
{
    private readonly IRemoteApiClient _api;
    private readonly IWorkflowExecutor _workflowExecutor;
    private readonly ILogger<RemoteAppService> _logger;
    private readonly IDataChangeNotifier? _changeNotifier;

    public RemoteAppService(
        IRemoteApiClient api,
        IWorkflowExecutor workflowExecutor,
        ILogger<RemoteAppService> logger,
        IDataChangeNotifier? changeNotifier = null)
    {
        _api = api;
        _workflowExecutor = workflowExecutor;
        _logger = logger;
        _changeNotifier = changeNotifier;
    }

    public async Task<App> GetAppAsync(int id)
    {
        var resp = await _api.GetJsonAsync($"api/apps/{id}");
        if (!resp.Success) throw new InvalidOperationException($"Failed to get app {id}: {resp.Error}");
        return DeserializeApp(resp.Data!.GetProperty("app"));
    }

    public async Task<IEnumerable<App>> GetAllAppsAsync()
    {
        var resp = await _api.GetJsonAsync("api/apps");
        return resp.Success ? DeserializeApps(resp.Data!.GetProperty("apps")) : Enumerable.Empty<App>();
    }

    public async Task<IEnumerable<App>> GetMenuAppsAsync()
    {
        var resp = await _api.GetJsonAsync("api/apps?menu_only=true");
        return resp.Success ? DeserializeApps(resp.Data!.GetProperty("apps")) : Enumerable.Empty<App>();
    }

    public async Task<IEnumerable<App>> GetServiceAppsAsync()
    {
        var resp = await _api.GetJsonAsync("api/apps?service_only=true");
        return resp.Success ? DeserializeApps(resp.Data!.GetProperty("apps")) : Enumerable.Empty<App>();
    }

    public async Task<App> CreateAppAsync(App app)
    {
        var body = AppToDict(app);
        var resp = await _api.PostJsonAsync("api/apps", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create app: {resp.Error}");
        var created = DeserializeApp(resp.Data!.GetProperty("app"));
        _changeNotifier?.NotifyAppChanged(created.Id, DataChangeKind.Created);
        return created;
    }

    public async Task<App> UpdateAppAsync(App app)
    {
        var body = AppToDict(app);
        var resp = await _api.PutAsync<JsonElement>($"api/apps/{app.Id}", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to update app: {resp.Error}");
        var updated = DeserializeApp(resp.Data!.GetProperty("app"));
        _changeNotifier?.NotifyAppChanged(updated.Id, DataChangeKind.Updated);
        return updated;
    }

    public async Task DeleteAppAsync(int id)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/apps/{id}");
        if (!resp.Success) throw new InvalidOperationException($"Failed to delete app {id}: {resp.Error}");
        _changeNotifier?.NotifyAppChanged(id, DataChangeKind.Deleted);
    }

    public async Task<AppExecutionResult> ExecuteAppAsync(
        int appId,
        Dictionary<string, object>? initialVariables = null,
        int? parentExecutionId = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("RemoteAppService: Starting hybrid execution for AppId={AppId}", appId);
        var startTime = DateTime.UtcNow;

        try
        {
            // 1. Fetch the full execution bundle from the API
            var bundleResp = await _api.GetJsonAsync($"api/apps/{appId}/execution-bundle");
            if (!bundleResp.Success)
                throw new InvalidOperationException($"Failed to fetch execution bundle for app {appId}: {bundleResp.Error}");

            var bundle = bundleResp.Data!;

            // 2. Reconstruct in-memory model graph from API data
            var app = DeserializeApp(bundle.GetProperty("app"));

            // Parse component types into a lookup
            var componentTypes = bundle.GetProperty("component_types").EnumerateArray()
                .Select(DeserializeComponentType).ToDictionary(ct => ct.Id);

            // Parse component instances into a lookup
            var componentInstances = bundle.GetProperty("component_instances").EnumerateArray()
                .Select(DeserializeComponentInstance).ToDictionary(ci => ci.Id);

            // Parse steps and attach component type/instance references
            var steps = bundle.GetProperty("steps").EnumerateArray()
                .Select(el =>
                {
                    var step = DeserializeAppStep(el);
                    step.AppId = app.Id;
                    if (componentTypes.TryGetValue(step.ComponentTypeId, out var ct))
                        step.ComponentType = ct;
                    if (step.ComponentInstanceId.HasValue &&
                        componentInstances.TryGetValue(step.ComponentInstanceId.Value, out var ci))
                        step.ComponentInstance = ci;
                    return step;
                }).ToList();

            var stepsById = steps.ToDictionary(s => s.Id);

            // Parse connections and wire to steps
            foreach (var connEl in bundle.GetProperty("connections").EnumerateArray())
            {
                var conn = DeserializeConnection(connEl);
                conn.AppId = app.Id;

                if (stepsById.TryGetValue(conn.FromStepId, out var fromStep))
                {
                    conn.FromStep = fromStep;
                    fromStep.OutgoingConnections.Add(conn);
                }
                if (stepsById.TryGetValue(conn.ToStepId, out var toStep))
                {
                    conn.ToStep = toStep;
                    toStep.IncomingConnections.Add(conn);
                }
            }

            // Parse triggers
            var triggers = bundle.GetProperty("triggers").EnumerateArray()
                .Select(el =>
                {
                    var t = DeserializeTrigger(el);
                    t.AppId = app.Id;
                    return t;
                }).ToList();

            // Wire navigation collections onto the app
            app.Steps = steps;
            app.Triggers = triggers;

            _logger.LogInformation(
                "RemoteAppService: Loaded app '{AppName}' with {StepCount} steps, {ConnCount} connections for execution",
                app.Name, steps.Count,
                steps.Sum(s => s.OutgoingConnections.Count));

            // 3. Execute locally via WorkflowExecutor
            var variables = initialVariables?.ToDictionary(
                kvp => kvp.Key,
                kvp => (object?)kvp.Value) ?? new Dictionary<string, object?>();

            var result = await _workflowExecutor.ExecuteAsync(app, variables, cancellationToken);

            // 4. Push execution log to the API
            var logBody = new Dictionary<string, object?>
            {
                ["triggered_by"] = parentExecutionId.HasValue ? $"App {parentExecutionId.Value}" : "Manual",
                ["started_at"] = startTime.ToString("o"),
                ["completed_at"] = DateTime.UtcNow.ToString("o"),
                ["status"] = result.Success ? "Success" : "Failed",
                ["error_message"] = result.ErrorMessage,
                ["execution_data"] = JsonSerializer.Serialize(new
                {
                    Variables = result.Variables,
                    StepResults = result.StepResults.Select(kvp => new
                    {
                        StepName = kvp.Key,
                        Success = kvp.Value.Success,
                        Duration = kvp.Value.Duration.TotalMilliseconds,
                        Status = kvp.Value.Status.ToString()
                    })
                }),
            };

            var logResp = await _api.PostJsonAsync($"api/apps/{appId}/executions", logBody);
            var executionLogId = 0;
            if (logResp.Success)
            {
                var execEl = logResp.Data!.GetProperty("execution");
                if (execEl.TryGetProperty("id", out var idEl))
                    executionLogId = idEl.GetInt32();
            }

            _logger.LogInformation(
                "RemoteAppService: Execution completed in {ElapsedMs}ms, Success={Success}",
                (DateTime.UtcNow - startTime).TotalMilliseconds, result.Success);

            var returnVariables = result.Variables.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value ?? new object());

            return new AppExecutionResult
            {
                ExecutionLogId = executionLogId,
                Success = result.Success,
                ErrorMessage = result.ErrorMessage,
                Variables = returnVariables,
                StartedAt = startTime,
                CompletedAt = DateTime.UtcNow
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "RemoteAppService: Execution failed for AppId={AppId}", appId);

            // Try to log the failure to the API
            try
            {
                var errorLog = new Dictionary<string, object?>
                {
                    ["triggered_by"] = parentExecutionId.HasValue ? $"App {parentExecutionId.Value}" : "Manual",
                    ["started_at"] = startTime.ToString("o"),
                    ["completed_at"] = DateTime.UtcNow.ToString("o"),
                    ["status"] = "Failed",
                    ["error_message"] = ex.Message,
                };
                await _api.PostJsonAsync($"api/apps/{appId}/executions", errorLog);
            }
            catch { /* Best-effort logging */ }

            return new AppExecutionResult
            {
                Success = false,
                ErrorMessage = ex.Message,
                Variables = initialVariables ?? new Dictionary<string, object>(),
                StartedAt = startTime,
                CompletedAt = DateTime.UtcNow
            };
        }
    }

    public async Task<IEnumerable<AppExecutionLog>> GetExecutionHistoryAsync(int appId, int limit = 100)
    {
        var resp = await _api.GetJsonAsync($"api/apps/{appId}/executions?limit={limit}");
        if (!resp.Success) return Enumerable.Empty<AppExecutionLog>();
        return resp.Data!.GetProperty("executions").EnumerateArray()
            .Select(DeserializeLog).ToList();
    }

    public async Task<AppVersion> PublishAppAsync(int appId, string? releaseNotes = null)
    {
        var body = new { release_notes = releaseNotes };
        var resp = await _api.PostJsonAsync($"api/apps/{appId}/publish", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to publish app: {resp.Error}");
        return DeserializeVersion(resp.Data!.GetProperty("version"));
    }

    public async Task<IEnumerable<AppVersion>> GetAppVersionsAsync(int appId)
    {
        var resp = await _api.GetJsonAsync($"api/apps/{appId}/versions");
        if (!resp.Success) return Enumerable.Empty<AppVersion>();
        return resp.Data!.GetProperty("versions").EnumerateArray()
            .Select(DeserializeVersion).ToList();
    }

    public async Task RestoreAppVersionAsync(int appId, int versionNumber)
    {
        var resp = await _api.PostAsync<JsonElement>($"api/apps/{appId}/restore/{versionNumber}");
        if (!resp.Success)
            throw new InvalidOperationException($"Failed to restore version {versionNumber}: {resp.Error}");
    }

    // ─── Serialization helpers ──────────────────────────────────────

    private static Dictionary<string, object?> AppToDict(App app) => new()
    {
        ["name"] = app.Name,
        ["description"] = app.Description,
        ["show_in_menu"] = app.ShowInMenu,
        ["run_as_service"] = app.RunAsService,
        ["icon"] = app.Icon,
        ["is_active"] = app.IsActive,
        ["draft_version"] = app.DraftVersion,
        ["published_version"] = app.PublishedVersion,
        ["local_id"] = app.Id,
    };

    private static App DeserializeApp(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        Name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
        Description = el.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "",
        ShowInMenu = el.TryGetProperty("show_in_menu", out var sim) && sim.GetBoolean(),
        RunAsService = el.TryGetProperty("run_as_service", out var ras) && ras.GetBoolean(),
        Icon = el.TryGetProperty("icon", out var ic) ? ic.GetString() ?? "" : "",
        IsActive = !el.TryGetProperty("is_active", out var ia) || ia.GetBoolean(),
        DraftVersion = el.TryGetProperty("draft_version", out var dv) ? dv.GetInt32() : 1,
        PublishedVersion = el.TryGetProperty("published_version", out var pv) && pv.ValueKind != JsonValueKind.Null ? pv.GetInt32() : null,
        CreatedAt = el.TryGetProperty("created_at", out var ca) && ca.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ca.GetString()!) : DateTime.UtcNow,
        UpdatedAt = el.TryGetProperty("updated_at", out var ua) && ua.ValueKind == JsonValueKind.String
            ? DateTime.Parse(ua.GetString()!) : DateTime.UtcNow,
    };

    private static List<App> DeserializeApps(JsonElement arr) =>
        arr.EnumerateArray().Select(DeserializeApp).ToList();

    private static AppExecutionLog DeserializeLog(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        AppId = el.TryGetProperty("app_id", out var aid) ? aid.GetInt32() : 0,
        TriggeredBy = el.TryGetProperty("triggered_by", out var tb) ? tb.GetString() ?? "" : "",
        StartedAt = el.TryGetProperty("started_at", out var sa) && sa.ValueKind == JsonValueKind.String
            ? DateTime.Parse(sa.GetString()!) : DateTime.UtcNow,
        CompletedAt = el.TryGetProperty("completed_at", out var cpa) && cpa.ValueKind == JsonValueKind.String
            ? DateTime.Parse(cpa.GetString()!) : null,
        Status = el.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "",
        ErrorMessage = el.TryGetProperty("error_message", out var em) ? em.GetString() : null,
        ExecutionData = el.TryGetProperty("execution_data", out var ed) ? ed.GetString() : null,
        ParentExecutionId = el.TryGetProperty("parent_execution_id", out var pe) && pe.ValueKind != JsonValueKind.Null
            ? pe.GetInt32() : null,
    };

    private static AppVersion DeserializeVersion(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        AppId = el.TryGetProperty("app_id", out var aid) ? aid.GetInt32() : 0,
        VersionNumber = el.TryGetProperty("version_number", out var vn) ? vn.GetInt32() : 0,
        WorkflowJson = el.TryGetProperty("workflow_json", out var wj) ? wj.GetString() ?? "{}" : "{}",
        ReleaseNotes = el.TryGetProperty("release_notes", out var rn) ? rn.GetString() : null,
        IsActive = el.TryGetProperty("is_active", out var ia) && ia.GetBoolean(),
        PublishedBy = el.TryGetProperty("published_by", out var pb) ? pb.GetString() : null,
        PublishedAt = el.TryGetProperty("published_at", out var pa) && pa.ValueKind == JsonValueKind.String
            ? DateTime.Parse(pa.GetString()!) : DateTime.UtcNow,
    };

    // ─── Execution model deserialization helpers ────────────────────

    private static AppStep DeserializeAppStep(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        AppId = el.TryGetProperty("app_id", out var aid) ? aid.GetInt32() : 0,
        ComponentTypeId = el.TryGetProperty("component_type_id", out var ctid) ? ctid.GetInt32() : 0,
        StepName = el.TryGetProperty("step_name", out var sn) ? sn.GetString() ?? "" : "",
        StepOrder = el.TryGetProperty("step_order", out var so) ? so.GetInt32() : 0,
        Configuration = el.TryGetProperty("configuration", out var cfg) ? cfg.GetString() ?? "{}" : "{}",
        PositionX = el.TryGetProperty("position_x", out var px) ? px.GetDouble() : 0,
        PositionY = el.TryGetProperty("position_y", out var py) ? py.GetDouble() : 0,
        ComponentInstanceId = el.TryGetProperty("component_instance_id", out var ciid) && ciid.ValueKind != JsonValueKind.Null
            ? ciid.GetInt32() : null,
        InstanceVersion = el.TryGetProperty("instance_version", out var iv) && iv.ValueKind != JsonValueKind.Null
            ? iv.GetInt32() : null,
        InvokedAppId = el.TryGetProperty("invoked_app_id", out var iai) && iai.ValueKind != JsonValueKind.Null
            ? iai.GetInt32() : null,
    };

    private static StepConnection DeserializeConnection(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        AppId = el.TryGetProperty("app_id", out var aid) ? aid.GetInt32() : 0,
        FromStepId = el.TryGetProperty("from_step_id", out var fsi) ? fsi.GetInt32() : 0,
        ToStepId = el.TryGetProperty("to_step_id", out var tsi) ? tsi.GetInt32() : 0,
        OutputMappingsJson = el.TryGetProperty("output_mappings_json", out var omj) ? omj.GetString() ?? "[]" : "[]",
        ConnectionCondition = el.TryGetProperty("connection_condition", out var cc) ? cc.GetString() : null,
        Priority = el.TryGetProperty("priority", out var p) ? p.GetInt32() : 0,
    };

    private static ComponentType DeserializeComponentType(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        Name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
        Category = el.TryGetProperty("category", out var cat) ? cat.GetString() ?? "" : "",
        DisplayName = el.TryGetProperty("display_name", out var dn) ? dn.GetString() ?? "" : "",
        Description = el.TryGetProperty("description", out var desc) ? desc.GetString() ?? "" : "",
        Icon = el.TryGetProperty("icon", out var ic) ? ic.GetString() ?? "" : "",
        ConfigSchema = el.TryGetProperty("config_schema", out var cs) ? cs.GetString() ?? "" : "",
        IsBuiltIn = el.TryGetProperty("is_built_in", out var ib) && ib.GetBoolean(),
        IsEnabled = !el.TryGetProperty("is_enabled", out var ie) || ie.GetBoolean(),
        ExecutorClass = el.TryGetProperty("executor_class", out var ec) ? ec.GetString() ?? "" : "",
    };

    private static ComponentInstance DeserializeComponentInstance(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        ComponentTypeId = el.TryGetProperty("component_type_id", out var ctid) ? ctid.GetInt32() : 0,
        Name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
        Description = el.TryGetProperty("description", out var desc) ? desc.GetString() : null,
        Configuration = el.TryGetProperty("configuration", out var cfg) ? cfg.GetString() ?? "{}" : "{}",
        Icon = el.TryGetProperty("icon", out var ic) ? ic.GetString() : null,
        Color = el.TryGetProperty("color", out var col) ? col.GetString() : null,
        Version = el.TryGetProperty("version", out var v) ? v.GetInt32() : 1,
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
