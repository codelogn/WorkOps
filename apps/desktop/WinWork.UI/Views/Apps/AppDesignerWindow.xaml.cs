using System;
using System.Collections.ObjectModel;
using System.Linq;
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

namespace WinWork.UI.Views.Apps;

public partial class AppDesignerWindow : Window
{
    private readonly IAppService _appService;
    private readonly IComponentTypeService _componentTypeService;
    private readonly IComponentInstanceService _componentInstanceService;
    private readonly IAppStepService _appStepService;
    private readonly IDbContextFactory<WinWorkDbContext> _contextFactory;
    private readonly IWorkflowExecutor _workflowExecutor;
    private readonly WinWorkDbContext _context;
    private readonly int _appId;
    private WebViewBridge? _bridge;
    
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
        
        _appService = appService;
        _componentTypeService = componentTypeService;
        _componentInstanceService = componentInstanceService;
        _appStepService = appStepService;
        _contextFactory = contextFactory;
        _workflowExecutor = workflowExecutor;
        _context = _contextFactory.CreateDbContext();
        _appId = appId;
        
        AppNameText.Text = appName;
        ComponentPalette.ItemsSource = _availableComponents;
        
        Loaded += AppDesignerWindow_Loaded;
    }

    private async void AppDesignerWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Initialize WebView2 bridge
        await InitializeWebViewAsync();
        
        // Load components and existing workflow
        await LoadComponentsAsync();
        await LoadWorkflowAsync();
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            _bridge = new WebViewBridge(WorkflowDesignerWebView, _context, _componentInstanceService);
            _bridge.WorkflowSaved += Bridge_WorkflowSaved;
            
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
            
            // Parse ConfigSchema from database
            object? configSchema = null;
            if (!string.IsNullOrEmpty(componentType.ConfigSchema) && componentType.ConfigSchema != "{}")
            {
                try
                {
                    configSchema = System.Text.Json.JsonSerializer.Deserialize<object>(componentType.ConfigSchema);
                }
                catch
                {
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
        
        return new WorkflowData
        {
            Nodes = nodes.ToArray(),
            Edges = Array.Empty<WorkflowEdge>() // TODO: Load connections from database
        };
    }

    private async Task SaveWorkflowToDatabase(WorkflowData? workflow)
    {
        try
        {
            FileLogger.Log($"SaveWorkflowToDatabase: workflow is null? {workflow == null}", Microsoft.Extensions.Logging.LogLevel.Debug);
            if (workflow == null)
                return;

            FileLogger.Log($"SaveWorkflowToDatabase: Workflow has {workflow.Nodes.Length} nodes", Microsoft.Extensions.Logging.LogLevel.Debug);

            // Get existing steps
            var existingSteps = await _appStepService.GetAppStepsAsync(_appId);
            var existingStepsDict = existingSteps.ToDictionary(s => s.Id.ToString());
            var processedStepIds = new System.Collections.Generic.HashSet<string>();

            // Save or update nodes
            foreach (var node in workflow.Nodes)
            {
                FileLogger.Log($"SaveWorkflowToDatabase: Processing node {node.Id}, ComponentTypeName={node.Data.ComponentTypeName}", Microsoft.Extensions.Logging.LogLevel.Debug);
                
                var componentType = _availableComponents
                    .FirstOrDefault(c => c.Name == node.Data.ComponentTypeName);
                    
                if (componentType == null)
                {
                    FileLogger.Log($"SaveWorkflowToDatabase: ComponentType not found for {node.Data.ComponentTypeName}", Microsoft.Extensions.Logging.LogLevel.Warning);
                    continue;
                }

                // Check if this is an existing step or a new one
                if (int.TryParse(node.Id, out int existingStepId) && existingStepsDict.ContainsKey(node.Id))
                {
                    // Update existing step
                    var existingStep = existingStepsDict[node.Id];
                    existingStep.StepName = node.Data.Label;
                    existingStep.PositionX = node.Position.X;
                    existingStep.PositionY = node.Position.Y;
                    existingStep.Configuration = node.Data.Configuration ?? "{}";
                    
                    FileLogger.Log($"SaveWorkflowToDatabase: Updating existing step {existingStep.Id}", Microsoft.Extensions.Logging.LogLevel.Debug);
                    await _appStepService.UpdateStepAsync(existingStep);
                    processedStepIds.Add(node.Id);
                }
                else
                {
                    // Create new step
                    var appStep = new AppStep
                    {
                        AppId = _appId,
                        ComponentTypeId = componentType.Id,
                        StepName = node.Data.Label,
                        PositionX = node.Position.X,
                        PositionY = node.Position.Y,
                        Configuration = node.Data.Configuration ?? "{}"
                    };

                    FileLogger.Log($"SaveWorkflowToDatabase: Creating new step {appStep.StepName} for component {componentType.Name}", Microsoft.Extensions.Logging.LogLevel.Debug);
                    await _appStepService.CreateStepAsync(appStep);
                }
            }

            // Delete steps that are no longer in the workflow
            foreach (var existingStep in existingStepsDict.Values)
            {
                if (!processedStepIds.Contains(existingStep.Id.ToString()))
                {
                    FileLogger.Log($"SaveWorkflowToDatabase: Deleting step {existingStep.Id} (no longer in workflow)", Microsoft.Extensions.Logging.LogLevel.Debug);
                    await _appStepService.DeleteStepAsync(existingStep.Id);
                }
            }
            
            FileLogger.Log("SaveWorkflowToDatabase: All steps saved successfully", Microsoft.Extensions.Logging.LogLevel.Information);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "SaveWorkflowToDatabase", Microsoft.Extensions.Logging.LogLevel.Error);
            throw;
        }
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

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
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
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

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

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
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
