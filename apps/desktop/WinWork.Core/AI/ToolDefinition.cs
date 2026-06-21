using System.Text.Json;

namespace WinWork.Core.AI;

public sealed class ToolDefinition
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required JsonElement ParametersSchema { get; init; }
}

public sealed class ToolExecutionResult
{
    public bool Success { get; init; }
    public object? Result { get; init; }
    public string? Error { get; init; }

    public static ToolExecutionResult Ok(object result) => new() { Success = true, Result = result };
    public static ToolExecutionResult Fail(string error) => new() { Success = false, Error = error };
}
