namespace WinWork.Data;

/// <summary>
/// Controls how much work <see cref="DatabaseConfiguration.InitializeDatabaseAsync"/> performs.
/// </summary>
public sealed class DatabaseInitOptions
{
    /// <summary>Run <see cref="DatabaseConfiguration.EnsureSchemaUpdatesAsync"/>.</summary>
    public bool RunManualSchemaUpdates { get; init; } = true;

    /// <summary>Scan for missing tables and run create-script repair.</summary>
    public bool RunTableVerification { get; init; } = true;

    /// <summary>Probe for empty tables and seed sample/component data.</summary>
    public bool RunSeedProbes { get; init; } = true;

    /// <summary>Write verbose lines to winwork_db_init.log.</summary>
    public bool VerboseLogging { get; init; } = true;

    public static DatabaseInitOptions Full { get; } = new();

    public static DatabaseInitOptions FastPath { get; } = new()
    {
        RunManualSchemaUpdates = false,
        RunTableVerification = false,
        RunSeedProbes = false,
        VerboseLogging = false
    };
}
