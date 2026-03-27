using System.Threading;

namespace WinWork.Core.Interfaces;

public sealed class ToolDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string IconText { get; init; } = "🛠️";
    public string Category { get; init; } = "Tool";
    public string[] Keywords { get; init; } = [];
}

public interface IToolService
{
    Task<IReadOnlyList<ToolDefinition>> GetBuiltInToolsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ToolDefinition>> SearchToolsAsync(string searchTerm, CancellationToken cancellationToken = default);
    Task<bool> ExecuteToolAsync(string toolId, CancellationToken cancellationToken = default);
}