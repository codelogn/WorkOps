using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.EntityFrameworkCore;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.Models;
using WinWork.UI.Services;
using WinWork.UI.Utils;
using WinWork.UI;

namespace WinWork.UI.Views.Apps;

public partial class AppDesignerWindow : Window
{
    private readonly IAppService _appService;
    private readonly IComponentTypeService _componentTypeService;
    private readonly IComponentInstanceService _componentInstanceService;
    private readonly IAppStepService _appStepService;
    private readonly IDbContextFactory<WinWorkDbContext> _contextFactory;
    private readonly int _appId;
    private WebViewBridge? _bridge;
    
    // Debug execution state
    private IWorkflowExecutor? _workflowExecutor;
    private readonly ManualResetEventSlim _debugStepGate = new ManualResetEventSlim(false);
    private bool _isDebugPaused = false;
    private bool _isPauseBeforeStepEnabled = false;
    private CancellationTokenSource? _executionCancellation;
    
    private ObservableCollection<ComponentType> _availableComponents = new();
    private ObservableCollection<AppStepViewModel> _steps = new();
    private ObservableCollection<StepConnection> _connections = new();
    
    private Point _dragStartPoint;
    private bool _isDragging = false;
    private Border? _draggedElement = null;
    
    // Connection creation mode
    private bool _isCreatingConnection = false;
    private AppStepViewModel? _connectionSourceStep = null;

    public AppDesignerWindow(
        IAppService appService, 
        IComponentTypeService componentTypeService,
        IComponentInstanceService componentInstanceService,
        IAppStepService appStepService,
        IDbContextFactory<WinWorkDbContext> contextFactory,
        IWorkflowExecutor workflowExecutor,
        int appId, 
        string appName)
    {
        InitializeComponent();

        // Match main window styling (background/opacity from settings)
        var mainWindow = Application.Current.MainWindow as MainWindow;
        var settingsService = mainWindow?.ViewModel?.SettingsService;
        WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        WindowStylingHelper.ApplyModernChrome(this);
        
        _appService = appService;
        _componentTypeService = componentTypeService;
        _componentInstanceService = componentInstanceService;
        _appStepService = appStepService;
        _contextFactory = contextFactory;
        _workflowExecutor = workflowExecutor;
        _appId = appId;
        
        AppNameText.Text = appName;
        
        Loaded += AppDesignerWindow_Loaded;
        StateChanged += AppDesignerWindow_StateChanged;
        
        // Sync initial state if starting maximized
        SyncWindowStateUI();
    }
    
    private void SyncWindowStateUI()
    {
        if (WindowState == WindowState.Maximized)
        {
            MaximizeButton.Content = "🗗";
            MainBorder.CornerRadius = new CornerRadius(0);
        }
        else
        {
            MaximizeButton.Content = "🗖";
            MainBorder.CornerRadius = new CornerRadius(12);
        }
    }
    
    private void AppDesignerWindow_StateChanged(object? sender, EventArgs e)
    {
        SyncWindowStateUI();
    }

    private async void AppDesignerWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Initialize WebView2 bridge
        await InitializeWebViewAsync();
        
        // Wait for WebView2 to fully initialize and load component data
        if (_bridge != null)
        {
            try
            {
                await _bridge.WaitForInitializationAsync();
                FileLogger.Log("AppDesignerWindow: WebView2 initialization complete", Microsoft.Extensions.Logging.LogLevel.Information);
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "AppDesignerWindow: Waiting for initialization", Microsoft.Extensions.Logging.LogLevel.Error);
                MessageBox.Show($"Failed to initialize workflow designer:\n{ex.Message}", 
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }
        
        // Load components and existing workflow
        await LoadComponentsAsync();
        await LoadWorkflowAsync();
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            _bridge = new WebViewBridge(WorkflowDesignerWebView, _contextFactory, _componentInstanceService);
            _bridge.WorkflowSaved += Bridge_WorkflowSaved;
            _bridge.RunDebugRequested += Bridge_RunDebugRequested;
            _bridge.DebugStepRequested += Bridge_DebugStepRequested;
            _bridge.DebugPauseRequested += Bridge_DebugPauseRequested;
            _bridge.DebugResumeRequested += Bridge_DebugResumeRequested;
            _bridge.DebugClearRequested += Bridge_DebugClearRequested;
            
            await _bridge.InitializeAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to initialize workflow designer:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Bridge_WorkflowSaved(object? sender, WorkflowDataEventArgs e)
    {
        try
        {
            // Save workflow to database
            await SaveWorkflowToDatabase(e.Workflow);
            
            MessageBox.Show("Workflow saved successfully!", 
                "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to save workflow:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Bridge_RunDebugRequested(object? sender, WorkflowDataEventArgs e)
    {
        try
        {
            FileLogger.Log("Bridge_RunDebugRequested: Starting debug execution", Microsoft.Extensions.Logging.LogLevel.Information);
            
            if (_bridge == null || _workflowExecutor == null) return;
            
            // Cancel any existing execution
            _executionCancellation?.Cancel();
            _executionCancellation = new CancellationTokenSource();
            
            // Set up debug options
            var debugOptions = new DebugExecutionOptions
            {
                PauseBeforeStep = _isPauseBeforeStepEnabled,
                StepGate = _debugStepGate
            };
            _workflowExecutor.SetDebugOptions(debugOptions);
            
            // Subscribe to debug pause events
            _workflowExecutor.DebugPaused += WorkflowExecutor_DebugPaused;
            
            // Subscribe to step execution events for React UI updates
            _workflowExecutor.StepStarted += WorkflowExecutor_StepStarted;
            _workflowExecutor.StepCompleted += WorkflowExecutor_StepCompleted;
            _workflowExecutor.StepFailed += WorkflowExecutor_StepFailed;
            
            // Notify React that execution has started
            await _bridge.SendExecutionStartAsync();
            
            // Convert workflow data to App model for execution
            var app = await ConvertWorkflowToApp(e.Workflow);
            
            if (app == null || !app.Steps.Any())
            {
                await _bridge.SendExecutionCompleteAsync(false, "No steps to execute");
                return;
            }
            
            // Execute the workflow
            var result = await _workflowExecutor.ExecuteAsync(app, null, _executionCancellation.Token);
            
            // Notify completion
            await _bridge.SendExecutionCompleteAsync(result.Success, result.ErrorMessage);
            FileLogger.Log($"Bridge_RunDebugRequested: Execution completed. Success={result.Success}", Microsoft.Extensions.Logging.LogLevel.Information);
        }
        catch (OperationCanceledException)
        {
            FileLogger.Log("Bridge_RunDebugRequested: Execution was cancelled", Microsoft.Extensions.Logging.LogLevel.Information);
            if (_bridge != null)
            {
                await _bridge.SendExecutionCompleteAsync(false, "Execution cancelled");
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Bridge_RunDebugRequested", Microsoft.Extensions.Logging.LogLevel.Error);
            if (_bridge != null)
            {
                await _bridge.SendExecutionCompleteAsync(false, ex.Message);
            }
        }
        finally
        {
            // Unsubscribe from events
            if (_workflowExecutor != null)
            {
                _workflowExecutor.DebugPaused -= WorkflowExecutor_DebugPaused;
                _workflowExecutor.StepStarted -= WorkflowExecutor_StepStarted;
                _workflowExecutor.StepCompleted -= WorkflowExecutor_StepCompleted;
                _workflowExecutor.StepFailed -= WorkflowExecutor_StepFailed;
            }
        }
    }
    
    private async void WorkflowExecutor_DebugPaused(object? sender, DebugPauseEventArgs e)
    {
        try
        {
            _isDebugPaused = true;
            
            // Find the node ID from step ID
            var nodeId = e.StepId.ToString();
            
            if (_bridge != null)
            {
                await _bridge.SendExecutionPausedAsync(nodeId, e.StepName);
            }
            
            FileLogger.Log($"WorkflowExecutor paused at step: {e.StepName} (ID: {e.StepId})", Microsoft.Extensions.Logging.LogLevel.Debug);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "WorkflowExecutor_DebugPaused", Microsoft.Extensions.Logging.LogLevel.Error);
        }
    }
    
    private async void WorkflowExecutor_StepStarted(object? sender, StepExecutionEventArgs e)
    {
        try
        {
            var nodeId = e.StepId.ToString();
            if (_bridge != null)
            {
                await _bridge.SendNodeExecutionStartAsync(nodeId, e.StepName, e.Inputs);
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "WorkflowExecutor_StepStarted", Microsoft.Extensions.Logging.LogLevel.Error);
        }
    }
    
    private async void WorkflowExecutor_StepCompleted(object? sender, StepExecutionEventArgs e)
    {
        try
        {
            var nodeId = e.StepId.ToString();
            if (_bridge != null)
            {
                await _bridge.SendNodeExecutionCompleteAsync(nodeId, e.Outputs, (long)e.Duration.TotalMilliseconds, e.StepName);
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "WorkflowExecutor_StepCompleted", Microsoft.Extensions.Logging.LogLevel.Error);
        }
    }
    
    private async void WorkflowExecutor_StepFailed(object? sender, StepExecutionEventArgs e)
    {
        try
        {
            var nodeId = e.StepId.ToString();
            if (_bridge != null)
            {
                await _bridge.SendNodeExecutionErrorAsync(nodeId, e.ErrorMessage ?? "Unknown error", (long)e.Duration.TotalMilliseconds, e.StepName);
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "WorkflowExecutor_StepFailed", Microsoft.Extensions.Logging.LogLevel.Error);
        }
    }

    private async Task<object?> ExecuteNodeAsync(WorkflowNode node)
    {
        // Get component type name from the data label (which is the component name)
        var componentTypeName = node.Data?.ComponentTypeName ?? node.Data?.Label ?? "unknown";
        var configuration = node.Data?.Configuration;
        
        // Find the component implementation
        var component = await _componentTypeService.GetComponentByNameAsync(componentTypeName);
        
        if (component == null)
        {
            return new { status = "skipped", message = $"Component type '{componentTypeName}' not found" };
        }
        
        // For now, return simulated results based on component type
        // TODO: Actually execute the component using IAppComponent implementations
        return componentTypeName switch
        {
            "http_request" or "HttpRequest" => new { 
                status = "success", 
                statusCode = 200, 
                body = new { message = "Simulated HTTP response" },
                headers = new { contentType = "application/json" }
            },
            "display_modal" or "DisplayModal" => new { 
                status = "success", 
                displayed = true, 
                title = "Modal displayed"
            },
            "condition" or "Condition" => new { 
                status = "success", 
                evaluated = true, 
                result = true 
            },
            "text_input" or "TextInput" => new { 
                status = "success", 
                output = "Sample text input" 
            },
            "number_input" or "NumberInput" => new { 
                status = "success", 
                output = 42 
            },
            "json_parse" or "JsonParse" => new { 
                status = "success", 
                parsed = new { key = "value" } 
            },
            "variable_get" or "VariableGet" => new { 
                status = "success", 
                value = "variable_value" 
            },
            "loop" or "Loop" => new { 
                status = "success", 
                iterations = 3 
            },
            _ => new { 
                status = "success", 
                componentType = componentTypeName 
            }
        };
    }

    private async Task LoadComponentsAsync()
    {
        try
        {
            FileLogger.Log("LoadComponentsAsync: Loading available component types", Microsoft.Extensions.Logging.LogLevel.Debug);
            var components = await _componentTypeService.GetAllComponentTypesAsync();
            var componentsList = components.ToList();
            FileLogger.Log($"LoadComponentsAsync: Retrieved {componentsList.Count} component types", Microsoft.Extensions.Logging.LogLevel.Debug);
            
            _availableComponents.Clear();
            
            foreach (var component in componentsList)
            {
                _availableComponents.Add(component);
                FileLogger.Log($"LoadComponentsAsync: Added component '{component.Name}' ({component.Category})", Microsoft.Extensions.Logging.LogLevel.Debug);
            }
            
            FileLogger.Log($"LoadComponentsAsync: Loaded {_availableComponents.Count} components into palette", Microsoft.Extensions.Logging.LogLevel.Information);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "LoadComponentsAsync", Microsoft.Extensions.Logging.LogLevel.Error);
            MessageBox.Show($"Failed to load components:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task LoadWorkflowAsync()
    {
        try
        {
            FileLogger.Log($"LoadWorkflowAsync: Loading workflow for AppId={_appId}", Microsoft.Extensions.Logging.LogLevel.Debug);
            var steps = await _appStepService.GetAppStepsAsync(_appId);
            var stepsList = steps.ToList();
            FileLogger.Log($"LoadWorkflowAsync: Retrieved {stepsList.Count} steps from database", Microsoft.Extensions.Logging.LogLevel.Debug);
            
            if (stepsList.Any() && _bridge != null)
            {
                FileLogger.Log($"LoadWorkflowAsync: Converting {stepsList.Count} steps to workflow format", Microsoft.Extensions.Logging.LogLevel.Debug);
                // Convert database steps to workflow format
                var workflow = await ConvertStepsToWorkflow(stepsList);
                FileLogger.Log($"LoadWorkflowAsync: Converted to workflow with {workflow.Nodes.Length} nodes", Microsoft.Extensions.Logging.LogLevel.Debug);
                await _bridge.LoadWorkflowAsync(workflow);
                FileLogger.Log("LoadWorkflowAsync: Workflow loaded to bridge successfully", Microsoft.Extensions.Logging.LogLevel.Information);
            }
            else if (!stepsList.Any())
            {
                FileLogger.Log("LoadWorkflowAsync: No steps found for app, starting with empty workflow", Microsoft.Extensions.Logging.LogLevel.Information);
            }
            else
            {
                FileLogger.Log("LoadWorkflowAsync: Bridge not initialized, cannot load workflow", Microsoft.Extensions.Logging.LogLevel.Warning);
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "LoadWorkflowAsync", Microsoft.Extensions.Logging.LogLevel.Error);
            MessageBox.Show($"Failed to load workflow:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task<WorkflowData> ConvertStepsToWorkflow(System.Collections.Generic.IEnumerable<AppStep> steps)
    {
        var nodes = new System.Collections.Generic.List<WorkflowNode>();
        
        foreach (var step in steps)
        {
            var componentType = await _componentTypeService.GetComponentTypeAsync(step.ComponentTypeId);
            
            if (componentType == null)
            {
                FileLogger.Log($"ConvertStepsToWorkflow: WARNING - ComponentType with ID {step.ComponentTypeId} not found for step {step.Id} ({step.StepName}). Skipping.", Microsoft.Extensions.Logging.LogLevel.Warning);
                continue;
            }
            
            // Parse ConfigSchema from database
            object? configSchema = null;
            if (!string.IsNullOrEmpty(componentType.ConfigSchema) && componentType.ConfigSchema != "{}")
            {
                try
                {
                    configSchema = System.Text.Json.JsonSerializer.Deserialize<object>(componentType.ConfigSchema);
                }
                catch (Exception ex)
                {
                    FileLogger.Log($"ConvertStepsToWorkflow: Failed to parse ConfigSchema for {componentType.Name}: {ex.Message}", Microsoft.Extensions.Logging.LogLevel.Warning);
                    configSchema = null;
                }
            }
            
            nodes.Add(new WorkflowNode
            {
                Id = step.Id.ToString(),
                Type = "componentNode",
                Position = new WorkflowPosition { X = step.PositionX, Y = step.PositionY },
                Data = new WorkflowNodeData
                {
                    Label = string.IsNullOrEmpty(step.StepName) ? componentType.DisplayName : step.StepName,
                    Category = componentType.Category,
                    ComponentTypeName = componentType.Name,
                    ComponentTypeId = componentType.Id,  // Add ID for saving as instance
                    Icon = componentType.Icon ?? "📦",
                    Configuration = step.Configuration ?? "{}",
                    ConfigSchema = configSchema,
                    ComponentType = new WorkflowComponentType
                    {
                        Category = componentType.Category,
                        Description = componentType.Description ?? ""
                    }
                }
            });
        }
        
        // Load connections from database and convert to edges
        var connections = await _appStepService.GetAppConnectionsAsync(_appId);
        var edges = connections.Select(conn => new WorkflowEdge
        {
            Id = $"e{conn.FromStepId}-{conn.ToStepId}-{conn.Id}",
            Source = conn.FromStepId.ToString(),
            Target = conn.ToStepId.ToString(),
            Type = "default",
            // Only set handles if they're not default values - ReactFlow uses null for default connections
            SourceHandle = (conn.FromOutput == "output" ? null : conn.FromOutput),
            TargetHandle = (conn.ToInput == "input" ? null : conn.ToInput)
        }).ToArray();
        
        FileLogger.Log($"ConvertStepsToWorkflow: Loaded {edges.Length} edges from database", Microsoft.Extensions.Logging.LogLevel.Debug);
        
        return new WorkflowData
        {
            Nodes = nodes.ToArray(),
            Edges = edges
        };
    }
    
    private async Task<Models.App?> ConvertWorkflowToApp(WorkflowData workflow)
    {
        try
        {
            // Load the app from database with full navigation properties
            using var context = await _contextFactory.CreateDbContextAsync();
            var app = await context.Apps
                .Include(a => a.Steps)
                    .ThenInclude(s => s.ComponentType)
                .Include(a => a.Steps)
                    .ThenInclude(s => s.ComponentInstance)
                .Include(a => a.Steps)
                    .ThenInclude(s => s.OutgoingConnections)
                .Include(a => a.Steps)
                    .ThenInclude(s => s.IncomingConnections)
                .FirstOrDefaultAsync(a => a.Id == _appId);
            
            if (app == null)
            {
                FileLogger.Log($"ConvertWorkflowToApp: App {_appId} not found", Microsoft.Extensions.Logging.LogLevel.Error);
                return null;
            }
            
            FileLogger.Log($"ConvertWorkflowToApp: Loaded app {app.Name} with {app.Steps.Count} steps", Microsoft.Extensions.Logging.LogLevel.Debug);
            
            return app;
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "ConvertWorkflowToApp", Microsoft.Extensions.Logging.LogLevel.Error);
            return null;
        }
    }

    private async Task SaveWorkflowToDatabase(WorkflowData? workflow)
    {
        FileLogger.Log($"SaveWorkflowToDatabase: ENTER - workflow is null? {workflow == null}", Microsoft.Extensions.Logging.LogLevel.Information);
        
        // Create a scoped context for the transaction
        using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();
        
        try
        {
            if (workflow == null)
            {
                FileLogger.Log("SaveWorkflowToDatabase: Workflow is null, returning early", Microsoft.Extensions.Logging.LogLevel.Warning);
                return;
            }

            FileLogger.Log($"SaveWorkflowToDatabase: Workflow has {workflow.Nodes.Length} nodes, {workflow.Edges?.Length ?? 0} edges", Microsoft.Extensions.Logging.LogLevel.Information);
            FileLogger.Log("SaveWorkflowToDatabase: Starting database transaction", Microsoft.Extensions.Logging.LogLevel.Information);

            // Get existing steps
            FileLogger.Log($"SaveWorkflowToDatabase: Loading existing steps for AppId={_appId}", Microsoft.Extensions.Logging.LogLevel.Debug);
            var existingSteps = await _appStepService.GetAppStepsAsync(_appId);
            FileLogger.Log($"SaveWorkflowToDatabase: Found {existingSteps.Count()} existing steps", Microsoft.Extensions.Logging.LogLevel.Debug);
            var existingStepsDict = existingSteps.ToDictionary(s => s.Id.ToString());
            var processedStepIds = new System.Collections.Generic.HashSet<string>();
            
            // Map old node IDs to new step IDs (for newly created nodes)
            var nodeIdToStepId = new System.Collections.Generic.Dictionary<string, int>();
            var newStepsMapping = new System.Collections.Generic.Dictionary<string, AppStep>();

            // Save or update nodes
            FileLogger.Log($"SaveWorkflowToDatabase: Processing {workflow.Nodes.Length} nodes", Microsoft.Extensions.Logging.LogLevel.Information);
            int nodeIndex = 0;
            foreach (var node in workflow.Nodes)
            {
                nodeIndex++;
                try
                {
                    FileLogger.Log($"SaveWorkflowToDatabase: [{nodeIndex}/{workflow.Nodes.Length}] Processing node Id={node.Id}, ComponentTypeName={node.Data.ComponentTypeName}, Label={node.Data.Label}", Microsoft.Extensions.Logging.LogLevel.Information);
                    
                    // Validate ComponentTypeName
                    if (string.IsNullOrWhiteSpace(node.Data.ComponentTypeName))
                    {
                        FileLogger.Log($"SaveWorkflowToDatabase: ERROR - Node {node.Id} has null or empty ComponentTypeName", Microsoft.Extensions.Logging.LogLevel.Error);
                        throw new InvalidOperationException($"Node {node.Id} ({node.Data.Label}) is missing component type name");
                    }
                    
                    var componentType = _availableComponents
                        .FirstOrDefault(c => c.Name == node.Data.ComponentTypeName);
                        
                    if (componentType == null)
                    {
                        FileLogger.Log($"SaveWorkflowToDatabase: ERROR - ComponentType not found for '{node.Data.ComponentTypeName}'. Available: {string.Join(", ", _availableComponents.Select(c => c.Name))}", Microsoft.Extensions.Logging.LogLevel.Error);
                        throw new InvalidOperationException($"Component type '{node.Data.ComponentTypeName}' not found for node {node.Id} ({node.Data.Label})");
                    }

                    FileLogger.Log($"SaveWorkflowToDatabase: Found ComponentType Id={componentType.Id}, Name={componentType.Name}", Microsoft.Extensions.Logging.LogLevel.Debug);

                    // Check if this is an existing step or a new one
                    if (int.TryParse(node.Id, out int existingStepId) && existingStepsDict.ContainsKey(node.Id))
                    {
                        // Update existing step using the same context that has the transaction
                        var existingStep = await context.Set<AppStep>().FindAsync(existingStepId);
                        if (existingStep != null)
                        {
                            FileLogger.Log($"SaveWorkflowToDatabase: Updating existing step StepId={existingStep.Id}, OldName='{existingStep.StepName}', NewName='{node.Data.Label}'", Microsoft.Extensions.Logging.LogLevel.Information);
                            
                            existingStep.StepName = node.Data.Label;
                            existingStep.PositionX = node.Position.X;
                            existingStep.PositionY = node.Position.Y;
                            existingStep.Configuration = node.Data.Configuration ?? "{}";
                            
                            // Mark as modified - will be saved later
                            context.Entry(existingStep).State = EntityState.Modified;
                            
                            processedStepIds.Add(node.Id);
                            nodeIdToStepId[node.Id] = existingStep.Id;
                        }
                    }
                    else
                    {
                        // Create new step using the same context that has the transaction
                        var appStep = new AppStep
                        {
                            AppId = _appId,
                            ComponentTypeId = componentType.Id,
                            StepName = node.Data.Label,
                            PositionX = node.Position.X,
                            PositionY = node.Position.Y,
                            Configuration = node.Data.Configuration ?? "{}"
                        };

                        FileLogger.Log($"SaveWorkflowToDatabase: Creating new step Name='{appStep.StepName}', ComponentType={componentType.Name}, Position=({appStep.PositionX},{appStep.PositionY})", Microsoft.Extensions.Logging.LogLevel.Information);
                        context.Set<AppStep>().Add(appStep);
                        
                        // Keep track of new steps to map IDs after SaveChanges
                        newStepsMapping[node.Id] = appStep;
                    }
                }
                catch (Exception nodeEx)
                {
                    FileLogger.LogException(nodeEx, $"SaveWorkflowToDatabase: EXCEPTION while processing node [{nodeIndex}] Id={node.Id}", Microsoft.Extensions.Logging.LogLevel.Error);
                    throw new InvalidOperationException($"Failed to save node {node.Id} ({node.Data.Label}): {nodeEx.Message}", nodeEx);
                }
            }

            // Save all step changes at once
            FileLogger.Log($"SaveWorkflowToDatabase: Saving all step changes to database", Microsoft.Extensions.Logging.LogLevel.Information);
            await context.SaveChangesAsync();
            FileLogger.Log($"SaveWorkflowToDatabase: Successfully saved all step changes", Microsoft.Extensions.Logging.LogLevel.Information);
            
            // Update nodeIdToStepId for newly created steps (they now have IDs assigned by database)
            foreach (var kvp in newStepsMapping)
            {
                var nodeId = kvp.Key;
                var appStep = kvp.Value;
                nodeIdToStepId[nodeId] = appStep.Id;
                FileLogger.Log($"SaveWorkflowToDatabase: Mapped new node '{nodeId}' to StepId={appStep.Id}", Microsoft.Extensions.Logging.LogLevel.Debug);
            }

            // Delete steps that are no longer in the workflow
            FileLogger.Log($"SaveWorkflowToDatabase: Checking for steps to delete", Microsoft.Extensions.Logging.LogLevel.Debug);
            foreach (var existingStep in existingStepsDict.Values)
            {
                if (!processedStepIds.Contains(existingStep.Id.ToString()))
                {
                    FileLogger.Log($"SaveWorkflowToDatabase: Deleting step StepId={existingStep.Id} Name='{existingStep.StepName}' (no longer in workflow)", Microsoft.Extensions.Logging.LogLevel.Information);
                    try
                    {
                        // Delete using the same context that has the transaction (avoid SQLite lock)
                        var stepToDelete = await context.Set<AppStep>().FindAsync(existingStep.Id);
                        if (stepToDelete != null)
                        {
                            context.Set<AppStep>().Remove(stepToDelete);
                            FileLogger.Log($"SaveWorkflowToDatabase: Marked StepId={existingStep.Id} for deletion", Microsoft.Extensions.Logging.LogLevel.Debug);
                        }
                    }
                    catch (Exception deleteEx)
                    {
                        FileLogger.LogException(deleteEx, $"SaveWorkflowToDatabase: EXCEPTION while marking step {existingStep.Id} for deletion", Microsoft.Extensions.Logging.LogLevel.Error);
                        throw;
                    }
                }
            }
            
            // Save edges/connections
            FileLogger.Log($"SaveWorkflowToDatabase: About to save edges. workflow.Edges is {(workflow.Edges == null ? "NULL" : $"array with {workflow.Edges.Length} items")}", Microsoft.Extensions.Logging.LogLevel.Information);
            if (workflow.Edges != null && workflow.Edges.Length > 0)
            {
                foreach (var edge in workflow.Edges)
                {
                    FileLogger.Log($"SaveWorkflowToDatabase: Edge Id={edge.Id}, Source={edge.Source}, Target={edge.Target}", Microsoft.Extensions.Logging.LogLevel.Information);
                }
            }
            await SaveEdgesToDatabase(context, workflow.Edges, nodeIdToStepId);
            
            // Save all changes (steps, connections, deletions) in one operation
            FileLogger.Log($"SaveWorkflowToDatabase: Saving all changes before commit", Microsoft.Extensions.Logging.LogLevel.Information);
            await context.SaveChangesAsync();
            FileLogger.Log($"SaveWorkflowToDatabase: All changes saved successfully", Microsoft.Extensions.Logging.LogLevel.Information);
            
            // Commit the transaction
            await transaction.CommitAsync();
            FileLogger.Log("SaveWorkflowToDatabase: Transaction committed successfully", Microsoft.Extensions.Logging.LogLevel.Information);
            
            FileLogger.Log("SaveWorkflowToDatabase: EXIT - Successfully saved workflow", Microsoft.Extensions.Logging.LogLevel.Information);
            
            MessageBox.Show("Workflow saved successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            // Rollback transaction on error
            await transaction.RollbackAsync();
            FileLogger.Log("SaveWorkflowToDatabase: Transaction rolled back due to error", Microsoft.Extensions.Logging.LogLevel.Error);
            FileLogger.LogException(ex, "SaveWorkflowToDatabase", Microsoft.Extensions.Logging.LogLevel.Error);
            
            MessageBox.Show($"Failed to save workflow:\n{ex.Message}", "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
            throw;
        }
    }

    private async Task SaveEdgesToDatabase(WinWorkDbContext context, WorkflowEdge[]? edges, System.Collections.Generic.Dictionary<string, int> nodeIdToStepId)
    {
        if (edges == null)
        {
            FileLogger.Log("SaveEdgesToDatabase: No edges to save (edges is null)", Microsoft.Extensions.Logging.LogLevel.Warning);
            return;
        }
        
        if (edges.Length == 0)
        {
            FileLogger.Log("SaveEdgesToDatabase: No edges to save (edges array is empty)", Microsoft.Extensions.Logging.LogLevel.Warning);
            return;
        }
        
        FileLogger.Log($"SaveEdgesToDatabase: Saving {edges.Length} edges", Microsoft.Extensions.Logging.LogLevel.Information);
        
        // Log nodeIdToStepId dictionary for debugging
        FileLogger.Log($"SaveEdgesToDatabase: nodeIdToStepId has {nodeIdToStepId.Count} entries:", Microsoft.Extensions.Logging.LogLevel.Debug);
        foreach (var kvp in nodeIdToStepId)
        {
            FileLogger.Log($"SaveEdgesToDatabase:   '{kvp.Key}' -> {kvp.Value}", Microsoft.Extensions.Logging.LogLevel.Debug);
        }
        
        // Get existing connections using the same context that has the transaction
        var existingConnections = await context.Set<StepConnection>()
            .Where(c => c.AppId == _appId)
            .ToListAsync();
        var existingConnectionsDict = existingConnections.ToDictionary(c => c.Id);
        var processedConnectionIds = new System.Collections.Generic.HashSet<int>();
        
        FileLogger.Log($"SaveEdgesToDatabase: Found {existingConnections.Count} existing connections in database", Microsoft.Extensions.Logging.LogLevel.Debug);
        
        foreach (var edge in edges)
        {
            FileLogger.Log($"SaveEdgesToDatabase: Processing edge Id={edge.Id}, Source={edge.Source}, Target={edge.Target}", Microsoft.Extensions.Logging.LogLevel.Debug);
            
            // Resolve source and target step IDs
            int fromStepId, toStepId;
            
            if (!nodeIdToStepId.TryGetValue(edge.Source, out fromStepId))
            {
                FileLogger.Log($"SaveEdgesToDatabase: Source '{edge.Source}' not in nodeIdToStepId, trying int.TryParse", Microsoft.Extensions.Logging.LogLevel.Debug);
                if (!int.TryParse(edge.Source, out fromStepId))
                {
                    FileLogger.Log($"SaveEdgesToDatabase: Could not resolve source node ID {edge.Source} - SKIPPING EDGE", Microsoft.Extensions.Logging.LogLevel.Warning);
                    continue;
                }
            }
            else
            {
                FileLogger.Log($"SaveEdgesToDatabase: Resolved source '{edge.Source}' to StepId={fromStepId}", Microsoft.Extensions.Logging.LogLevel.Debug);
            }
            
            if (!nodeIdToStepId.TryGetValue(edge.Target, out toStepId))
            {
                FileLogger.Log($"SaveEdgesToDatabase: Target '{edge.Target}' not in nodeIdToStepId, trying int.TryParse", Microsoft.Extensions.Logging.LogLevel.Debug);
                if (!int.TryParse(edge.Target, out toStepId))
                {
                    FileLogger.Log($"SaveEdgesToDatabase: Could not resolve target node ID {edge.Target} - SKIPPING EDGE", Microsoft.Extensions.Logging.LogLevel.Warning);
                    continue;
                }
            }
            else
            {
                FileLogger.Log($"SaveEdgesToDatabase: Resolved target '{edge.Target}' to StepId={toStepId}", Microsoft.Extensions.Logging.LogLevel.Debug);
            }
            
            FileLogger.Log($"SaveEdgesToDatabase: Creating connection from StepId={fromStepId} to StepId={toStepId}", Microsoft.Extensions.Logging.LogLevel.Debug);
            
            // Check if this connection already exists (by step IDs only, not by handle names)
            var existingConnection = existingConnections.FirstOrDefault(c => 
                c.FromStepId == fromStepId && 
                c.ToStepId == toStepId);
                
            if (existingConnection != null)
            {
                processedConnectionIds.Add(existingConnection.Id);
                FileLogger.Log($"SaveEdgesToDatabase: Connection {existingConnection.Id} already exists, keeping", Microsoft.Extensions.Logging.LogLevel.Debug);
            }
            else
            {
                // Create new connection using the same context that has the transaction
                // Leave FromOutput/ToInput empty to trigger fallback that passes ALL outputs
                var connection = new StepConnection
                {
                    AppId = _appId,
                    FromStepId = fromStepId,
                    ToStepId = toStepId,
                    FromOutput = "",  // Empty triggers "pass all outputs" fallback
                    ToInput = ""      // Empty triggers "pass all outputs" fallback
                };
                
                context.Set<StepConnection>().Add(connection);
                FileLogger.Log($"SaveEdgesToDatabase: Marked connection for creation from {fromStepId} to {toStepId}", Microsoft.Extensions.Logging.LogLevel.Debug);
            }
        }
        
        // Delete connections that are no longer in the workflow
        foreach (var existingConnection in existingConnectionsDict.Values)
        {
            if (!processedConnectionIds.Contains(existingConnection.Id))
            {
                FileLogger.Log($"SaveEdgesToDatabase: Marking connection {existingConnection.Id} for deletion (no longer in workflow)", Microsoft.Extensions.Logging.LogLevel.Debug);
                context.Set<StepConnection>().Remove(existingConnection);
            }
        }
        
        FileLogger.Log($"SaveEdgesToDatabase: Finished processing edges (changes will be saved with transaction)", Microsoft.Extensions.Logging.LogLevel.Debug);
    }

    private async Task LoadStepsAsync()
    {
        try
        {
            var steps = await _appStepService.GetAppStepsAsync(_appId);
            _steps.Clear();
            
            foreach (var step in steps)
            {
                var componentType = await _componentTypeService.GetComponentTypeAsync(step.ComponentTypeId);
                
                var stepVm = new AppStepViewModel
                {
                    Id = step.Id,
                    ComponentTypeId = step.ComponentTypeId,
                    Name = string.IsNullOrEmpty(step.StepName) ? componentType.DisplayName : step.StepName,
                    Icon = componentType.Icon,
                    PositionX = (int)step.PositionX,
                    PositionY = (int)step.PositionY,
                    Configuration = step.Configuration
                };
                
                _steps.Add(stepVm);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to load app steps:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async System.Threading.Tasks.Task LoadConnectionsAsync()
    {
        try
        {
            var connections = await _appStepService.GetAppConnectionsAsync(_appId);
            _connections.Clear();
            
            foreach (var conn in connections)
            {
                _connections.Add(conn);
            }
            
            // DrawAllConnections(); // Commented out - connections now handled by React
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to load connections:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // Legacy canvas methods - no longer used with WebView2 integration
    /*
    private void DrawAllConnections()
    {
        // Remove existing connection lines
        var linesToRemove = DesignerCanvas.Children.OfType<Line>().ToList();
        foreach (var line in linesToRemove)
        {
            DesignerCanvas.Children.Remove(line);
        }

        // Draw each connection
        foreach (var connection in _connections)
        {
            DrawConnection(connection);
        }
    }

    private void DrawConnection(StepConnection connection)
    {
        var fromStep = _steps.FirstOrDefault(s => s.Id == connection.FromStepId);
        var toStep = _steps.FirstOrDefault(s => s.Id == connection.ToStepId);

        if (fromStep == null || toStep == null)
            return;

        // Find the visual elements on canvas
        Border? fromBorder = null;
        Border? toBorder = null;

        foreach (var child in DesignerCanvas.Children)
        {
            if (child is Border border && border.Tag is AppStepViewModel step)
            {
                if (step.Id == fromStep.Id)
                    fromBorder = border;
                if (step.Id == toStep.Id)
                    toBorder = border;
            }
        }

        if (fromBorder == null || toBorder == null)
            return;

        // Calculate connection points (from right of source to left of target)
        var fromX = Canvas.GetLeft(fromBorder) + fromBorder.Width;
        var fromY = Canvas.GetTop(fromBorder) + (fromBorder.Height / 2);
        var toX = Canvas.GetLeft(toBorder);
        var toY = Canvas.GetTop(toBorder) + (toBorder.Height / 2);

        var line = new Line
        {
            X1 = fromX,
            Y1 = fromY,
            X2 = toX,
            Y2 = toY,
            Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0078d4")),
            StrokeThickness = 2,
            Tag = connection
        };

        // Add to canvas (behind components)
        DesignerCanvas.Children.Insert(0, line);
    }

    private void AddStepToCanvas(AppStepViewModel step)
    {
        var border = new Border
        {
            Width = 150,
            Height = 80,
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d2d30")),
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0078d4")),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(8),
            Cursor = Cursors.Hand,
            Tag = step
        };

        var stackPanel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var iconText = new TextBlock
        {
            Text = step.Icon,
            FontSize = 28,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 5, 0, 5)
        };

        var nameText = new TextBlock
        {
            Text = step.Name,
            Foreground = Brushes.White,
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        stackPanel.Children.Add(iconText);
        stackPanel.Children.Add(nameText);
        border.Child = stackPanel;

        Canvas.SetLeft(border, step.PositionX);
        Canvas.SetTop(border, step.PositionY);
        
        border.MouseRightButtonDown += StepBorder_MouseRightButtonDown;
        
        DesignerCanvas.Children.Add(border);
    }
    */

    /* Legacy WPF palette handler - now handled by React sidebar
    private async void ComponentPalette_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var selected = ComponentPalette.SelectedItem as ComponentType;
        if (selected == null || _bridge == null)
            return;

        // Add component to React workflow designer
        await _bridge.AddComponentAsync(
            selected.Name,
            selected.DisplayName ?? selected.Name,
            selected.Category ?? "Other",
            selected.ConfigSchema,
            selected.Icon,
            selected.Description
        );
    }
    */

    /* Legacy canvas event handlers - no longer used with WebView2
    private void Canvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.Source is Border border && border.Tag is AppStepViewModel step)
        {
            // If in connection creation mode, complete the connection
            if (_isCreatingConnection)
            {
                CompleteConnectionCreation(step);
                e.Handled = true;
                return;
            }
            
            // Otherwise, start dragging
            _isDragging = true;
            _draggedElement = border;
            _dragStartPoint = e.GetPosition(null); // Changed from DesignerCanvas
            border.CaptureMouse();
        }
    }

    private void Canvas_MouseMove(object sender, MouseEventArgs e)
    {
        // Method body commented out - no longer used with WebView2
    }

    private void Canvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // Method body commented out - no longer used with WebView2
    }

    private void StepBorder_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Method body commented out - no longer used with WebView2
    }

    private void StartConnectionCreation(AppStepViewModel step)
    {
        // Method body commented out - no longer used with WebView2
    }

    private async void CompleteConnectionCreation(AppStepViewModel targetStep)
    {
        // Method body commented out - no longer used with WebView2
        await Task.CompletedTask;
    }

    private void ConfigureStep(AppStepViewModel step)
    {
        var dialog = new ConfigurationDialog(
            $"Configure {step.Name}",
            step.Configuration);
        dialog.Owner = this;

        if (dialog.ShowDialog() == true)
        {
            step.Configuration = dialog.Configuration;
        }
    }

    private void DeleteStep(AppStepViewModel step, Border border)
    {
        // Method body commented out - no longer used with WebView2
        // Delete functionality is now handled in React
    }
    */

    private async Task SaveWorkflowAsync()
    {
        if (_bridge == null)
        {
            throw new InvalidOperationException("Workflow designer not initialized.");
        }

        // Get workflow from React app
        var workflow = await _bridge.GetWorkflowAsync();
        
        // Save to database
        await SaveWorkflowToDatabase(workflow);
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            FileLogger.Log("Save_Click: Starting workflow save", Microsoft.Extensions.Logging.LogLevel.Information);
            await SaveWorkflowAsync();
            FileLogger.Log("Save_Click: Workflow saved successfully", Microsoft.Extensions.Logging.LogLevel.Information);
            
            MessageBox.Show("App design saved successfully!", 
                "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Save_Click", Microsoft.Extensions.Logging.LogLevel.Error);
            MessageBox.Show($"Failed to save app design:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            FileLogger.Log($"Run_Click: Starting app execution for AppId={_appId}", Microsoft.Extensions.Logging.LogLevel.Information);
            
            // Save workflow first
            FileLogger.Log("Run_Click: Saving workflow before execution", Microsoft.Extensions.Logging.LogLevel.Debug);
            await SaveWorkflowAsync();
            FileLogger.Log("Run_Click: Workflow saved successfully", Microsoft.Extensions.Logging.LogLevel.Debug);
            
            MessageBox.Show("Running app...", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
            
            FileLogger.Log($"Run_Click: Calling ExecuteAppAsync for AppId={_appId}", Microsoft.Extensions.Logging.LogLevel.Debug);
            var result = await _appService.ExecuteAppAsync(_appId);
            
            var duration = (result.CompletedAt - result.StartedAt).TotalMilliseconds;
            var status = result.Success ? "Success" : "Failed";
            
            FileLogger.Log($"Run_Click: App execution completed. Success={result.Success}, Duration={duration}ms", Microsoft.Extensions.Logging.LogLevel.Information);
            if (!string.IsNullOrEmpty(result.ErrorMessage))
            {
                FileLogger.Log($"Run_Click: Execution had errors: {result.ErrorMessage}", Microsoft.Extensions.Logging.LogLevel.Warning);
            }
            
            MessageBox.Show($"App executed {status}!\nDuration: {duration:F2}ms{(!string.IsNullOrEmpty(result.ErrorMessage) ? $"\nError: {result.ErrorMessage}" : "")}", 
                result.Success ? "Success" : "Error", 
                MessageBoxButton.OK, 
                result.Success ? MessageBoxImage.Information : MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Run_Click", Microsoft.Extensions.Logging.LogLevel.Error);
            MessageBox.Show($"Failed to execute app:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await LoadWorkflowAsync();
    }

    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "Are you sure you want to clear the canvas? This will remove all components.",
            "Confirm Clear",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes && _bridge != null)
        {
            await _bridge.ClearWorkflowAsync();
        }
    }

    // Window control methods
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            MaximizeButton_Click(sender, e);
        }
        else
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized 
            ? WindowState.Normal 
            : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
    
    #region Debug Control Handlers
    
    private void Bridge_DebugStepRequested(object? sender, EventArgs e)
    {
        try
        {
            FileLogger.Log("DebugStep: Continue to next step", Microsoft.Extensions.Logging.LogLevel.Debug);
            
            if (_isDebugPaused && _workflowExecutor != null)
            {
                _isDebugPaused = false;
                _workflowExecutor.ContinueStep();
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Bridge_DebugStepRequested", Microsoft.Extensions.Logging.LogLevel.Error);
        }
    }
    
    private void Bridge_DebugPauseRequested(object? sender, EventArgs e)
    {
        try
        {
            FileLogger.Log("DebugPause: Enabling pause-before-step mode", Microsoft.Extensions.Logging.LogLevel.Debug);
            _isPauseBeforeStepEnabled = true;
            
            // If already executing, the next step will pause
            // If not executing yet, the RunDebug will use this flag
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Bridge_DebugPauseRequested", Microsoft.Extensions.Logging.LogLevel.Error);
        }
    }
    
    private async void Bridge_DebugResumeRequested(object? sender, EventArgs e)
    {
        try
        {
            FileLogger.Log("DebugResume: Disabling pause-before-step mode and continuing", Microsoft.Extensions.Logging.LogLevel.Debug);
            _isPauseBeforeStepEnabled = false;
            
            if (_isDebugPaused && _workflowExecutor != null)
            {
                _isDebugPaused = false;
                _workflowExecutor.ContinueStep();
                
                if (_bridge != null)
                {
                    await _bridge.SendExecutionResumedAsync();
                }
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Bridge_DebugResumeRequested", Microsoft.Extensions.Logging.LogLevel.Error);
        }
    }
    
    private void Bridge_DebugClearRequested(object? sender, EventArgs e)
    {
        try
        {
            FileLogger.Log("DebugClear: Cancelling execution and clearing debug state", Microsoft.Extensions.Logging.LogLevel.Debug);
            
            // Cancel any running execution
            _executionCancellation?.Cancel();
            
            // Reset debug state
            _isDebugPaused = false;
            _isPauseBeforeStepEnabled = false;
            _debugStepGate.Set(); // Release any waiting threads
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Bridge_DebugClearRequested", Microsoft.Extensions.Logging.LogLevel.Error);
        }
    }
    
    #endregion
}

public class AppStepViewModel
{
    public int Id { get; set; }
    public int ComponentTypeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public int PositionX { get; set; }
    public int PositionY { get; set; }
    public string Configuration { get; set; } = "{}";
}
