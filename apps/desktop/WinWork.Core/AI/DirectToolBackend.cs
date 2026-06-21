using System.Text.Json;

namespace WinWork.Core.AI;

public class DirectToolBackend : IChatToolBackend
{
    private readonly IWinWorkToolRegistry _registry;

    public DirectToolBackend(IWinWorkToolRegistry registry)
    {
        _registry = registry;
    }

    public Task<IReadOnlyList<ToolDefinition>> GetToolDefinitionsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(_registry.GetToolDefinitions());

    public Task<ToolExecutionResult> ExecuteAsync(string toolName, JsonElement args, CancellationToken cancellationToken = default)
        => _registry.ExecuteAsync(toolName, args, cancellationToken);
}
