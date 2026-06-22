using System.Text.Json;

namespace WinWork.Core.AI;

public interface IChatToolBackend
{
    Task<IReadOnlyList<ToolDefinition>> GetToolDefinitionsAsync(CancellationToken cancellationToken = default);
    Task<ToolExecutionResult> ExecuteAsync(string toolName, JsonElement args, CancellationToken cancellationToken = default);
}
