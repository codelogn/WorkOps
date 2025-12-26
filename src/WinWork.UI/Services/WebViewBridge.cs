using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using WinWork.Core.Interfaces;
using WinWork.Data;
using WinWork.Models;
using WinWork.UI.Utils;

namespace WinWork.UI.Services;

/// <summary>
/// Bridge for bidirectional communication between WPF and React workflow designer
/// </summary>
public class WebViewBridge
{
    private readonly WebView2 _webView;
    private readonly IDbContextFactory<WinWorkDbContext> _contextFactory;
    private readonly IComponentInstanceService _componentInstanceService;
    private bool _isInitialized = false;
    private readonly TaskCompletionSource<bool> _initializationComplete = new();

    public event EventHandler<WorkflowDataEventArgs>? WorkflowSaved;
    public event EventHandler<string>? WorkflowLoaded;
    public event EventHandler<WorkflowDataEventArgs>? RunDebugRequested;
    public event EventHandler? DebugStepRequested;
    public event EventHandler? DebugPauseRequested;
    public event EventHandler? DebugResumeRequested;
    public event EventHandler? DebugClearRequested;
    
    /// <summary>
    /// Task that completes when the WebView2 is fully initialized and ready
    /// </summary>
    public Task WaitForInitializationAsync() => _initializationComplete.Task;
    
    public WebViewBridge(WebView2 webView, IDbContextFactory<WinWorkDbContext> contextFactory, IComponentInstanceService componentInstanceService)
    {
        _webView = webView ?? throw new ArgumentNullException(nameof(webView));
        _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
        _componentInstanceService = componentInstanceService ?? throw new ArgumentNullException(nameof(componentInstanceService));
    }

    /// <summary>
    /// Initialize the WebView2 control and load the React app
    /// </summary>
    public async Task InitializeAsync()
    {
        try
        {
            FileLogger.Log("WebViewBridge: Starting initialization", LogLevel.Debug);
            
            await _webView.EnsureCoreWebView2Async(null);
            FileLogger.Log("WebViewBridge: CoreWebView2 initialized", LogLevel.Debug);
            
            // Clear browser cache to ensure latest React bundle loads (during development)
            try
            {
                await _webView.CoreWebView2.Profile.ClearBrowsingDataAsync();
                FileLogger.Log("WebViewBridge: Browser cache cleared", LogLevel.Debug);
            }
            catch (Exception ex)
            {
                FileLogger.Log($"WebViewBridge: Failed to clear cache: {ex.Message}", LogLevel.Warning);
            }
            
            // Disable cache for WebView2 to ensure latest bundle loads
            _webView.CoreWebView2.AddWebResourceRequestedFilter("*", Microsoft.Web.WebView2.Core.CoreWebView2WebResourceContext.All);
            _webView.CoreWebView2.WebResourceRequested += (sender, args) =>
            {
                // Add no-cache headers to force reload of resources
                if (args.Request.Uri.Contains("workflow.local"))
                {
                    FileLogger.Log($"WebResourceRequested: {args.Request.Uri}", LogLevel.Debug);
                }
            };
            
            // Set up message handler for messages from JavaScript
            _webView.CoreWebView2.WebMessageReceived += CoreWebView2_WebMessageReceived;
            
            // Set up navigation completed handler to load data after page loads
            _webView.CoreWebView2.NavigationCompleted += CoreWebView2_NavigationCompleted;
            
            // Capture console messages from WebView2 (console.log, console.error, etc.)
            _webView.CoreWebView2.Settings.AreDevToolsEnabled = true;
            FileLogger.Log("WebViewBridge: Message handlers attached", LogLevel.Debug);
            
            // Set up virtual host mapping for local files
            var distPath = GetReactAppDistPath();
            FileLogger.Log($"WebViewBridge: React app dist path: {distPath}", LogLevel.Debug);
            if (Directory.Exists(distPath))
            {
                // Map the dist folder to a virtual host
                _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "workflow.local",
                    distPath,
                    CoreWebView2HostResourceAccessKind.Allow
                );
                FileLogger.Log("WebViewBridge: Virtual host mapping configured", LogLevel.Debug);
                
                // Navigate to the virtual host with cache-busting timestamp
                string cacheBust = DateTime.UtcNow.Ticks.ToString();
                _webView.CoreWebView2.Navigate($"https://workflow.local/index.html?v={cacheBust}");
                FileLogger.Log($"WebViewBridge: Navigated to workflow.local (cache-bust: {cacheBust})", LogLevel.Information);
            }
            else
            {
                FileLogger.Log($"WebViewBridge: Dist path not found: {distPath}", LogLevel.Error);
                // Development fallback - show error
                var htmlPath = Path.Combine(distPath, "index.html");
                _webView.NavigateToString($@"
                    <html>
                        <body style='background: #1e1e1e; color: white; font-family: sans-serif; padding: 20px;'>
                            <h2>⚠️ Workflow Designer Not Built</h2>
                            <p>The React workflow designer has not been built yet.</p>
                            <p>Expected path: <code>{htmlPath}</code></p>
                            <p>Please run: <code>npm run build</code> in the workflow-designer directory.</p>
                        </body>
                    </html>
                ");
            }
            
            FileLogger.Log("WebViewBridge: Initialization completed, waiting for navigation...", LogLevel.Information);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "WebViewBridge InitializeAsync", LogLevel.Error);
            throw new InvalidOperationException($"Failed to initialize WebView2: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Handle navigation completed event to load component data
    /// </summary>
    private async void CoreWebView2_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            FileLogger.Log("WebViewBridge: Navigation completed successfully, loading component data...", LogLevel.Information);
            _isInitialized = true;
            
            // Give React a moment to initialize before sending data
            await Task.Delay(500);
            
            try
            {
                await LoadComponentTypesAsync();
                await LoadComponentInstancesAsync();
                FileLogger.Log("WebViewBridge: Component data loaded successfully", LogLevel.Information);
                
                // Signal that initialization is complete
                _initializationComplete.TrySetResult(true);
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "CoreWebView2_NavigationCompleted - Loading component data", LogLevel.Error);
                _initializationComplete.TrySetException(ex);
            }
        }
        else
        {
            FileLogger.Log($"WebViewBridge: Navigation failed with error: {e.WebErrorStatus}", LogLevel.Error);
        }
    }

    /// <summary>
    /// Load workflow data into the React designer
    /// </summary>
    public async Task LoadWorkflowAsync(WorkflowData workflow)
    {
        if (!_isInitialized)
            throw new InvalidOperationException("WebView2 bridge not initialized");

        FileLogger.Log($"LoadWorkflowAsync: Loading workflow with {workflow?.Nodes?.Length ?? 0} nodes, {workflow?.Edges?.Length ?? 0} edges", LogLevel.Debug);
        var json = JsonSerializer.Serialize(workflow);
        FileLogger.Log($"LoadWorkflowAsync: Serialized JSON (first 500 chars): {(json.Length > 500 ? json.Substring(0, 500) + "..." : json)}", LogLevel.Debug);
        var script = $"window.loadWorkflow({json});";
        
        await _webView.CoreWebView2.ExecuteScriptAsync(script);
        FileLogger.Log("LoadWorkflowAsync: Workflow loaded successfully", LogLevel.Information);
    }

    /// <summary>
    /// Get current workflow data from React designer
    /// </summary>
    public async Task<WorkflowData?> GetWorkflowAsync()
    {
        if (!_isInitialized)
            throw new InvalidOperationException("WebView2 bridge not initialized");

        var rawJson = await _webView.CoreWebView2.ExecuteScriptAsync("window.getWorkflow();");
        
        FileLogger.Log($"GetWorkflowAsync: Raw JSON from JavaScript: {rawJson}", Microsoft.Extensions.Logging.LogLevel.Debug);
        
        if (string.IsNullOrEmpty(rawJson) || rawJson == "null" || rawJson == "undefined")
            return null;
        
        // ExecuteScriptAsync returns a JSON-encoded string, meaning the result is wrapped in quotes
        // and special characters are escaped. We need to unescape it first.
        // For example: "{\"nodes\":[]}" needs to become {"nodes":[]}
        try
        {
            string json;
            
            // Check if the result is a JSON-encoded string (starts and ends with quotes)
            if (rawJson.StartsWith("\"") && rawJson.EndsWith("\""))
            {
                // It's a JSON-encoded string, decode it first
                json = JsonSerializer.Deserialize<string>(rawJson) ?? "";
                FileLogger.Log($"GetWorkflowAsync: Decoded JSON string: {json.Substring(0, Math.Min(500, json.Length))}...", Microsoft.Extensions.Logging.LogLevel.Debug);
            }
            else
            {
                // It's already a JSON object (rare but possible)
                json = rawJson;
            }
            
            if (string.IsNullOrEmpty(json) || json == "null")
                return null;
            
            var result = JsonSerializer.Deserialize<WorkflowData>(json);
            FileLogger.Log($"GetWorkflowAsync: Deserialized - Nodes={result?.Nodes?.Length ?? 0}, Edges={result?.Edges?.Length ?? 0}", Microsoft.Extensions.Logging.LogLevel.Information);
            if (result?.Edges != null && result.Edges.Length > 0)
            {
                foreach (var edge in result.Edges)
                {
                    FileLogger.Log($"GetWorkflowAsync: Edge - Id={edge.Id}, Source={edge.Source}, Target={edge.Target}", Microsoft.Extensions.Logging.LogLevel.Debug);
                }
            }
            return result;
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, $"GetWorkflowAsync - Failed to deserialize JSON: {rawJson}", Microsoft.Extensions.Logging.LogLevel.Error);
            throw;
        }
    }

    /// <summary>
    /// Add a component to the workflow designer
    /// </summary>
    public async Task AddComponentAsync(string componentType, string displayName, string category, string? configSchema = null, string? icon = null, string? description = null)
    {
        if (!_isInitialized)
            throw new InvalidOperationException("WebView2 bridge not initialized");

        // Parse configSchema from string to object for React
        object? configSchemaObj = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(configSchema) && configSchema != "{}")
            {
                configSchemaObj = JsonSerializer.Deserialize<JsonElement>(configSchema);
            }
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Failed to parse ConfigSchema: {ex.Message}", LogLevel.Warning);
        }

        var component = new
        {
            type = componentType,
            displayName = displayName,
            category = category,
            configSchema = configSchemaObj,
            icon = icon ?? "",
            description = description ?? ""
        };
        
        var json = JsonSerializer.Serialize(component);
        FileLogger.Log($"AddComponentAsync: {json}", LogLevel.Debug);
        var script = $"window.addComponent({json});";
        
        await _webView.CoreWebView2.ExecuteScriptAsync(script);
    }

    /// <summary>
    /// Clear all components from the workflow designer
    /// </summary>
    public async Task ClearWorkflowAsync()
    {
        if (!_isInitialized)
            throw new InvalidOperationException("WebView2 bridge not initialized");

        await _webView.CoreWebView2.ExecuteScriptAsync("window.clearWorkflow();");
    }

    #region Debug Execution Events
    
    /// <summary>
    /// Notify React that workflow execution has started
    /// </summary>
    public async Task SendExecutionStartAsync()
    {
        if (!_isInitialized) return;
        await _webView.CoreWebView2.ExecuteScriptAsync("window.onExecutionStart && window.onExecutionStart();");
    }

    /// <summary>
    /// Notify React that a node has started executing
    /// </summary>
    public async Task SendNodeExecutionStartAsync(string nodeId, string? nodeName = null, Dictionary<string, object?>? inputs = null)
    {
        if (!_isInitialized) return;
        var data = new
        {
            nodeId = nodeId,
            nodeName = nodeName ?? nodeId,
            inputs = inputs ?? new Dictionary<string, object?>()
        };
        var json = JsonSerializer.Serialize(data);
        await _webView.CoreWebView2.ExecuteScriptAsync($"window.onNodeExecutionStart && window.onNodeExecutionStart({json});");
    }

    /// <summary>
    /// Notify React that a node has completed execution
    /// </summary>
    public async Task SendNodeExecutionCompleteAsync(string nodeId, object? result, long executionTimeMs, string? nodeName = null)
    {
        if (!_isInitialized) return;
        var data = new
        {
            nodeId = nodeId,
            nodeName = nodeName ?? nodeId,
            outputs = result ?? new { },
            duration = executionTimeMs
        };
        var json = JsonSerializer.Serialize(data);
        await _webView.CoreWebView2.ExecuteScriptAsync(
            $"window.onNodeExecutionComplete && window.onNodeExecutionComplete({json});");
    }

    /// <summary>
    /// Notify React that a node execution failed
    /// </summary>
    public async Task SendNodeExecutionErrorAsync(string nodeId, string error, long executionTimeMs = 0, string? nodeName = null)
    {
        if (!_isInitialized) return;
        var data = new
        {
            nodeId = nodeId,
            nodeName = nodeName ?? nodeId,
            error = error,
            duration = executionTimeMs
        };
        var json = JsonSerializer.Serialize(data);
        await _webView.CoreWebView2.ExecuteScriptAsync(
            $"window.onNodeExecutionError && window.onNodeExecutionError({json});");
    }

    /// <summary>
    /// Notify React that workflow execution has completed
    /// </summary>
    public async Task SendExecutionCompleteAsync(bool success, string? error = null)
    {
        if (!_isInitialized) return;
        var errorJson = error == null ? "null" : JsonSerializer.Serialize(error);
        await _webView.CoreWebView2.ExecuteScriptAsync(
            $"window.onExecutionComplete && window.onExecutionComplete({(success ? "true" : "false")}, {errorJson});");
    }
    
    /// <summary>
    /// Notify React that execution is paused at a step
    /// </summary>
    public async Task SendExecutionPausedAsync(string nodeId, string nodeName)
    {
        if (!_isInitialized) return;
        var escapedId = JsonSerializer.Serialize(nodeId);
        var escapedName = JsonSerializer.Serialize(nodeName);
        await _webView.CoreWebView2.ExecuteScriptAsync(
            $"window.onExecutionPaused && window.onExecutionPaused({escapedId}, {escapedName});");
    }
    
    /// <summary>
    /// Notify React that execution has resumed from a pause
    /// </summary>
    public async Task SendExecutionResumedAsync()
    {
        if (!_isInitialized) return;
        await _webView.CoreWebView2.ExecuteScriptAsync(
            "window.onExecutionResumed && window.onExecutionResumed();");
    }
    
    #endregion

    /// <summary>
    /// Load component types from database and send to React
    /// </summary>
    private async Task LoadComponentTypesAsync()
    {
        try
        {
            FileLogger.Log("Loading component types from database...", LogLevel.Debug);
            
            using var context = await _contextFactory.CreateDbContextAsync();
            var types = await context.ComponentTypes
                .Where(ct => ct.IsEnabled)
                .OrderBy(ct => ct.Category)
                .ThenBy(ct => ct.Name)
                .ToListAsync();

            FileLogger.Log($"Found {types.Count} component types", LogLevel.Debug);

            var typesDto = types.Select(ct => {
                // Parse ConfigSchema from string to object for React
                object? configSchemaObj = null;
                try
                {
                    var schemaStr = ct.ConfigSchema ?? "{}";
                    if (!string.IsNullOrWhiteSpace(schemaStr))
                    {
                        configSchemaObj = JsonSerializer.Deserialize<JsonElement>(schemaStr);
                    }
                }
                catch (Exception parseEx)
                {
                    FileLogger.Log($"Failed to parse ConfigSchema for {ct.Name}: {parseEx.Message}", LogLevel.Warning);
                    configSchemaObj = new { inputs = Array.Empty<object>(), outputs = Array.Empty<object>(), settings = Array.Empty<object>() };
                }

                return new
                {
                    id = ct.Id,
                    name = ct.Name,
                    displayName = ct.DisplayName ?? ct.Name,
                    description = ct.Description ?? "",
                    category = ct.Category ?? "Other",
                    icon = ct.Icon ?? "📦",
                    color = GetCategoryColor(ct.Category ?? "Other"),
                    configSchema = configSchemaObj
                };
            }).ToList();

            var json = JsonSerializer.Serialize(typesDto);
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.loadComponentTypes({json});");
            
            FileLogger.Log($"Sent {typesDto.Count} component types to React", LogLevel.Information);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "LoadComponentTypesAsync", LogLevel.Error);
        }
    }

    /// <summary>
    /// Load component instances from database and send to React
    /// </summary>
    private async Task LoadComponentInstancesAsync()
    {
        try
        {
            FileLogger.Log("Loading component instances from database...", LogLevel.Debug);
            
            var instances = await _componentInstanceService.GetAllAsync();

            var instancesDto = instances.Select(ci => new ComponentInstanceDto
            {
                Id = ci.Id,
                ComponentTypeId = ci.ComponentTypeId,
                Name = ci.Name,
                Description = ci.Description ?? "",
                Configuration = ci.Configuration ?? "{}",
                Icon = ci.Icon ?? "",
                Color = ci.Color ?? "",
                Version = ci.Version,
                ComponentType = ci.ComponentType?.Name ?? "",
                ConfigSchema = ci.ComponentType?.ConfigSchema ?? "{}"
            }).ToList();

            var json = JsonSerializer.Serialize(instancesDto);
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.loadComponentInstances({json});");
            
            FileLogger.Log($"Sent {instancesDto.Count} component instances to React", LogLevel.Information);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "LoadComponentInstancesAsync", LogLevel.Error);
        }
    }

    private void CoreWebView2_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        var rawJson = e.WebMessageAsJson;
        try
        {
            FileLogger.Log($"Raw WebMessage received: {rawJson}", LogLevel.Debug);
            
            var message = JsonSerializer.Deserialize<BridgeMessage>(rawJson);
            
            if (message == null)
                return;

            FileLogger.Log($"Received message from React: {message.Type}", LogLevel.Debug);

            switch (message.Type)
            {
                case "workflowSaved":
                    try
                    {
                        var dataJson = message.Data is JsonElement je ? je.GetRawText() : message.Data?.ToString() ?? "{}";
                        FileLogger.Log($"WorkflowSaved data: {dataJson}", LogLevel.Debug);
                        var workflow = JsonSerializer.Deserialize<WorkflowData>(dataJson);
                        WorkflowSaved?.Invoke(this, new WorkflowDataEventArgs(workflow));
                    }
                    catch (Exception ex)
                    {
                        FileLogger.LogException(ex, $"Deserializing workflowSaved data: {message.Data}", LogLevel.Error);
                        throw;
                    }
                    break;
                    
                case "workflowLoaded":
                    WorkflowLoaded?.Invoke(this, message.Data?.ToString() ?? "");
                    break;

                case "duplicateInstance":
                    _ = HandleDuplicateInstanceAsync(message.Data);
                    break;

                case "saveAsInstance":
                    _ = HandleSaveAsInstanceAsync(message.Data);
                    break;

                case "updateInstance":
                    _ = HandleUpdateInstanceAsync(message.Data);
                    break;

                case "convertToIndependent":
                    _ = HandleConvertToIndependentAsync(message.Data);
                    break;

                case "deleteInstance":
                    _ = HandleDeleteInstanceAsync(message.Data);
                    break;

                case "runDebug":
                    try
                    {
                        var dataJson = message.Data is JsonElement je2 ? je2.GetRawText() : message.Data?.ToString() ?? "{}";
                        FileLogger.Log($"RunDebug request: {dataJson.Substring(0, Math.Min(200, dataJson.Length))}", LogLevel.Debug);
                        var workflow = JsonSerializer.Deserialize<WorkflowData>(dataJson);
                        RunDebugRequested?.Invoke(this, new WorkflowDataEventArgs(workflow));
                    }
                    catch (Exception ex)
                    {
                        FileLogger.LogException(ex, "Handling runDebug message", LogLevel.Error);
                    }
                    break;
                    
                case "debugStep":
                    FileLogger.Log("DebugStep requested from React", LogLevel.Debug);
                    DebugStepRequested?.Invoke(this, EventArgs.Empty);
                    break;
                    
                case "debugPause":
                    FileLogger.Log("DebugPause requested from React", LogLevel.Debug);
                    DebugPauseRequested?.Invoke(this, EventArgs.Empty);
                    break;
                    
                case "debugResume":
                    FileLogger.Log("DebugResume requested from React", LogLevel.Debug);
                    DebugResumeRequested?.Invoke(this, EventArgs.Empty);
                    break;
                    
                case "debugClear":
                    FileLogger.Log("DebugClear requested from React", LogLevel.Debug);
                    DebugClearRequested?.Invoke(this, EventArgs.Empty);
                    break;
                    
                case "getVersionHistory":
                    _ = HandleGetVersionHistoryAsync(message.Data);
                    break;
                    
                case "rollbackVersion":
                    _ = HandleRollbackVersionAsync(message.Data);
                    break;
                    
                case "error":
                    FileLogger.Log($"WebView React Error: {message.Data}", LogLevel.Error);
                    break;
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, $"CoreWebView2_WebMessageReceived - Raw JSON: {rawJson}", LogLevel.Error);
        }
    }

    private async Task HandleDuplicateInstanceAsync(object? data)
    {
        try
        {
            var json = data?.ToString() ?? "{}";
            var request = JsonSerializer.Deserialize<DuplicateInstanceRequest>(json);
            
            if (request == null || request.InstanceId <= 0 || string.IsNullOrEmpty(request.NewName))
                return;

            FileLogger.Log($"Duplicating instance {request.InstanceId} as '{request.NewName}'", LogLevel.Information);
            var duplicate = await _componentInstanceService.DuplicateAsync(request.InstanceId, request.NewName);
            
            // Reload instances to update UI
            await LoadComponentInstancesAsync();
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "HandleDuplicateInstanceAsync", LogLevel.Error);
        }
    }

    private async Task HandleSaveAsInstanceAsync(object? data)
    {
        try
        {
            var json = data?.ToString() ?? "{}";
            FileLogger.Log($"HandleSaveAsInstanceAsync received: {json}", LogLevel.Debug);
            
            var request = JsonSerializer.Deserialize<SaveAsInstanceRequest>(json);
            
            if (request == null)
            {
                FileLogger.Log($"Failed to deserialize SaveAsInstanceRequest from: {json}", LogLevel.Warning);
                return;
            }
            
            if (request.ComponentTypeId <= 0 || string.IsNullOrEmpty(request.Name))
            {
                FileLogger.Log($"Invalid SaveAsInstanceRequest: ComponentTypeId={request.ComponentTypeId}, Name='{request.Name}'", LogLevel.Warning);
                return;
            }

            await _componentInstanceService.CreateAsync(
                request.ComponentTypeId,
                request.Name,
                request.Description ?? "",
                request.Configuration ?? "{}",
                request.Icon ?? "",
                request.Color ?? ""
            );
            
            FileLogger.Log($"Created new instance '{request.Name}' for component type {request.ComponentTypeId}", LogLevel.Information);
            
            // Reload instances to update UI
            await LoadComponentInstancesAsync();
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "HandleSaveAsInstanceAsync", LogLevel.Error);
        }
    }

    private async Task HandleUpdateInstanceAsync(object? data)
    {
        try
        {
            var json = data?.ToString() ?? "{}";
            var request = JsonSerializer.Deserialize<UpdateInstanceRequest>(json);
            
            if (request == null || request.InstanceId <= 0)
                return;

            await _componentInstanceService.UpdateAsync(
                request.InstanceId,
                request.Name ?? "",
                request.Description ?? "",
                request.Configuration ?? "{}"
            );
            
            FileLogger.Log($"Updated instance {request.InstanceId}", LogLevel.Information);
            
            // Reload instances to update UI
            await LoadComponentInstancesAsync();
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "HandleUpdateInstanceAsync", LogLevel.Error);
        }
    }

    private async Task HandleConvertToIndependentAsync(object? data)
    {
        try
        {
            var json = data?.ToString() ?? "{}";
            var request = JsonSerializer.Deserialize<ConvertToIndependentRequest>(json);
            
            if (request == null || request.AppStepId <= 0)
                return;

            await _componentInstanceService.ConvertToIndependentAsync(request.AppStepId);
            FileLogger.Log($"Converted app step {request.AppStepId} to independent", LogLevel.Information);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "HandleConvertToIndependentAsync", LogLevel.Error);
        }
    }

    private async Task HandleDeleteInstanceAsync(object? data)
    {
        try
        {
            var json = data?.ToString() ?? "{}";
            var request = JsonSerializer.Deserialize<DeleteInstanceRequest>(json);
            
            if (request == null || request.InstanceId <= 0)
                return;

            // Check usage count
            var usageCount = await _componentInstanceService.GetUsageCountAsync(request.InstanceId);
            
            if (usageCount > 0 && !request.ConvertToIndependent)
            {
                // Send message back to React to show confirmation dialog
                var response = new { instanceId = request.InstanceId, usageCount };
                var responseJson = JsonSerializer.Serialize(response);
                await _webView.CoreWebView2.ExecuteScriptAsync($"window.onDeleteInstanceConfirmation({responseJson});");
                return;
            }

            await _componentInstanceService.DeleteAsync(request.InstanceId, request.ConvertToIndependent);
            FileLogger.Log($"Deleted instance {request.InstanceId}", LogLevel.Information);
            
            // Reload instances to update UI
            await LoadComponentInstancesAsync();
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "HandleDeleteInstanceAsync", LogLevel.Error);
        }
    }

    private async Task HandleGetVersionHistoryAsync(object? data)
    {
        try
        {
            var json = data?.ToString() ?? "{}";
            var request = JsonSerializer.Deserialize<GetVersionHistoryRequest>(json);
            
            if (request == null || request.InstanceId <= 0)
                return;

            var versions = await _componentInstanceService.GetVersionHistoryAsync(request.InstanceId);
            
            var versionDtos = versions.Select(v => new InstanceVersionDto
            {
                Id = v.Id,
                ComponentInstanceId = v.ComponentInstanceId,
                VersionNumber = v.VersionNumber,
                Configuration = v.Configuration,
                ChangeNotes = v.ChangeNotes,
                CreatedAt = v.CreatedAt
            }).ToList();
            
            var response = new { instanceId = request.InstanceId, versions = versionDtos };
            var responseJson = JsonSerializer.Serialize(response);
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onVersionHistoryLoaded({responseJson});");
            
            FileLogger.Log($"Loaded {versions.Count} versions for instance {request.InstanceId}", LogLevel.Debug);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "HandleGetVersionHistoryAsync", LogLevel.Error);
        }
    }

    private async Task HandleRollbackVersionAsync(object? data)
    {
        try
        {
            var json = data?.ToString() ?? "{}";
            var request = JsonSerializer.Deserialize<RollbackVersionRequest>(json);
            
            if (request == null || request.InstanceId <= 0 || request.VersionId <= 0)
                return;

            await _componentInstanceService.RollbackToVersionAsync(
                request.InstanceId, 
                request.VersionId, 
                request.ChangeNotes
            );
            
            FileLogger.Log($"Rolled back instance {request.InstanceId} to version {request.VersionId}", LogLevel.Information);
            
            // Reload instances to update UI
            await LoadComponentInstancesAsync();
            
            // Send success response
            var response = new { success = true, instanceId = request.InstanceId };
            var responseJson = JsonSerializer.Serialize(response);
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onRollbackComplete({responseJson});");
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "HandleRollbackVersionAsync", LogLevel.Error);
            
            // Send error response
            var response = new { success = false, error = ex.Message };
            var responseJson = JsonSerializer.Serialize(response);
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onRollbackComplete({responseJson});");
        }
    }

    private string GetReactAppPath()
    {
        // Get the directory where the executable is running
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        
        // Path to the built React app
        var htmlPath = Path.Combine(baseDir, "wwwroot", "workflow-designer", "dist", "index.html");
        
        return htmlPath;
    }

    private string GetReactAppDistPath()
    {
        // Get the directory where the executable is running
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        
        // Path to the dist folder
        var distPath = Path.Combine(baseDir, "wwwroot", "workflow-designer", "dist");
        
        return distPath;
    }

    private string GetCategoryColor(string category)
    {
        return category switch
        {
            // New Langflow-style categories
            "Input/Output" => "#3b82f6",
            "Logic & Flow" => "#f59e0b",
            "Variables" => "#ec4899",
            "Data Processing" => "#8b5cf6",
            "Web & APIs" => "#10b981",
            "Databases" => "#6366f1",
            "Files" => "#f97316",
            "Utilities" => "#6b7280",
            // Legacy categories
            "Logic" => "#f59e0b",
            "DataSource" => "#3b82f6",
            "Action" => "#10b981",
            "Input" => "#3b82f6",
            _ => "#6b7280"
        };
    }
}

// Message types for JavaScript ↔ C# communication
public class BridgeMessage
{
    [System.Text.Json.Serialization.JsonPropertyName("type")]
    public string Type { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("data")]
    public object? Data { get; set; }
}

// Workflow data structure
public class WorkflowData
{
    [System.Text.Json.Serialization.JsonPropertyName("nodes")]
    public WorkflowNode[] Nodes { get; set; } = Array.Empty<WorkflowNode>();
    
    [System.Text.Json.Serialization.JsonPropertyName("edges")]
    public WorkflowEdge[] Edges { get; set; } = Array.Empty<WorkflowEdge>();
}

public class WorkflowNode
{
    [System.Text.Json.Serialization.JsonPropertyName("id")]
    public string Id { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("type")]
    public string Type { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("position")]
    public WorkflowPosition Position { get; set; } = new();
    
    [System.Text.Json.Serialization.JsonPropertyName("data")]
    public WorkflowNodeData Data { get; set; } = new();
}

public class WorkflowPosition
{
    [System.Text.Json.Serialization.JsonPropertyName("x")]
    public double X { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("y")]
    public double Y { get; set; }
}

public class WorkflowNodeData
{
    [System.Text.Json.Serialization.JsonPropertyName("label")]
    public string Label { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("category")]
    public string Category { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("componentType")]
    public WorkflowComponentType? ComponentType { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("componentTypeName")]
    public string ComponentTypeName { get; set; } = "";  // For database lookups
    
    [System.Text.Json.Serialization.JsonPropertyName("componentTypeId")]
    public int? ComponentTypeId { get; set; }  // For saving as instance
    
    [System.Text.Json.Serialization.JsonPropertyName("icon")]
    public string Icon { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("configuration")]
    public string Configuration { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("configSchema")]
    public object? ConfigSchema { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("isSharedInstance")]
    public bool IsSharedInstance { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("instanceColor")]
    public string? InstanceColor { get; set; }
}

public class WorkflowComponentType
{
    [System.Text.Json.Serialization.JsonPropertyName("category")]
    public string Category { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("description")]
    public string Description { get; set; } = "";
}

public class WorkflowEdge
{
    [System.Text.Json.Serialization.JsonPropertyName("id")]
    public string Id { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("source")]
    public string Source { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("target")]
    public string Target { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("type")]
    public string Type { get; set; } = "default";
    
    [System.Text.Json.Serialization.JsonPropertyName("sourceHandle")]
    public string? SourceHandle { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("targetHandle")]
    public string? TargetHandle { get; set; }
}

public class WorkflowDataEventArgs : EventArgs
{
    public WorkflowData? Workflow { get; }
    
    public WorkflowDataEventArgs(WorkflowData? workflow)
    {
        Workflow = workflow;
    }
}

// DTOs for serialization to React
public class ComponentTypeDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Color { get; set; } = "";
    public string ConfigSchema { get; set; } = "";
}

public class ComponentInstanceDto
{
    public int Id { get; set; }
    public int ComponentTypeId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Configuration { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Color { get; set; } = "";
    public int Version { get; set; }
    public string ComponentType { get; set; } = "";
    public string ConfigSchema { get; set; } = "";
}

// Request DTOs from React
public class DuplicateInstanceRequest
{
    [System.Text.Json.Serialization.JsonPropertyName("instanceId")]
    public int InstanceId { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("newName")]
    public string NewName { get; set; } = "";
}

public class SaveAsInstanceRequest
{
    [System.Text.Json.Serialization.JsonPropertyName("componentTypeId")]
    public int ComponentTypeId { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("name")]
    public string Name { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("description")]
    public string Description { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("configuration")]
    public string Configuration { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("icon")]
    public string Icon { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("color")]
    public string Color { get; set; } = "";
}

public class UpdateInstanceRequest
{
    [System.Text.Json.Serialization.JsonPropertyName("instanceId")]
    public int InstanceId { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("name")]
    public string Name { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("description")]
    public string Description { get; set; } = "";
    
    [System.Text.Json.Serialization.JsonPropertyName("configuration")]
    public string Configuration { get; set; } = "";
}

public class ConvertToIndependentRequest
{
    [System.Text.Json.Serialization.JsonPropertyName("appStepId")]
    public int AppStepId { get; set; }
}

public class DeleteInstanceRequest
{
    [System.Text.Json.Serialization.JsonPropertyName("instanceId")]
    public int InstanceId { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("convertToIndependent")]
    public bool ConvertToIndependent { get; set; }
}

public class GetVersionHistoryRequest
{
    [System.Text.Json.Serialization.JsonPropertyName("instanceId")]
    public int InstanceId { get; set; }
}

public class RollbackVersionRequest
{
    [System.Text.Json.Serialization.JsonPropertyName("instanceId")]
    public int InstanceId { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("versionId")]
    public int VersionId { get; set; }
    
    [System.Text.Json.Serialization.JsonPropertyName("changeNotes")]
    public string? ChangeNotes { get; set; }
}

public class InstanceVersionDto
{
    public int Id { get; set; }
    public int ComponentInstanceId { get; set; }
    public int VersionNumber { get; set; }
    public string Configuration { get; set; } = "";
    public string? ChangeNotes { get; set; }
    public DateTime CreatedAt { get; set; }
}
