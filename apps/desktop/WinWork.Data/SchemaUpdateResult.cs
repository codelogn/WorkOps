namespace WinWork.Data;

/// <summary>
/// Result of a single schema update step.
/// </summary>
public sealed class SchemaUpdateStepResult
{
    public required string StepName { get; init; }
    public bool Success { get; init; }
    public bool Skipped { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Aggregated result from <see cref="DatabaseConfiguration.EnsureSchemaUpdatesAsync"/>.
/// </summary>
public sealed class SchemaUpdateResult
{
    public List<SchemaUpdateStepResult> Steps { get; } = new();

    public bool HasFailures => Steps.Any(s => !s.Success && !s.Skipped);

    public int AppliedCount => Steps.Count(s => s.Success && !s.Skipped);

    public void AddSuccess(string stepName, bool skipped = false) =>
        Steps.Add(new SchemaUpdateStepResult { StepName = stepName, Success = true, Skipped = skipped });

    public void AddFailure(string stepName, string? errorMessage) =>
        Steps.Add(new SchemaUpdateStepResult { StepName = stepName, Success = false, ErrorMessage = errorMessage });
}
