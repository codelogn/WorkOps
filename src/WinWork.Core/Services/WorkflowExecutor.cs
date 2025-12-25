using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Workflow execution result containing outputs and status.
/// </summary>
public class WorkflowExecutionResult
{
    public Guid ExecutionId { get; set; }
    public int AppId { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public Dictionary<string, object?> Variables { get; set; } = new();
    public Dictionary<string, StepExecutionResult> StepResults { get; set; } = new();
    public TimeSpan Duration { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime CompletedAt { get; set; }
}

/// <summary>
/// Individual step execution result.
/// </summary>
public class StepExecutionResult
{
    public int StepId { get; set; }
    public string StepName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public Dictionary<string, object?> Inputs { get; set; } = new();
    public Dictionary<string, object?> Outputs { get; set; } = new();
    public TimeSpan Duration { get; set; }
    public StepExecutionStatus Status { get; set; }
}

public enum StepExecutionStatus
{
    Pending,
    Running,
    Completed,
    Failed,
    Skipped
}

/// <summary>
/// Graph-based workflow executor with support for parallel branches,
/// conditions, loops, and expression evaluation.
/// </summary>
public interface IWorkflowExecutor
{
    /// <summary>
    /// Executes a workflow from its start nodes to completion.
    /// </summary>
    Task<WorkflowExecutionResult> ExecuteAsync(
        App app,
        Dictionary<string, object?>? initialVariables = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a workflow starting from a specific step.
    /// </summary>
    Task<WorkflowExecutionResult> ExecuteFromStepAsync(
        App app,
        int startStepId,
        Dictionary<string, object?>? initialVariables = null,
        CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Sets debug options for the next execution.
    /// </summary>
    void SetDebugOptions(DebugExecutionOptions? options);
    
    /// <summary>
    /// Signals the step gate to continue to the next step in debug mode.
    /// </summary>
    void ContinueStep();

    /// <summary>
    /// Event raised when a step starts executing.
    /// </summary>
    event EventHandler<StepExecutionEventArgs>? StepStarted;

    /// <summary>
    /// Event raised when a step completes.
    /// </summary>
    event EventHandler<StepExecutionEventArgs>? StepCompleted;

    /// <summary>
    /// Event raised when a step fails.
    /// </summary>
    event EventHandler<StepExecutionEventArgs>? StepFailed;
    
    /// <summary>
    /// Event raised when execution is paused before a step in debug mode.
    /// </summary>
    event EventHandler<DebugPauseEventArgs>? DebugPaused;
}

public class StepExecutionEventArgs : EventArgs
{
    public int StepId { get; set; }
    public string StepName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public Dictionary<string, object?> Inputs { get; set; } = new();
    public Dictionary<string, object?> Outputs { get; set; } = new();
    public string? ErrorMessage { get; set; }
    public TimeSpan Duration { get; set; }
}

/// <summary>
/// Debug execution options for step-by-step debugging.
/// </summary>
public class DebugExecutionOptions
{
    /// <summary>
    /// When true, execution will pause before each step.
    /// </summary>
    public bool PauseBeforeStep { get; set; }
    
    /// <summary>
    /// Manual reset event to control step execution in debug mode.
    /// Set to signaled to continue to next step.
    /// </summary>
    public ManualResetEventSlim? StepGate { get; set; }
    
    /// <summary>
    /// When set, execution will pause at this specific step ID only.
    /// </summary>
    public int? BreakpointStepId { get; set; }
}

/// <summary>
/// Event args for when execution is paused for debugging.
/// </summary>
public class DebugPauseEventArgs : EventArgs
{
    public int StepId { get; set; }
    public string StepName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public Dictionary<string, object?> Inputs { get; set; } = new();
    public string Configuration { get; set; } = string.Empty;
}

/// <summary>
/// Implementation of workflow executor using graph traversal and channels for parallelism.
/// </summary>
public class WorkflowExecutor : IWorkflowExecutor
{
    private readonly IExpressionEvaluator _expressionEvaluator;
    private readonly IComponentExecutorFactory _executorFactory;
    
    // Debug mode support
    private DebugExecutionOptions? _debugOptions;

    public event EventHandler<StepExecutionEventArgs>? StepStarted;
    public event EventHandler<StepExecutionEventArgs>? StepCompleted;
    public event EventHandler<StepExecutionEventArgs>? StepFailed;
    
    /// <summary>
    /// Event raised when execution is paused before a step in debug mode.
    /// </summary>
    public event EventHandler<DebugPauseEventArgs>? DebugPaused;

    public WorkflowExecutor(
        IExpressionEvaluator expressionEvaluator,
        IComponentExecutorFactory executorFactory)
    {
        _expressionEvaluator = expressionEvaluator;
        _executorFactory = executorFactory;
    }
    
    /// <summary>
    /// Sets debug options for the next execution.
    /// </summary>
    public void SetDebugOptions(DebugExecutionOptions? options)
    {
        _debugOptions = options;
    }
    
    /// <summary>
    /// Signals the step gate to continue to the next step.
    /// </summary>
    public void ContinueStep()
    {
        _debugOptions?.StepGate?.Set();
    }

    public async Task<WorkflowExecutionResult> ExecuteAsync(
        App app,
        Dictionary<string, object?>? initialVariables = null,
        CancellationToken cancellationToken = default)
    {
        var result = new WorkflowExecutionResult
        {
            ExecutionId = Guid.NewGuid(),
            AppId = app.Id,
            StartedAt = DateTime.UtcNow,
            Variables = initialVariables ?? new Dictionary<string, object?>()
        };

        var context = new ExpressionContext
        {
            ExecutionId = result.ExecutionId,
            AppId = app.Id,
            Variables = result.Variables
        };

        try
        {
            // Build graph from steps and connections
            var graph = BuildExecutionGraph(app);
            
            // Find start nodes (nodes with no incoming connections)
            var startNodes = FindStartNodes(graph);
            
            if (!startNodes.Any())
            {
                // No connections, execute in step order
                startNodes = app.Steps.OrderBy(s => s.StepOrder).ToList();
            }

            // Execute graph using BFS with parallel support
            await ExecuteGraphAsync(graph, startNodes, context, result, cancellationToken);

            result.Success = true;
        }
        catch (OperationCanceledException)
        {
            result.Success = false;
            result.ErrorMessage = "Workflow execution was cancelled.";
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.ErrorMessage = ex.Message;
        }

        result.CompletedAt = DateTime.UtcNow;
        result.Duration = result.CompletedAt - result.StartedAt;
        
        return result;
    }

    public async Task<WorkflowExecutionResult> ExecuteFromStepAsync(
        App app,
        int startStepId,
        Dictionary<string, object?>? initialVariables = null,
        CancellationToken cancellationToken = default)
    {
        var result = new WorkflowExecutionResult
        {
            ExecutionId = Guid.NewGuid(),
            AppId = app.Id,
            StartedAt = DateTime.UtcNow,
            Variables = initialVariables ?? new Dictionary<string, object?>()
        };

        var context = new ExpressionContext
        {
            ExecutionId = result.ExecutionId,
            AppId = app.Id,
            Variables = result.Variables
        };

        try
        {
            var graph = BuildExecutionGraph(app);
            var startStep = app.Steps.FirstOrDefault(s => s.Id == startStepId);
            
            if (startStep == null)
                throw new InvalidOperationException($"Step {startStepId} not found in app.");

            await ExecuteGraphAsync(graph, new List<AppStep> { startStep }, context, result, cancellationToken);
            result.Success = true;
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.ErrorMessage = ex.Message;
        }

        result.CompletedAt = DateTime.UtcNow;
        result.Duration = result.CompletedAt - result.StartedAt;
        
        return result;
    }

    private ExecutionGraph BuildExecutionGraph(App app)
    {
        var graph = new ExecutionGraph();

        foreach (var step in app.Steps)
        {
            graph.Nodes[step.Id] = new ExecutionNode
            {
                Step = step,
                IncomingConnections = step.IncomingConnections?.ToList() ?? new List<StepConnection>(),
                OutgoingConnections = step.OutgoingConnections?.ToList() ?? new List<StepConnection>()
            };
        }

        return graph;
    }

    private List<AppStep> FindStartNodes(ExecutionGraph graph)
    {
        return graph.Nodes.Values
            .Where(n => !n.IncomingConnections.Any())
            .Select(n => n.Step)
            .OrderBy(s => s.StepOrder)
            .ToList();
    }

    private async Task ExecuteGraphAsync(
        ExecutionGraph graph,
        List<AppStep> startNodes,
        ExpressionContext context,
        WorkflowExecutionResult result,
        CancellationToken cancellationToken)
    {
        var executedSteps = new HashSet<int>();
        var pendingSteps = new Queue<AppStep>(startNodes);
        var stepOutputs = new Dictionary<int, Dictionary<string, object?>>();

        while (pendingSteps.Count > 0 && !cancellationToken.IsCancellationRequested)
        {
            var currentStep = pendingSteps.Dequeue();

            if (executedSteps.Contains(currentStep.Id))
                continue;

            // Check if all dependencies are satisfied
            if (!AreAllDependenciesSatisfied(currentStep, graph, executedSteps))
            {
                // Re-queue and continue
                pendingSteps.Enqueue(currentStep);
                continue;
            }

            // Build inputs from incoming connections
            var stepInputs = BuildStepInputs(currentStep, graph, stepOutputs, context);
            context.Inputs = stepInputs;
            context.CurrentStepName = currentStep.StepName;

            // Execute step
            var stepResult = await ExecuteStepAsync(currentStep, stepInputs, context, cancellationToken);
            result.StepResults[currentStep.StepName] = stepResult;
            executedSteps.Add(currentStep.Id);

            if (stepResult.Success)
            {
                // Store outputs for downstream steps
                stepOutputs[currentStep.Id] = stepResult.Outputs;
                context.Outputs[currentStep.StepName] = stepResult.Outputs;

                // Handle special variables from set_variable component
                if (stepResult.Outputs.TryGetValue("__variables__", out var varsObj) && 
                    varsObj is Dictionary<string, object?> newVars)
                {
                    foreach (var kvp in newVars)
                        context.Variables[kvp.Key] = kvp.Value;
                }

                // Find next steps and check conditions
                var nextSteps = GetNextSteps(currentStep, graph, context);
                foreach (var nextStep in nextSteps)
                {
                    if (!executedSteps.Contains(nextStep.Id) && !pendingSteps.Contains(nextStep))
                    {
                        pendingSteps.Enqueue(nextStep);
                    }
                }
            }
            else if (!currentStep.ComponentType.Name.StartsWith("try_catch"))
            {
                // Step failed - stop execution unless in try-catch
                throw new Exception($"Step '{currentStep.StepName}' failed: {stepResult.ErrorMessage}");
            }
        }

        result.Variables = context.Variables;
    }

    private bool AreAllDependenciesSatisfied(
        AppStep step,
        ExecutionGraph graph,
        HashSet<int> executedSteps)
    {
        if (!graph.Nodes.TryGetValue(step.Id, out var node))
            return true;

        return node.IncomingConnections.All(c => executedSteps.Contains(c.FromStepId));
    }

    private Dictionary<string, object?> BuildStepInputs(
        AppStep step,
        ExecutionGraph graph,
        Dictionary<int, Dictionary<string, object?>> stepOutputs,
        ExpressionContext context)
    {
        var inputs = new Dictionary<string, object?>();

        if (!graph.Nodes.TryGetValue(step.Id, out var node))
            return inputs;

        foreach (var connection in node.IncomingConnections.OrderBy(c => c.Priority))
        {
            if (!stepOutputs.TryGetValue(connection.FromStepId, out var sourceOutputs))
                continue;

            // Check connection-level condition
            if (!string.IsNullOrEmpty(connection.ConnectionCondition))
            {
                if (!_expressionEvaluator.EvaluateCondition(connection.ConnectionCondition, context))
                    continue;
            }

            // Process output mappings - ENFORCE explicit mappings only
            var mappings = connection.GetOutputMappings();
            
            if (!mappings.Any())
            {
                // No explicit mappings - this is a legacy connection without port mapping
                // Still pass all outputs for backward compatibility
                // Pass all outputs (legacy behavior)
                foreach (var (key, value) in sourceOutputs)
                {
                    inputs[key] = value;
                }
            }
            else
            {
                // Use explicit mappings with type coercion support
                foreach (var mapping in mappings)
                {
                    // Check mapping-level condition
                    if (!string.IsNullOrEmpty(mapping.Condition))
                    {
                        if (!_expressionEvaluator.EvaluateCondition(mapping.Condition, context))
                            continue;
                    }

                    if (sourceOutputs.TryGetValue(mapping.FromOutput, out var value))
                    {
                        // Apply transform if specified
                        if (!string.IsNullOrEmpty(mapping.Transform))
                        {
                            var tempContext = new ExpressionContext
                            {
                                Variables = context.Variables,
                                Outputs = context.Outputs,
                                Inputs = new Dictionary<string, object?> { ["value"] = value }
                            };
                            value = _expressionEvaluator.Evaluate(mapping.Transform, tempContext);
                        }

                        // Apply type coercion if needed based on component schemas
                        value = ApplyTypeCoercion(value, mapping.FromOutput, mapping.ToInput, step, graph);

                        inputs[mapping.ToInput] = value;
                    }
                }
            }
        }

        return inputs;
    }

    /// <summary>
    /// Apply type coercion when connecting incompatible types.
    /// Supports safe coercions: any type → string (via JSON or ToString)
    /// </summary>
    private object? ApplyTypeCoercion(object? value, string fromOutput, string toInput, AppStep targetStep, ExecutionGraph graph)
    {
        // Try to get type information from component schemas
        if (targetStep.ComponentType == null || string.IsNullOrEmpty(targetStep.ComponentType.ConfigSchema))
            return value; // No schema, return as-is
        
        try
        {
            var schema = JsonSerializer.Deserialize<Dictionary<string, object>>(targetStep.ComponentType.ConfigSchema);
            if (schema == null || !schema.TryGetValue("inputs", out var inputsObj))
                return value;
            
            var inputsJson = JsonSerializer.Serialize(inputsObj);
            var inputs = JsonSerializer.Deserialize<List<Dictionary<string, object>>>(inputsJson);
            if (inputs == null)
                return value;
            
            var targetInputDef = inputs.FirstOrDefault(i => 
                i.TryGetValue("name", out var name) && name?.ToString() == toInput
            );
            
            if (targetInputDef == null || !targetInputDef.TryGetValue("type", out var typeObj))
                return value;
            
            var targetType = typeObj?.ToString() ?? "any";
            
            // Determine source type
            var sourceType = DetermineType(value);
            
            // Apply coercion if needed
            if (sourceType == targetType || targetType == "any")
                return value; // Exact match or target accepts any
            
            // Safe coercions
            if (targetType == "string")
            {
                if (value is null) return "";
                if (sourceType == "object" || sourceType == "array")
                    return JsonSerializer.Serialize(value);
                return value.ToString() ?? "";
            }
            
            // Array → object
            if (sourceType == "array" && targetType == "object")
                return value; // Arrays are objects in JSON
            
            // Default: return as-is (executor will handle runtime type mismatches)
            return value;
        }
        catch
        {
            // If schema parsing fails, return value as-is
            return value;
        }
    }

    /// <summary>
    /// Determine the logical type of a runtime value.
    /// </summary>
    private string DetermineType(object? value)
    {
        if (value == null) return "any";
        
        var type = value.GetType();
        
        // Check for JsonElement
        if (type.Name == "JsonElement")
        {
            // Use reflection since JsonElement is a struct
            var kindProp = type.GetProperty("ValueKind");
            if (kindProp != null)
            {
                var kind = kindProp.GetValue(value)?.ToString() ?? "";
                return kind switch
                {
                    "Object" => "object",
                    "Array" => "array",
                    "String" => "string",
                    "Number" => "number",
                    "True" or "False" => "boolean",
                    _ => "any"
                };
            }
        }
        
        // Standard types
        if (value is string) return "string";
        if (value is bool) return "boolean";
        if (value is int or long or float or double or decimal) return "number";
        if (value is System.Collections.IEnumerable && type != typeof(string)) return "array";
        if (type.Name == "Dictionary`2" || type.IsClass) return "object";
        
        return "any";
    }

    private List<AppStep> GetNextSteps(
        AppStep currentStep,
        ExecutionGraph graph,
        ExpressionContext context)
    {
        var nextSteps = new List<AppStep>();

        if (!graph.Nodes.TryGetValue(currentStep.Id, out var node))
            return nextSteps;

        foreach (var connection in node.OutgoingConnections)
        {
            // Check connection condition
            if (!string.IsNullOrEmpty(connection.ConnectionCondition))
            {
                if (!_expressionEvaluator.EvaluateCondition(connection.ConnectionCondition, context))
                    continue;
            }

            if (graph.Nodes.TryGetValue(connection.ToStepId, out var targetNode))
            {
                nextSteps.Add(targetNode.Step);
            }
        }

        return nextSteps;
    }

    private async Task<StepExecutionResult> ExecuteStepAsync(
        AppStep step,
        Dictionary<string, object?> inputs,
        ExpressionContext context,
        CancellationToken cancellationToken)
    {
        var startTime = DateTime.UtcNow;
        var result = new StepExecutionResult
        {
            StepId = step.Id,
            StepName = step.StepName,
            ComponentType = step.ComponentType.Name,
            Inputs = inputs,
            Status = StepExecutionStatus.Running
        };

        // Debug: pause before step if enabled
        if (_debugOptions != null)
        {
            var shouldPause = _debugOptions.PauseBeforeStep || 
                (_debugOptions.BreakpointStepId.HasValue && _debugOptions.BreakpointStepId == step.Id);
            
            if (shouldPause && _debugOptions.StepGate != null)
            {
                // Use instance config if shared, otherwise step config (for debug display)
                var config = step.IsSharedInstance && step.ComponentInstance != null
                    ? step.ComponentInstance.Configuration
                    : step.Configuration;
                
                // Notify that we're paused
                DebugPaused?.Invoke(this, new DebugPauseEventArgs
                {
                    StepId = step.Id,
                    StepName = step.StepName,
                    ComponentType = step.ComponentType.Name,
                    Inputs = inputs,
                    Configuration = config
                });
                
                // Reset the gate and wait for signal to continue
                _debugOptions.StepGate.Reset();
                await Task.Run(() => _debugOptions.StepGate.Wait(cancellationToken), cancellationToken);
            }
        }

        StepStarted?.Invoke(this, new StepExecutionEventArgs
        {
            StepId = step.Id,
            StepName = step.StepName,
            ComponentType = step.ComponentType.Name,
            Inputs = inputs
        });

        try
        {
            var executor = _executorFactory.GetExecutor(step.ComponentType.Name);
            if (executor == null)
            {
                throw new InvalidOperationException($"No executor found for component type '{step.ComponentType.Name}'");
            }

            // Use instance config if shared, otherwise step config
            var config = step.IsSharedInstance && step.ComponentInstance != null
                ? step.ComponentInstance.Configuration
                : step.Configuration;

            // Interpolate expressions in configuration
            config = _expressionEvaluator.InterpolateString(config, context);

            // Convert inputs to non-nullable for executor
            var execInputs = inputs.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value ?? new object()
            );

            var outputs = await executor.ExecuteAsync(execInputs, config, cancellationToken);

            result.Outputs = outputs.ToDictionary(kvp => kvp.Key, kvp => (object?)kvp.Value);
            result.Success = true;
            result.Status = StepExecutionStatus.Completed;

            StepCompleted?.Invoke(this, new StepExecutionEventArgs
            {
                StepId = step.Id,
                StepName = step.StepName,
                ComponentType = step.ComponentType.Name,
                Inputs = inputs,
                Outputs = result.Outputs,
                Duration = DateTime.UtcNow - startTime
            });
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.ErrorMessage = ex.Message;
            result.Status = StepExecutionStatus.Failed;

            StepFailed?.Invoke(this, new StepExecutionEventArgs
            {
                StepId = step.Id,
                StepName = step.StepName,
                ComponentType = step.ComponentType.Name,
                Inputs = inputs,
                ErrorMessage = ex.Message,
                Duration = DateTime.UtcNow - startTime
            });
        }

        result.Duration = DateTime.UtcNow - startTime;
        return result;
    }
}

/// <summary>
/// Internal graph structure for execution planning.
/// </summary>
internal class ExecutionGraph
{
    public Dictionary<int, ExecutionNode> Nodes { get; } = new();
}

/// <summary>
/// Internal node in the execution graph.
/// </summary>
internal class ExecutionNode
{
    public AppStep Step { get; set; } = null!;
    public List<StepConnection> IncomingConnections { get; set; } = new();
    public List<StepConnection> OutgoingConnections { get; set; } = new();
}

/// <summary>
/// Factory for creating component executors.
/// </summary>
public interface IComponentExecutorFactory
{
    IAppComponent? GetExecutor(string componentTypeName);
}
