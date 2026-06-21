using System.Text.Json;

namespace WinWork.Core.AI;

public interface IWinWorkToolRegistry
{
    IReadOnlyList<ToolDefinition> GetToolDefinitions();
    Task<ToolExecutionResult> ExecuteAsync(string toolName, JsonElement args, CancellationToken cancellationToken = default);
}
