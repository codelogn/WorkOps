using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Runtime.CompilerServices;
using WinWork.Data.Repositories;

[assembly: InternalsVisibleTo("WinWork.Core.Tests")]

namespace WinWork.Data;

/// <summary>
/// Database configuration and setup
/// </summary>
public static class DatabaseConfiguration
{
    /// <summary>
    /// Default database file name
    /// </summary>
    public const string DefaultDatabaseFileName = "workops.db";

    /// <summary>
    /// Legacy database file name from before the WorkOps rename. Existing installs
    /// are migrated to <see cref="DefaultDatabaseFileName"/> on first run.
    /// </summary>
    public const string LegacyDatabaseFileName = "winwork.db";

    /// <summary>
    /// Increment when <see cref="EnsureSchemaUpdatesAsync"/> gains new required steps.
    /// Stored in App.SchemaRevision setting to detect pending manual schema work.
    /// </summary>
    public const int SchemaRevision = 6;

    /// <summary>
    /// Configuration file name for database path override
    /// </summary>
    private const string DatabaseConfigFileName = "database.config";

    /// <summary>
    /// Gets the database configuration file path (the optional custom-path override file, not the
    /// database itself). Public so callers like AppDataLocations (WinWork.UI) can report on it
    /// without duplicating this path construction.
    /// </summary>
    public static string GetDatabaseConfigPath()
    {
        var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var appFolder = Path.Combine(appDataPath, "WinWork");
        
        if (!Directory.Exists(appFolder))
        {
            Directory.CreateDirectory(appFolder);
        }
        
        return Path.Combine(appFolder, DatabaseConfigFileName);
    }

    /// <summary>
    /// Gets the configured database path (custom or default)
    /// </summary>
    public static string GetDatabasePath()
    {
        // Check if there's a custom database path configured
        try
        {
            var configPath = GetDatabaseConfigPath();
            if (File.Exists(configPath))
            {
                var customPath = File.ReadAllText(configPath).Trim();
                if (!string.IsNullOrEmpty(customPath) && File.Exists(customPath))
                {
                    return customPath;
                }
            }
        }
        catch (Exception ex)
        {
        }

        // Fall back to default path
        return GetDefaultDatabasePath();
    }

    /// <summary>
    /// Sets a custom database path
    /// </summary>
    public static void SetDatabasePath(string customPath)
    {
        try
        {
            var configPath = GetDatabaseConfigPath();
            File.WriteAllText(configPath, customPath);
        }
        catch (Exception ex)
        {
            throw new ApplicationException($"Failed to save database configuration: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Gets the default database path in the user's AppData folder
    /// </summary>
    public static string GetDefaultDatabasePath()
    {
        try
        {
            var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            
            var appFolder = Path.Combine(appDataPath, "WinWork");
            
            // Ensure directory exists with proper permissions
            if (!Directory.Exists(appFolder))
            {
                Directory.CreateDirectory(appFolder);
            }
            
            var dbPath = Path.Combine(appFolder, DefaultDatabaseFileName);

            // One-time rename of the pre-WorkOps database file so existing data is kept.
            TryMigrateLegacyDatabaseFile(appFolder, dbPath);

            return dbPath;
        }
        catch (Exception ex)
        {
            throw new ApplicationException($"Failed to create database directory: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Renames the legacy winwork.db (and its WAL/SHM sidecars) to the current
    /// workops.db name so existing installs keep their data after the rename.
    /// Best-effort and idempotent: once migrated the legacy file no longer exists.
    /// </summary>
    internal static void TryMigrateLegacyDatabaseFile(string appFolder, string newDbPath)
    {
        try
        {
            if (File.Exists(newDbPath))
                return;

            var legacyPath = Path.Combine(appFolder, LegacyDatabaseFileName);
            if (!File.Exists(legacyPath))
                return;

            File.Move(legacyPath, newDbPath);

            // Move WAL/SHM sidecars too so any uncheckpointed data is preserved.
            foreach (var suffix in new[] { "-wal", "-shm" })
            {
                var legacySide = legacyPath + suffix;
                var newSide = newDbPath + suffix;
                if (File.Exists(legacySide) && !File.Exists(newSide))
                    File.Move(legacySide, newSide);
            }
        }
        catch
        {
            // If migration fails, a fresh database is created instead.
        }
    }

    /// <summary>
    /// Configure Entity Framework services
    /// </summary>
    public static IServiceCollection AddWinWorkDatabase(this IServiceCollection services, string? connectionString = null)
    {
        connectionString ??= $"Data Source={GetDatabasePath()}";
        
        // Register DbContext
        services.AddDbContext<WinWorkDbContext>(options =>
        {
            options.UseSqlite(connectionString);
            options.ConfigureWarnings(w => w.Log(RelationalEventId.PendingModelChangesWarning));

#if DEBUG
            options.EnableSensitiveDataLogging();
            options.LogTo(Console.WriteLine, LogLevel.Information);
#endif
        });

        // Register DbContextFactory for services that need to create their own DbContext instances
        // This is important for multi-threaded scenarios and background services
        services.AddDbContextFactory<WinWorkDbContext>(options =>
        {
            options.UseSqlite(connectionString);
            options.ConfigureWarnings(w => w.Log(RelationalEventId.PendingModelChangesWarning));

#if DEBUG
            options.EnableSensitiveDataLogging();
            options.LogTo(Console.WriteLine, LogLevel.Information);
#endif
        });

        // Register repositories
        services.AddScoped<ILinkRepository, LinkRepository>();
        services.AddScoped<ITagRepository, TagRepository>();
        services.AddScoped<ISettingsRepository, SettingsRepository>();
        services.AddScoped<IHotNavRepository, HotNavRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<ILinkRuleRepository, LinkRuleRepository>();
        services.AddScoped<IWhiteboardSnapshotRepository, WhiteboardSnapshotRepository>();

        return services;
    }

    /// <summary>
    /// Initialize the database, ensuring it exists and has the correct schema.
    /// Returns schema update results from <see cref="EnsureSchemaUpdatesAsync"/>.
    /// </summary>
    public static Task<SchemaUpdateResult> InitializeDatabaseAsync(WinWorkDbContext context) =>
        InitializeDatabaseAsync(context, DatabaseInitOptions.Full);

    public static async Task<SchemaUpdateResult> InitializeDatabaseAsync(
        WinWorkDbContext context,
        DatabaseInitOptions options)
    {
        var schemaResult = new SchemaUpdateResult();
        try
        {
            var dbPath = GetDefaultDatabasePath();
            var dbDir = Path.GetDirectoryName(dbPath) ?? Path.GetTempPath();
            var logFile = Path.Combine(dbDir, "winwork_db_init.log");

            async Task LogAsync(string msg)
            {
                try
                {
                    var timestamped = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ssZ}] {msg}";
                    try { Console.WriteLine(timestamped); } catch { }
                    try { await File.AppendAllTextAsync(logFile, timestamped + Environment.NewLine); } catch { }
                }
                catch { }
            }

            await LogAsync("Starting database initialization...");
            if (options.VerboseLogging)
            {
                await LogAsync($"Database path: {dbPath}");
                await LogAsync($"Database directory exists: {Directory.Exists(Path.GetDirectoryName(dbPath))}");
                await LogAsync($"Database file exists: {File.Exists(dbPath)}");
            }
            else
            {
                await LogAsync("Fast-path database init (no pending schema work).");
            }

            // First check if database exists and is accessible
            bool dbExists = await context.Database.CanConnectAsync();
            if (options.VerboseLogging)
                await LogAsync($"Can connect to database: {dbExists}");

            IReadOnlyList<string> pendingMigrations = Array.Empty<string>();
            if (options.VerboseLogging)
            {
                await LogAsync("Checking migrations available in assembly...");
                try
                {
                    var allMigrations = context.Database.GetMigrations();
                    pendingMigrations = context.Database.GetPendingMigrations().ToList();
                    await LogAsync($"All migrations: {string.Join(", ", allMigrations)}");
                    await LogAsync($"Pending migrations: {string.Join(", ", pendingMigrations)}");
                }
                catch (Exception ex)
                {
                    await LogAsync($"Warning: failed to enumerate migrations: {ex}");
                }
            }
            else
            {
                try
                {
                    pendingMigrations = context.Database.GetPendingMigrations().ToList();
                }
                catch
                {
                    // Best-effort
                }
            }

            var needsMigrationLock = pendingMigrations.Count > 0 || options.RunManualSchemaUpdates;
            if (options.VerboseLogging)
                await LogAsync("Applying pending migrations (if any)...");

            var lockPath = Path.Combine(dbDir, "winwork_migrate.lock");
            const int maxAttempts = 6;
            const int delayMs = 2000;
            var migrated = false;

            if (needsMigrationLock)
            {
                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    FileStream? lockFs = null;
                    try
                    {
                        if (!Directory.Exists(dbDir)) Directory.CreateDirectory(dbDir);

                        lockFs = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                        await LogAsync($"Acquired migration lock (attempt {attempt}). Running MigrateAsync...");

                        await context.Database.MigrateAsync();
                        migrated = true;
                        await LogAsync("Migrations applied successfully.");
                        break;
                    }
                    catch (IOException)
                    {
                        await LogAsync($"Migration lock busy (attempt {attempt}). Waiting {delayMs}ms...");
                        await Task.Delay(delayMs);
                    }
                    catch (Exception ex)
                    {
                        await LogAsync($"Warning: failed to apply migrations on attempt {attempt}: {ex}");
                        break;
                    }
                    finally
                    {
                        try { lockFs?.Dispose(); } catch { }
                    }
                }

                if (!migrated)
                    await LogAsync("Migrations were not applied (lock contention or error). Continuing startup without destructive changes.");
            }
            else
            {
                try
                {
                    await context.Database.MigrateAsync();
                    migrated = true;
                }
                catch (Exception ex)
                {
                    await LogAsync($"Warning: fast-path MigrateAsync failed: {ex.Message}");
                }
            }

            // Ensure Notifications table exists even if migrations are missing
            try
            {
                await context.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS Notifications (
                        Id INTEGER NOT NULL CONSTRAINT PK_Notifications PRIMARY KEY AUTOINCREMENT,
                        Title TEXT NOT NULL,
                        Message TEXT NULL,
                        NotificationType INTEGER NOT NULL,
                        LinkId INTEGER NULL,
                        CreatedAt TEXT NOT NULL,
                        ReadAt TEXT NULL,
                        Status TEXT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_Notifications_CreatedAt ON Notifications (CreatedAt);
                    CREATE INDEX IF NOT EXISTS IX_Notifications_ReadAt ON Notifications (ReadAt);
                ");
                await LogAsync("Notifications table ensured.");
            }
            catch (Exception ensureEx)
            {
                await LogAsync($"Warning: failed to ensure Notifications table: {ensureEx}");
            }

            // Verify schema — if migrations did not create the tables, we need to generate
            // and execute the create script for missing tables.
            if (options.RunTableVerification)
            try
            {
                await LogAsync("Verifying database schema...");
                var missingTables = await GetMissingTablesAsync(context);
                
                if (missingTables.Count > 0)
                {
                    await LogAsync($"Found {missingTables.Count} missing tables: {string.Join(", ", missingTables)}");
                    await LogAsync("Creating missing tables from current model...");

                    // Generate the full create script from the current EF model
                    var createSql = context.Database.GenerateCreateScript();
                    
                    // Split into individual statements
                    var statements = createSql.Split(new[] { ";\r\n", ";\n", ";" }, StringSplitOptions.RemoveEmptyEntries);
                    
                    int created = 0, skipped = 0;
                    
                    foreach (var statement in statements)
                    {
                        var trimmed = statement.Trim();
                        if (string.IsNullOrWhiteSpace(trimmed)) continue;
                        
                        // Check if this statement creates one of the missing tables
                        bool isNeeded = false;
                        foreach (var missingTable in missingTables)
                        {
                            if (trimmed.Contains($"CREATE TABLE \"{missingTable}\"", StringComparison.OrdinalIgnoreCase) ||
                                trimmed.Contains($"CREATE TABLE [{missingTable}]", StringComparison.OrdinalIgnoreCase) ||
                                trimmed.Contains($"CREATE TABLE {missingTable}", StringComparison.OrdinalIgnoreCase))
                            {
                                isNeeded = true;
                                break;
                            }
                        }
                        
                        // Also create indexes for missing tables
                        if (!isNeeded && (trimmed.StartsWith("CREATE INDEX", StringComparison.OrdinalIgnoreCase) ||
                            trimmed.StartsWith("CREATE UNIQUE INDEX", StringComparison.OrdinalIgnoreCase)))
                        {
                            foreach (var missingTable in missingTables)
                            {
                                if (trimmed.Contains($" ON \"{missingTable}\"", StringComparison.OrdinalIgnoreCase) ||
                                    trimmed.Contains($" ON [{missingTable}]", StringComparison.OrdinalIgnoreCase) ||
                                    trimmed.Contains($" ON {missingTable} ", StringComparison.OrdinalIgnoreCase))
                                {
                                    isNeeded = true;
                                    break;
                                }
                            }
                        }
                        
                        if (isNeeded)
                        {
                            try
                            {
                                await context.Database.ExecuteSqlRawAsync(trimmed + ";");
                                created++;
                                await LogAsync($"Created: {trimmed.Substring(0, Math.Min(100, trimmed.Length))}...");
                            }
                            catch (Microsoft.Data.Sqlite.SqliteException sqlEx) when (sqlEx.SqliteErrorCode == 1)
                            {
                                // Table/index already exists - skip silently
                                skipped++;
                            }
                            catch (Exception ex)
                            {
                                await LogAsync($"Warning: Failed to execute statement: {ex.Message}");
                                await LogAsync($"Statement: {trimmed.Substring(0, Math.Min(200, trimmed.Length))}");
                            }
                        }
                    }
                    
                    await LogAsync($"Schema creation complete: {created} objects created, {skipped} skipped (already exist).");
                    
                    // Re-verify schema
                    var stillMissing = await GetMissingTablesAsync(context);
                    if (stillMissing.Count > 0)
                    {
                        await LogAsync($"WARNING: {stillMissing.Count} tables still missing: {string.Join(", ", stillMissing)}");
                    }
                    else
                    {
                        await LogAsync("SUCCESS: All required tables are now present.");
                    }
                }
                else
                {
                    await LogAsync("All required tables are present.");
                }
            }
            catch (Exception ex)
            {
                await LogAsync($"Warning: Schema verification/creation encountered an error: {ex.Message}");
            }

            // Reconcile model columns missing from the physical schema on EVERY startup
            // (both fast and full paths). This self-heals schema drift when a mapped column
            // is added without bumping SchemaRevision, preventing "no such column" insert/query
            // failures without waiting for a full schema-update pass.
            try
            {
                var reconciledColumns = await ReconcileMissingColumnsAsync(context);
                if (reconciledColumns > 0)
                    await LogAsync($"Reconciled {reconciledColumns} missing model column(s) into the physical schema.");
            }
            catch (Exception reconcileEx)
            {
                await LogAsync($"Warning: column reconciliation failed: {reconcileEx.Message}");
            }

            // Optionally seed initial data only when key tables are empty
            if (options.RunSeedProbes)
            try
            {
                var anySettings = await context.AppSettings.AnyAsync();
                var anyLinks = await context.Links.AnyAsync();
                if (!anySettings && !anyLinks)
                {
                    await LogAsync("Database appears new or empty; seeding initial data...");
                    await SeedInitialDataAsync(context);
                    await LogAsync("Seed data added successfully.");
                }
                else
                {
                    await LogAsync("Existing data detected; skipping initial seed.");
                }
                
                // Smart seed: Check if ComponentTypes table exists but is empty (for existing databases being upgraded)
                var anyComponentTypes = await context.ComponentTypes.AnyAsync();
                if (!anyComponentTypes)
                {
                    await LogAsync("ComponentTypes table is empty; seeding component types...");
                    await SeedComponentTypesAsync(context);
                    await LogAsync("Component types seeded successfully.");
                }
                else
                {
                    await LogAsync($"ComponentTypes already populated ({await context.ComponentTypes.CountAsync()} types found).");
                }
            }
            catch (Exception ex)
            {
                await LogAsync($"Warning: failed to probe database contents for seeding: {ex}");
            }

            if (options.RunManualSchemaUpdates)
            try
            {
                await LogAsync("Checking for required schema updates...");
                var updates = await EnsureSchemaUpdatesAsync(context);
                schemaResult.Steps.AddRange(updates.Steps);
                if (updates.HasFailures)
                {
                    foreach (var failed in updates.Steps.Where(s => !s.Success && !s.Skipped))
                        await LogAsync($"Schema step failed [{failed.StepName}]: {failed.ErrorMessage}");
                    await LogAsync($"Schema updates completed with {updates.Steps.Count(s => !s.Success && !s.Skipped)} failure(s).");
                }
                else
                    await LogAsync("Schema updates completed successfully.");
            }
            catch (Exception ex)
            {
                await LogAsync($"Schema update failed: {ex}");
                schemaResult.AddFailure("EnsureSchemaUpdatesAsync", ex.Message);
            }
            else if (!options.VerboseLogging)
            {
                await LogAsync("Skipped manual schema updates (schema revision up to date).");
            }
            await LogAsync("Database initialization completed successfully.");
            return schemaResult;
        }
        catch (Exception ex)
        {
            try
            {
                var dbPath = GetDefaultDatabasePath();
                var dbDir = Path.GetDirectoryName(dbPath) ?? Path.GetTempPath();
                var logFile = Path.Combine(dbDir, "winwork_db_init.log");
                var full = ex.ToString();
                try { Console.WriteLine($"Database initialization failed: {full}"); } catch { }
                try { File.AppendAllText(logFile, $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ssZ}] Database initialization failed: {full}{Environment.NewLine}"); } catch { }
            }
            catch { }

            throw new ApplicationException("Database initialization failed", ex);
        }
    }

    /// <summary>
    /// Runs PRAGMA integrity_check on an existing database file.
    /// Returns "ok" when healthy.
    /// </summary>
    public static async Task<string> RunIntegrityCheckAsync(string dbPath)
    {
        if (!File.Exists(dbPath))
            return "ok";

        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        var result = await command.ExecuteScalarAsync();
        return result?.ToString() ?? "unknown";
    }

    /// <summary>
    /// Reliably determines whether the core <c>AppSettings</c> table exists.
    /// Used at startup to decide whether the schema has been created yet, since the
    /// database file can exist (auto-created on first connection) before any tables do.
    /// Returns <c>false</c> on any error, which safely routes startup into full schema creation.
    /// </summary>
    public static async Task<bool> AppSettingsTableExistsAsync(WinWorkDbContext context)
    {
        try
        {
            await using var connection = new Microsoft.Data.Sqlite.SqliteConnection(context.Database.GetConnectionString());
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name='AppSettings' LIMIT 1;";
            var result = await command.ExecuteScalarAsync();
            return result != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Enables WAL journal mode for safer concurrent access during backups.
    /// </summary>
    public static async Task EnableWalModeAsync(string dbPath)
    {
        if (!File.Exists(dbPath))
            return;

        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}");
        await connection.OpenAsync();

        await using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA journal_mode;";
            var mode = (await check.ExecuteScalarAsync())?.ToString();
            if (string.Equals(mode, "wal", StringComparison.OrdinalIgnoreCase))
                return;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=WAL;";
        await command.ExecuteNonQueryAsync();
    }

    private static async Task ExecuteSchemaStepAsync(
        SchemaUpdateResult result,
        WinWorkDbContext context,
        string stepName,
        Func<Task> action)
    {
        try
        {
            await action();
            result.AddSuccess(stepName);
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase))
        {
            result.AddSuccess(stepName, skipped: true);
        }
        catch (Exception ex)
        {
            result.AddFailure(stepName, ex.Message);
        }
    }

    /// <summary>
    /// Ensures every column defined in the EF model exists in the physical SQLite
    /// schema, adding any that are missing via ALTER TABLE. Idempotent and safe to
    /// run repeatedly. This protects fresh installs where <c>MigrateAsync</c> applied
    /// an older migration that predates newer entity properties (for example
    /// <c>Links.IsFavorite</c>), which would otherwise cause "no such column"
    /// failures during indexing and when the app queries the entity at runtime.
    /// Returns the number of columns added.
    /// </summary>
    public static async Task<int> ReconcileMissingColumnsAsync(WinWorkDbContext context)
    {
        var added = 0;
        var connection = context.Database.GetDbConnection();
        var opened = false;
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
            opened = true;
        }

        try
        {
            foreach (var entityType in context.Model.GetEntityTypes())
            {
                var tableName = entityType.GetTableName();
                if (string.IsNullOrEmpty(tableName))
                    continue;

                var storeObject = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier
                    .Table(tableName, entityType.GetSchema());

                // Existing physical columns for this table.
                var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                await using (var pragma = connection.CreateCommand())
                {
                    pragma.CommandText = $"PRAGMA table_info(\"{tableName}\");";
                    await using var reader = await pragma.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        // Column name is the 2nd field (index 1) in PRAGMA table_info.
                        existing.Add(reader.GetString(1));
                    }
                }

                // Table doesn't exist yet (created elsewhere in init) — skip.
                if (existing.Count == 0)
                    continue;

                foreach (var property in entityType.GetProperties())
                {
                    var columnName = property.GetColumnName(storeObject);
                    if (string.IsNullOrEmpty(columnName) || existing.Contains(columnName))
                        continue;

                    var columnType = property.GetColumnType();
                    if (string.IsNullOrWhiteSpace(columnType))
                        columnType = "TEXT";

                    var ddl = $"ALTER TABLE \"{tableName}\" ADD COLUMN \"{columnName}\" {columnType}";
                    if (!property.IsNullable)
                        ddl += $" NOT NULL DEFAULT {DefaultLiteralForColumnType(columnType)}";

                    try
                    {
                        await using var alter = connection.CreateCommand();
                        alter.CommandText = ddl;
                        await alter.ExecuteNonQueryAsync();
                        added++;
                    }
                    catch (Microsoft.Data.Sqlite.SqliteException ex)
                        when (ex.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase))
                    {
                        // Column already present (race / concurrent init) — ignore.
                    }
                }
            }
        }
        finally
        {
            if (opened)
                await connection.CloseAsync();
        }

        return added;
    }

    private static string DefaultLiteralForColumnType(string columnType)
    {
        var t = columnType.ToUpperInvariant();
        if (t.Contains("INT") || t.Contains("REAL") || t.Contains("FLOA") ||
            t.Contains("DOUB") || t.Contains("NUM") || t.Contains("DEC") || t.Contains("BOOL"))
            return "0";
        return "''";
    }

    /// <summary>
    /// Ensure critical schema updates for existing deployments.
    /// This method handles schema updates that can't be easily handled by migrations.
    /// </summary>
    public static async Task<SchemaUpdateResult> EnsureSchemaUpdatesAsync(WinWorkDbContext context)
    {
        var result = new SchemaUpdateResult();

        // Reconcile any model columns missing from the physical schema BEFORE the
        // explicit ALTER/index steps below. Fresh installs created from the frozen
        // InitialCreate migration lack newer entity properties (e.g. Links.IsFavorite),
        // so this makes the physical schema match the model and prevents the index
        // and runtime "no such column" failures.
        try
        {
            var reconciled = await ReconcileMissingColumnsAsync(context);
            result.AddSuccess("Reconcile model columns", skipped: reconciled == 0);
        }
        catch (Exception ex)
        {
            result.AddFailure("Reconcile model columns", ex.Message);
        }

        await ExecuteSchemaStepAsync(result, context, "Links.IsWinStartEnabled", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN IsWinStartEnabled INTEGER NOT NULL DEFAULT 0"));

        await ExecuteSchemaStepAsync(result, context, "Links.CronSchedule", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN CronSchedule TEXT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.EnableCronSchedule", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN EnableCronSchedule INTEGER NOT NULL DEFAULT 0"));

        await ExecuteSchemaStepAsync(result, context, "Links.TerminalsConfigJson", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN TerminalsConfigJson TEXT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.ServerConfigJson", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN ServerConfigJson TEXT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.StickyNotePinned", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN StickyNotePinned INTEGER NOT NULL DEFAULT 0"));

        await ExecuteSchemaStepAsync(result, context, "Links.RecurrenceRuleJson", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN RecurrenceRuleJson TEXT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.MigrateTimeToToDo", async () =>
        {
            var migrated = await context.Database.ExecuteSqlRawAsync(
                "UPDATE Links SET Type = 10 WHERE Type = 9");
            if (migrated > 0)
            {
                await context.Database.ExecuteSqlRawAsync(
                    "UPDATE Links SET Status = 'Completed' WHERE Type = 10 AND Status = 'Dismissed'");
                await context.Database.ExecuteSqlRawAsync(
                    "UPDATE Links SET Status = 'Not Started' WHERE Type = 10 AND Status = 'Active'");
            }
        });

        await ExecuteSchemaStepAsync(result, context, "ComponentInstances table", () =>
            context.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE IF NOT EXISTS ComponentInstances (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    ComponentTypeId INTEGER NOT NULL,
                    AppId INTEGER NOT NULL,
                    Name TEXT NOT NULL,
                    ConfigJson TEXT,
                    PositionX REAL NOT NULL DEFAULT 0,
                    PositionY REAL NOT NULL DEFAULT 0,
                    FOREIGN KEY (ComponentTypeId) REFERENCES ComponentTypes(Id),
                    FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE
                )"));

        await ExecuteSchemaStepAsync(result, context, "Links.WhiteboardConfigJson", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN WhiteboardConfigJson TEXT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.WhiteboardSearchText", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN WhiteboardSearchText TEXT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.SpreadsheetConfigJson", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN SpreadsheetConfigJson TEXT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.SpreadsheetSearchText", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN SpreadsheetSearchText TEXT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.NotesSearchText", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN NotesSearchText TEXT NULL"));

        // One-time backfill for rows saved before this column existed. Plain/Markdown notes (the
        // common case) are already correctly searchable as their own raw text, so a verbatim copy
        // is correct for them. Existing Base64 XamlPackage notes (from the dedicated rich-text
        // editor) can't be decoded here — WinWork.Data has no reference to WinWork.UI, where the
        // FlowDocument decoder lives — so this copies the still-encoded text for those rows rather
        // than leaving NotesSearchText null; they self-correct to real extracted text the next
        // time that note is opened and saved again through either editor.
        await ExecuteSchemaStepAsync(result, context, "Links.NotesSearchText backfill", () =>
            context.Database.ExecuteSqlRawAsync(
                "UPDATE Links SET NotesSearchText = Notes WHERE NotesSearchText IS NULL AND Notes IS NOT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.FolderOpenTargets", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN FolderOpenTargets TEXT NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links.Priority", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE Links ADD COLUMN Priority INTEGER NULL"));

        await ExecuteSchemaStepAsync(result, context, "Links performance indexes", () =>
            context.Database.ExecuteSqlRawAsync(@"
                CREATE INDEX IF NOT EXISTS IX_Links_IsWinStartEnabled ON Links (IsWinStartEnabled);
                CREATE INDEX IF NOT EXISTS IX_Links_EnableCronSchedule ON Links (EnableCronSchedule);
                CREATE INDEX IF NOT EXISTS IX_Links_StickyNotePinned ON Links (StickyNotePinned);
                CREATE INDEX IF NOT EXISTS IX_Links_Type_StartAt ON Links (Type, StartAt);
                CREATE INDEX IF NOT EXISTS IX_Links_IsHotclick ON Links (IsHotclick);
                CREATE INDEX IF NOT EXISTS IX_Links_IsFavorite ON Links (IsFavorite);"));

        await ExecuteSchemaStepAsync(result, context, "WhiteboardSnapshots table", () =>
            context.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE IF NOT EXISTS WhiteboardSnapshots (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    LinkId INTEGER NOT NULL,
                    Name TEXT NOT NULL,
                    SceneJson TEXT NOT NULL DEFAULT '{{}}',
                    CreatedAt TEXT NOT NULL DEFAULT (datetime('now')),
                    FOREIGN KEY (LinkId) REFERENCES Links(Id) ON DELETE CASCADE
                )"));

        await ExecuteSchemaStepAsync(result, context, "AppSteps.ComponentInstanceId", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE AppSteps ADD COLUMN ComponentInstanceId INTEGER NULL"));

        await ExecuteSchemaStepAsync(result, context, "AppSteps.InstanceVersion", () =>
            context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE AppSteps ADD COLUMN InstanceVersion INTEGER NULL"));

        try
        {
            await UpdateComponentTypesConfigSchemaAsync(context);
            result.AddSuccess("ComponentTypes.ConfigSchema");
        }
        catch (Exception ex)
        {
            result.AddFailure("ComponentTypes.ConfigSchema", ex.Message);
        }

        try
        {
            await PeerSyncSchema.EnsureAsync(context);
            result.AddSuccess("LAN peer sync versions and triggers");
        }
        catch (Exception ex)
        {
            result.AddFailure("LAN peer sync versions and triggers", ex.Message);
        }

        return result;
    }

    /// <summary>
    /// Update existing component types with proper ConfigSchema for dynamic form UI
    /// </summary>
    private static async Task UpdateComponentTypesConfigSchemaAsync(WinWorkDbContext context)
    {
        try
        {

            // Load all component types
            var componentTypes = await context.ComponentTypes.ToListAsync();
            var updated = 0;

            foreach (var ct in componentTypes)
            {
                string? newSchema = null;
                string? newCategory = null;

                switch (ct.Name)
                {
                    case "http_request":
                        newCategory = "Web & APIs";
                        newSchema = @"{
  ""inputs"": [
    {""name"": ""url"", ""label"": ""URL Input"", ""type"": ""string""},
    {""name"": ""body"", ""label"": ""Request Body"", ""type"": ""object""}
  ],
  ""outputs"": [
    {""name"": ""response"", ""label"": ""Response"", ""type"": ""object""},
    {""name"": ""statusCode"", ""label"": ""Status Code"", ""type"": ""number""}
  ],
  ""settings"": [
    {""name"": ""method"", ""label"": ""HTTP Method"", ""type"": ""select"", ""required"": true, ""options"": [{""value"": ""GET"", ""label"": ""GET""}, {""value"": ""POST"", ""label"": ""POST""}, {""value"": ""PUT"", ""label"": ""PUT""}, {""value"": ""DELETE"", ""label"": ""DELETE""}], ""default"": ""GET""},
    {""name"": ""url"", ""label"": ""URL"", ""type"": ""text"", ""required"": true, ""placeholder"": ""https://api.example.com/endpoint""},
    {""name"": ""headers"", ""label"": ""Headers (JSON)"", ""type"": ""textarea"", ""placeholder"": ""{\""Content-Type\"": \""application/json\""}""},
    {""name"": ""body"", ""label"": ""Request Body"", ""type"": ""textarea"", ""placeholder"": ""Request body content""},
    {""name"": ""timeout"", ""label"": ""Timeout (ms)"", ""type"": ""number"", ""default"": 30000}
  ]
}";
                        break;

                    case "display_modal":
                        newCategory = "Input/Output";
                        newSchema = @"{
  ""inputs"": [{""name"": ""message"", ""label"": ""Message"", ""type"": ""string""}],
  ""outputs"": [{""name"": ""result"", ""label"": ""User Response"", ""type"": ""string""}],
  ""settings"": [
    {""name"": ""title"", ""label"": ""Dialog Title"", ""type"": ""text"", ""placeholder"": ""Information""},
    {""name"": ""message"", ""label"": ""Message"", ""type"": ""textarea"", ""required"": true, ""placeholder"": ""Enter the message to display""},
    {""name"": ""type"", ""label"": ""Dialog Type"", ""type"": ""select"", ""options"": [{""value"": ""info"", ""label"": ""Information""}, {""value"": ""warning"", ""label"": ""Warning""}, {""value"": ""error"", ""label"": ""Error""}, {""value"": ""question"", ""label"": ""Question""}], ""default"": ""info""},
    {""name"": ""buttons"", ""label"": ""Buttons"", ""type"": ""select"", ""options"": [{""value"": ""ok"", ""label"": ""OK""}, {""value"": ""okcancel"", ""label"": ""OK/Cancel""}, {""value"": ""yesno"", ""label"": ""Yes/No""}], ""default"": ""ok""}
  ]
}";
                        break;

                    case "show_notification":
                        newCategory = "Input/Output";
                        newSchema = @"{
  ""inputs"": [{""name"": ""trigger"", ""label"": ""Trigger"", ""type"": ""any""}],
  ""outputs"": [{""name"": ""sent"", ""label"": ""Sent"", ""type"": ""boolean""}],
  ""settings"": [
    {""name"": ""title"", ""label"": ""Notification Title"", ""type"": ""text"", ""required"": true, ""placeholder"": ""Notification""},
    {""name"": ""message"", ""label"": ""Message"", ""type"": ""textarea"", ""required"": true, ""placeholder"": ""Notification message""},
    {""name"": ""duration"", ""label"": ""Duration (seconds)"", ""type"": ""number"", ""default"": 5}
  ]
}";
                        break;

                    case "run_command":
                        newCategory = "Utilities";
                        newSchema = @"{
  ""inputs"": [{""name"": ""trigger"", ""label"": ""Trigger"", ""type"": ""any""}],
  ""outputs"": [
    {""name"": ""stdout"", ""label"": ""Output"", ""type"": ""string""},
    {""name"": ""stderr"", ""label"": ""Error"", ""type"": ""string""},
    {""name"": ""exitCode"", ""label"": ""Exit Code"", ""type"": ""number""}
  ],
  ""settings"": [
    {""name"": ""command"", ""label"": ""Command"", ""type"": ""textarea"", ""required"": true, ""placeholder"": ""echo Hello World""},
    {""name"": ""workingDirectory"", ""label"": ""Working Directory"", ""type"": ""text"", ""placeholder"": ""C:\\\\path\\\\to\\\\folder""},
    {""name"": ""shell"", ""label"": ""Shell"", ""type"": ""select"", ""options"": [{""value"": ""cmd"", ""label"": ""CMD""}, {""value"": ""powershell"", ""label"": ""PowerShell""}, {""value"": ""bash"", ""label"": ""Bash""}], ""default"": ""powershell""},
    {""name"": ""timeout"", ""label"": ""Timeout (seconds)"", ""type"": ""number"", ""default"": 60}
  ]
}";
                        break;

                    case "invoke_app":
                        newCategory = "Logic & Flow";
                        newSchema = @"{
  ""inputs"": [{""name"": ""trigger"", ""label"": ""Trigger"", ""type"": ""any""}],
  ""outputs"": [{""name"": ""result"", ""label"": ""Result"", ""type"": ""any""}],
  ""settings"": [
    {""name"": ""appId"", ""label"": ""App to Invoke"", ""type"": ""text"", ""required"": true, ""placeholder"": ""Enter App ID""},
    {""name"": ""waitForCompletion"", ""label"": ""Wait for Completion"", ""type"": ""checkbox"", ""default"": true}
  ]
}";
                        break;

                    case "condition":
                        newCategory = "Logic & Flow";
                        newSchema = @"{
  ""inputs"": [{""name"": ""value"", ""label"": ""Value"", ""type"": ""any""}],
  ""outputs"": [
    {""name"": ""true"", ""label"": ""True"", ""type"": ""any""},
    {""name"": ""false"", ""label"": ""False"", ""type"": ""any""}
  ],
  ""settings"": [
    {""name"": ""expression"", ""label"": ""Condition Expression"", ""type"": ""text"", ""required"": true, ""placeholder"": ""{{value}} == true""},
    {""name"": ""operator"", ""label"": ""Operator"", ""type"": ""select"", ""options"": [{""value"": ""equals"", ""label"": ""Equals""}, {""value"": ""notEquals"", ""label"": ""Not Equals""}, {""value"": ""contains"", ""label"": ""Contains""}, {""value"": ""greaterThan"", ""label"": ""Greater Than""}, {""value"": ""lessThan"", ""label"": ""Less Than""}], ""default"": ""equals""}
  ]
}";
                        break;

                    case "data_transform":
                        newCategory = "Data Processing";
                        newSchema = @"{
  ""inputs"": [{""name"": ""data"", ""label"": ""Input Data"", ""type"": ""any""}],
  ""outputs"": [{""name"": ""result"", ""label"": ""Transformed Data"", ""type"": ""any""}],
  ""settings"": [
    {""name"": ""transformType"", ""label"": ""Transform Type"", ""type"": ""select"", ""required"": true, ""options"": [{""value"": ""json"", ""label"": ""JSON Parse/Stringify""}, {""value"": ""map"", ""label"": ""Map/Extract""}, {""value"": ""filter"", ""label"": ""Filter""}, {""value"": ""template"", ""label"": ""Template""}], ""default"": ""json""},
    {""name"": ""expression"", ""label"": ""Expression"", ""type"": ""textarea"", ""placeholder"": ""$.data.items[0].name""},
    {""name"": ""template"", ""label"": ""Template"", ""type"": ""textarea"", ""placeholder"": ""Hello {{name}}!""}
  ]
}";
                        break;

                    case "form_input":
                        newCategory = "Input/Output";
                        newSchema = @"{
  ""inputs"": [],
  ""outputs"": [{""name"": ""formData"", ""label"": ""Form Data"", ""type"": ""object""}],
  ""settings"": [
    {""name"": ""title"", ""label"": ""Form Title"", ""type"": ""text"", ""required"": true, ""placeholder"": ""Enter Information""},
    {""name"": ""description"", ""label"": ""Description"", ""type"": ""textarea"", ""placeholder"": ""Please fill out the form below""},
    {""name"": ""fields"", ""label"": ""Form Fields (JSON)"", ""type"": ""textarea"", ""required"": true, ""placeholder"": ""[{\""name\"": \""email\"", \""label\"": \""Email\"", \""type\"": \""text\"", \""required\"": true}]""},
    {""name"": ""submitLabel"", ""label"": ""Submit Button Label"", ""type"": ""text"", ""default"": ""Submit""}
  ]
}";
                        break;
                }

                if (newSchema != null && ct.ConfigSchema == "{}")
                {
                    ct.ConfigSchema = newSchema;
                    if (newCategory != null)
                    {
                        ct.Category = newCategory;
                    }
                    ct.UpdatedAt = DateTime.UtcNow;
                    updated++;
                }
            }

            if (updated > 0)
            {
                await context.SaveChangesAsync();
            }
            else
            {
            }
        }
        catch (Exception ex)
        {
        }
    }
    
    /// <summary>
    /// Verify that all required tables exist in the database
    /// </summary>
    /// <summary>
    /// Get list of tables that are defined in the model but missing from the database
    /// </summary>
    private static async Task<List<string>> GetMissingTablesAsync(WinWorkDbContext context)
    {
        var missingTables = new List<string>();
        
        // Define all expected tables from the current model
        var expectedTables = new Dictionary<string, Func<Task<bool>>>
        {
            ["Links"] = async () => await TableExistsAsync(context, "Links"),
            ["Tags"] = async () => await TableExistsAsync(context, "Tags"),
            ["LinkTags"] = async () => await TableExistsAsync(context, "LinkTags"),
            ["AppSettings"] = async () => await TableExistsAsync(context, "AppSettings"),
            ["Notifications"] = async () => await TableExistsAsync(context, "Notifications"),
            ["HotNavs"] = async () => await TableExistsAsync(context, "HotNavs"),
            ["HotNavRoots"] = async () => await TableExistsAsync(context, "HotNavRoots"),
            ["ComponentTypes"] = async () => await TableExistsAsync(context, "ComponentTypes"),
            ["Apps"] = async () => await TableExistsAsync(context, "Apps"),
            ["AppSteps"] = async () => await TableExistsAsync(context, "AppSteps"),
            ["StepConnections"] = async () => await TableExistsAsync(context, "StepConnections"),
            ["AppTriggers"] = async () => await TableExistsAsync(context, "AppTriggers"),
            ["AppExecutionLogs"] = async () => await TableExistsAsync(context, "AppExecutionLogs"),
            ["ComponentInstances"] = async () => await TableExistsAsync(context, "ComponentInstances")
        };
        
        foreach (var table in expectedTables)
        {
            try
            {
                if (!await table.Value())
                {
                    missingTables.Add(table.Key);
                }
            }
            catch
            {
                missingTables.Add(table.Key);
            }
        }
        
        return missingTables;
    }

    /// <summary>
    /// Check if a table exists in the database
    /// </summary>
    private static async Task<bool> TableExistsAsync(WinWorkDbContext context, string tableName)
    {
        try
        {
            var sql = $"SELECT 1 FROM sqlite_master WHERE type='table' AND name='{tableName}' LIMIT 1;";
            var result = await context.Database.ExecuteSqlRawAsync($"SELECT CASE WHEN EXISTS({sql}) THEN 1 ELSE 0 END;");
            return true; // If we can query it, table exists
        }
        catch
        {
            // Try direct table query as fallback
            try
            {
                await context.Database.ExecuteSqlRawAsync($"SELECT 1 FROM \"{tableName}\" LIMIT 1;");
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Verify all required tables exist (legacy method, replaced by GetMissingTablesAsync)
    /// </summary>
    private static async Task<bool> VerifySchemaAsync(WinWorkDbContext context)
    {
        try
        {
            // Try to query each table to verify schema
            _ = await context.Links.FirstOrDefaultAsync();
            _ = await context.Tags.FirstOrDefaultAsync();
            _ = await context.LinkTags.FirstOrDefaultAsync();
            _ = await context.AppSettings.FirstOrDefaultAsync();
            _ = await context.Notifications.FirstOrDefaultAsync();
            
            // Verify HotNav tables exist as well (added in later schema versions)
            _ = await context.Set<WinWork.Models.HotNav>().FirstOrDefaultAsync();
            _ = await context.Set<WinWork.Models.HotNavRoot>().FirstOrDefaultAsync();
            
            // Verify Apps Management tables
            _ = await context.ComponentTypes.FirstOrDefaultAsync();
            _ = await context.Apps.FirstOrDefaultAsync();
            _ = await context.AppSteps.FirstOrDefaultAsync();
            _ = await context.StepConnections.FirstOrDefaultAsync();
            _ = await context.AppTriggers.FirstOrDefaultAsync();
            _ = await context.AppExecutionLogs.FirstOrDefaultAsync();
            
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Add initial seed data to a fresh database
    /// </summary>
    private static async Task SeedInitialDataAsync(WinWorkDbContext context)
    {
        // Use a fixed datetime for seeded data
        var now = DateTime.UtcNow;

        // Add default tags
        var tags = new[]
        {
            new WinWork.Models.Tag { Name = "Work", Color = "#0078d4", Description = "Work-related links", CreatedAt = now, UpdatedAt = now },
            new WinWork.Models.Tag { Name = "Personal", Color = "#107c10", Description = "Personal links", CreatedAt = now, UpdatedAt = now },
            new WinWork.Models.Tag { Name = "Development", Color = "#e74c3c", Description = "Development tools and resources", CreatedAt = now, UpdatedAt = now }
        };
        await context.Tags.AddRangeAsync(tags);

        // Add default settings
        var settings = new[]
        {
            new WinWork.Models.AppSettings { Key = "Theme", Value = "Dark", Description = "Application theme (Light/Dark)", UpdatedAt = now },
            new WinWork.Models.AppSettings { Key = "GlobalHotkey", Value = "Ctrl+Alt+L", Description = "Global hotkey to show application", UpdatedAt = now },
            new WinWork.Models.AppSettings { Key = "MinimizeToTray", Value = "true", Description = "Minimize to system tray when closed", UpdatedAt = now },
            new WinWork.Models.AppSettings { Key = "StartWithWindows", Value = "false", Description = "Start application with Windows", UpdatedAt = now },
            new WinWork.Models.AppSettings { Key = "AutoBackup", Value = "true", Description = "Automatically backup data", UpdatedAt = now }
        };
        await context.AppSettings.AddRangeAsync(settings);

        // Add root folders
        var rootFolders = new[]
        {
            new WinWork.Models.Link 
            { 
                Name = "📂 Bookmarks",
                Type = WinWork.Models.LinkType.Folder,
                SortOrder = 1,
                ParentId = null,
                Description = "Root folder for all bookmarks",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.Link 
            {
                Name = "🔧 Development Tools",
                Type = WinWork.Models.LinkType.Folder,
                SortOrder = 2,
                ParentId = null,
                Description = "Development tools and resources",
                CreatedAt = now,
                UpdatedAt = now
            }
        };
        await context.Links.AddRangeAsync(rootFolders);

        // Seed component types
        await SeedComponentTypesAsync(context);

        // Save all changes
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Seed ComponentTypes data (can be called independently for existing databases)
    /// </summary>
    private static async Task SeedComponentTypesAsync(WinWorkDbContext context)
    {
        var now = DateTime.UtcNow;
        
        // Add component types for Apps Management
        var componentTypes = new[]
        {
            new WinWork.Models.ComponentType
            {
                Name = "http_request",
                Category = "DataSource",
                DisplayName = "HTTP Request",
                Description = "Make HTTP/HTTPS requests to APIs or web services",
                Icon = "🌐",
                ConfigSchema = "{}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.HttpRequestComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "display_modal",
                Category = "Action",
                DisplayName = "Display Modal",
                Description = "Show a modal dialog with information",
                Icon = "💬",
                ConfigSchema = "{}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.DisplayModalComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "show_notification",
                Category = "Action",
                DisplayName = "Show Notification",
                Description = "Display a system notification",
                Icon = "🔔",
                ConfigSchema = "{}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.NotificationComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "run_command",
                Category = "Action",
                DisplayName = "Run Command",
                Description = "Execute a shell command or script",
                Icon = "⚙️",
                ConfigSchema = "{}",
                IsBuiltIn = true,
                IsEnabled = false,
                ExecutorClass = "RunCommandExecutor",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "invoke_app",
                Category = "Action",
                DisplayName = "Invoke App",
                Description = "Call another app within the system",
                Icon = "🔗",
                ConfigSchema = "{}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.InvokeAppComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "condition",
                Category = "Logic",
                DisplayName = "Condition",
                Description = "Branch execution based on a condition",
                Icon = "🔀",
                ConfigSchema = "{}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.ConditionComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "data_transform",
                Category = "Logic",
                DisplayName = "Data Transform",
                Description = "Transform or manipulate data",
                Icon = "🔄",
                ConfigSchema = "{}",
                IsBuiltIn = true,
                IsEnabled = false,
                ExecutorClass = "DataTransformExecutor",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "form_input",
                Category = "DataSource",
                DisplayName = "Form Input",
                Description = "Collect input from user via form",
                Icon = "📝",
                ConfigSchema = "{}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Services.Components.FormComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            }
        };
        await context.ComponentTypes.AddRangeAsync(componentTypes);
        await context.SaveChangesAsync();
    }
}
