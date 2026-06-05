using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore.Diagnostics;
using WinWork.Data.Repositories;

namespace WinWork.Data;

/// <summary>
/// Database configuration and setup
/// </summary>
public static class DatabaseConfiguration
{
    /// <summary>
    /// Default database file name
    /// </summary>
    public const string DefaultDatabaseFileName = "winwork.db";

    /// <summary>
    /// Configuration file name for database path override
    /// </summary>
    private const string DatabaseConfigFileName = "database.config";

    /// <summary>
    /// Gets the database configuration file path
    /// </summary>
    private static string GetDatabaseConfigPath()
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
                    Console.WriteLine($"Using custom database path: {customPath}");
                    return customPath;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to read custom database path: {ex.Message}");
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
            Console.WriteLine($"Database path configured: {customPath}");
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
            Console.WriteLine($"AppData path: {appDataPath}");
            
            var appFolder = Path.Combine(appDataPath, "WinWork");
            Console.WriteLine($"App folder path: {appFolder}");
            
            // Ensure directory exists with proper permissions
            if (!Directory.Exists(appFolder))
            {
                Console.WriteLine($"Creating application directory: {appFolder}");
                Directory.CreateDirectory(appFolder);
            }
            
            var dbPath = Path.Combine(appFolder, DefaultDatabaseFileName);
            Console.WriteLine($"Database path: {dbPath}");
            
            return dbPath;
        }
        catch (Exception ex)
        {
            throw new ApplicationException($"Failed to create database directory: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Configure Entity Framework services
    /// </summary>
    public static IServiceCollection AddWinWorkDatabase(this IServiceCollection services, string? connectionString = null)
    {
        connectionString ??= $"Data Source={GetDatabasePath()};Mode=ReadWriteCreate;Cache=Shared;Pooling=True";
        
        // Register DbContext
        services.AddDbContext<WinWorkDbContext>(options =>
        {
            options.UseSqlite(connectionString, sqliteOptions =>
            {
                sqliteOptions.CommandTimeout(30); // 30 second timeout
            });
            options.ConfigureWarnings(w => w.Log(RelationalEventId.PendingModelChangesWarning));

#if DEBUG
            options.EnableSensitiveDataLogging();
            options.LogTo(Console.WriteLine, LogLevel.Information);
#endif
        }, ServiceLifetime.Scoped);

        // Register DbContextFactory for services that need to create their own DbContext instances
        // This is important for multi-threaded scenarios and background services
        services.AddDbContextFactory<WinWorkDbContext>(options =>
        {
            options.UseSqlite(connectionString, sqliteOptions =>
            {
                sqliteOptions.CommandTimeout(30); // 30 second timeout
            });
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

        return services;
    }

    /// <summary>
    /// Initialize the database, ensuring it exists and has the correct schema
    /// </summary>
    public static async Task InitializeDatabaseAsync(WinWorkDbContext context)
    {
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
            await LogAsync($"Database path: {dbPath}");
            await LogAsync($"Database directory exists: {Directory.Exists(Path.GetDirectoryName(dbPath))}");
            await LogAsync($"Database file exists: {File.Exists(dbPath)}");

            // First check if database exists and is accessible
            await LogAsync("Checking database connection...");
            bool dbExists = await context.Database.CanConnectAsync();
            await LogAsync($"Can connect to database: {dbExists}");

            // Enable WAL mode for better concurrency
            await LogAsync("Enabling WAL mode for better concurrency...");
            try
            {
                var connection = context.Database.GetDbConnection();
                await connection.OpenAsync();
                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA journal_mode=WAL;";
                var result = await command.ExecuteScalarAsync();
                await LogAsync($"WAL mode result: {result}");
                await connection.CloseAsync();
            }
            catch (Exception walEx)
            {
                await LogAsync($"WARNING: Failed to enable WAL mode: {walEx.Message}");
            }

            // Use migrations to bring database up-to-date without destructive operations
            await LogAsync("Checking migrations available in assembly...");
            try
            {
                var allMigrations = context.Database.GetMigrations();
                var pending = context.Database.GetPendingMigrations();
                await LogAsync($"All migrations: {string.Join(", ", allMigrations)}");
                await LogAsync($"Pending migrations: {string.Join(", ", pending)}");
            }
            catch (Exception ex)
            {
                await LogAsync($"Warning: failed to enumerate migrations: {ex.ToString()}");
            }

            await LogAsync("Applying pending migrations (if any)...");

            // Acquire a short file-based exclusive lock to avoid multiple app instances
            // trying to apply migrations concurrently on the same DB file. This is a
            // soft lock used only during startup migration application.
            var lockPath = Path.Combine(dbDir, "winwork_migrate.lock");
            const int maxAttempts = 6;
            const int delayMs = 2000;
            var migrated = false;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                FileStream? lockFs = null;
                try
                {
                    // Ensure directory exists
                    if (!Directory.Exists(dbDir)) Directory.CreateDirectory(dbDir);

                    lockFs = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                    await LogAsync($"Acquired migration lock (attempt {attempt}). Running MigrateAsync...");

                    // Run migrations non-destructively. If migrations fail, we log and continue
                    // so the user does not lose data. However, failures here should be investigated.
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
                    await LogAsync($"Warning: failed to apply migrations on attempt {attempt}: {ex.ToString()}");
                    // Don't throw here — we prefer the app to try to continue without data loss.
                    break;
                }
                finally
                {
                    try { lockFs?.Dispose(); } catch { }
                }
            }

            if (!migrated)
            {
                await LogAsync("Migrations were not applied (lock contention or error). Continuing startup without destructive changes.");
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

            // Ensure SyncTrackingEntries table exists for sync mode
            try
            {
                await context.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS SyncTrackingEntries (
                        Id INTEGER NOT NULL CONSTRAINT PK_SyncTrackingEntries PRIMARY KEY AUTOINCREMENT,
                        EntityType TEXT NOT NULL,
                        LocalId INTEGER NOT NULL,
                        ServerId INTEGER NULL,
                        Status INTEGER NOT NULL DEFAULT 1,
                        ServerSyncVersion INTEGER NOT NULL DEFAULT 0,
                        LastPushedAt TEXT NULL,
                        LastPulledAt TEXT NULL,
                        LocalModifiedAt TEXT NULL,
                        ConflictServerData TEXT NULL,
                        ConflictLocalData TEXT NULL,
                        ConflictAction TEXT NULL,
                        PendingAction TEXT NOT NULL DEFAULT 'create',
                        IsDeleted INTEGER NOT NULL DEFAULT 0
                    );
                    CREATE UNIQUE INDEX IF NOT EXISTS IX_SyncTrackingEntries_EntityType_LocalId 
                        ON SyncTrackingEntries (EntityType, LocalId);
                    CREATE INDEX IF NOT EXISTS IX_SyncTrackingEntries_Status 
                        ON SyncTrackingEntries (Status);
                    CREATE INDEX IF NOT EXISTS IX_SyncTrackingEntries_EntityType_Status 
                        ON SyncTrackingEntries (EntityType, Status);
                ");
                await LogAsync("SyncTrackingEntries table ensured.");
            }
            catch (Exception ensureEx)
            {
                await LogAsync($"Warning: failed to ensure SyncTrackingEntries table: {ensureEx}");
            }

            // Verify schema — if migrations did not create the tables, we need to generate
            // and execute the create script for missing tables.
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

            // Optionally seed initial data only when key tables are empty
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
                    // Check if new components need to be added (for upgrades)
                    await SeedMissingComponentTypesAsync(context);
                }
                
                // Smart seed: Check if Apps table exists but has no sample apps (for new or existing databases)
                var anySampleApps = await context.Apps.AnyAsync(a => 
                    a.Name.StartsWith("Learn:") || 
                    a.Name.StartsWith("Sample:") ||
                    a.Name == "Weather Checker" ||
                    a.Name == "Math Calculator");
                    
                if (!anySampleApps && anyComponentTypes)
                {
                    await LogAsync("No sample apps found; seeding educational sample apps...");
                    await SeedSampleAppsAsync(context);
                    await LogAsync("Sample apps seeded successfully.");
                }
                else if (!anyComponentTypes)
                {
                    await LogAsync("Skipping sample apps (component types not yet seeded).");
                }
                else
                {
                    await LogAsync($"Sample apps already exist ({await context.Apps.CountAsync(a => a.Name.StartsWith("Learn:") || a.Name.StartsWith("Sample:"))} found).");
                }
            }
            catch (Exception ex)
            {
                await LogAsync($"Warning: failed to probe database contents for seeding: {ex.ToString()}");
            }
            // Ensure critical schema updates for existing deployments
            try
            {
                await LogAsync("Checking for required schema updates...");
                await EnsureSchemaUpdatesAsync(context);
                await LogAsync("Schema updates completed successfully.");
            }
            catch (Exception ex)
            {
                await LogAsync($"Warning: Schema update failed: {ex.ToString()}");
                // Don't throw here - prefer app to continue with potentially missing columns
            }
            await LogAsync("Database initialization completed successfully.");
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
    /// Ensure critical schema updates for existing deployments
    /// This method handles schema updates that can't be easily handled by migrations
    /// </summary>
    private static async Task EnsureSchemaUpdatesAsync(WinWorkDbContext context)
    {
        try
        {
            // Use Entity Framework's ExecuteSqlRaw for safer database operations
            Console.WriteLine("Checking for required schema updates...");
            
            // Try to add IsWinStartEnabled column using ALTER TABLE with IF NOT EXISTS logic
            // SQLite doesn't support IF NOT EXISTS for columns, so we'll use a try-catch approach
            try
            {
                Console.WriteLine("Attempting to add IsWinStartEnabled column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN IsWinStartEnabled INTEGER NOT NULL DEFAULT 0");
                Console.WriteLine("IsWinStartEnabled column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("IsWinStartEnabled column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (IsWinStartEnabled): {ex.Message}");
                // Don't throw here - we want the app to continue even if schema update fails
            }

            // Add CronSchedule column for scheduled terminal commands
            try
            {
                Console.WriteLine("Attempting to add CronSchedule column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN CronSchedule TEXT NULL");
                Console.WriteLine("CronSchedule column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("CronSchedule column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (CronSchedule): {ex.Message}");
            }

            // Add EnableCronSchedule column for scheduled terminal commands
            try
            {
                Console.WriteLine("Attempting to add EnableCronSchedule column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN EnableCronSchedule INTEGER NOT NULL DEFAULT 0");
                Console.WriteLine("EnableCronSchedule column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("EnableCronSchedule column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (EnableCronSchedule): {ex.Message}");
            }

            // Add NotificationType column for notification preferences per link
            try
            {
                Console.WriteLine("Attempting to add NotificationType column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN NotificationType INTEGER NOT NULL DEFAULT 0");
                Console.WriteLine("NotificationType column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("NotificationType column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (NotificationType): {ex.Message}");
            }

            // Add Status column for ToDo items
            try
            {
                Console.WriteLine("Attempting to add Status column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN Status TEXT NULL");
                Console.WriteLine("Status column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("Status column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (Status): {ex.Message}");
            }

            // Add TrayMenuPlacement column for system tray menu placement
            try
            {
                Console.WriteLine("Attempting to add TrayMenuPlacement column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN TrayMenuPlacement TEXT DEFAULT ''");
                Console.WriteLine("TrayMenuPlacement column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("TrayMenuPlacement column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (TrayMenuPlacement): {ex.Message}");
            }

            // Add SlideshowConfigJson column for slideshow link type configuration
            try
            {
                Console.WriteLine("Attempting to add SlideshowConfigJson column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN SlideshowConfigJson TEXT NULL");
                Console.WriteLine("SlideshowConfigJson column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("SlideshowConfigJson column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (SlideshowConfigJson): {ex.Message}");
            }

            // Add IsFavorite column for favorites bar
            try
            {
                Console.WriteLine("Attempting to add IsFavorite column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN IsFavorite INTEGER NOT NULL DEFAULT 0");
                Console.WriteLine("IsFavorite column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("IsFavorite column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (IsFavorite): {ex.Message}");
            }

            // Create ComponentInstances table if it doesn't exist
            try
            {
                Console.WriteLine("Checking for ComponentInstances table...");
                await context.Database.ExecuteSqlRawAsync(@"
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
                    )");
                Console.WriteLine("ComponentInstances table ready.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (ComponentInstances table): {ex.Message}");
            }

            // Add ComponentInstanceId column to AppSteps table
            try
            {
                Console.WriteLine("Attempting to add ComponentInstanceId column to AppSteps...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE AppSteps ADD COLUMN ComponentInstanceId INTEGER NULL");
                Console.WriteLine("ComponentInstanceId column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("ComponentInstanceId column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (ComponentInstanceId): {ex.Message}");
            }

            // Add InstanceVersion column to AppSteps table
            try
            {
                Console.WriteLine("Attempting to add InstanceVersion column to AppSteps...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE AppSteps ADD COLUMN InstanceVersion INTEGER NULL");
                Console.WriteLine("InstanceVersion column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("InstanceVersion column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (InstanceVersion): {ex.Message}");
            }

            // Create AppVersions table if it doesn't exist
            try
            {
                Console.WriteLine("Checking for AppVersions table...");
                await context.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS AppVersions (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        AppId INTEGER NOT NULL,
                        VersionNumber INTEGER NOT NULL DEFAULT 0,
                        WorkflowJson TEXT NOT NULL DEFAULT '{}',
                        ReleaseNotes TEXT,
                        IsActive INTEGER NOT NULL DEFAULT 0,
                        PublishedBy TEXT,
                        PublishedAt TEXT NOT NULL DEFAULT (datetime('now')),
                        FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE
                    )");
                Console.WriteLine("AppVersions table ready.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (AppVersions table): {ex.Message}");
            }

            // Create InstanceVersions table if it doesn't exist
            try
            {
                Console.WriteLine("Checking for InstanceVersions table...");
                await context.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS InstanceVersions (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        ComponentInstanceId INTEGER NOT NULL,
                        VersionNumber INTEGER NOT NULL DEFAULT 0,
                        Configuration TEXT NOT NULL DEFAULT '{}',
                        ChangeNotes TEXT,
                        CreatedAt TEXT NOT NULL DEFAULT (datetime('now')),
                        FOREIGN KEY (ComponentInstanceId) REFERENCES ComponentInstances(Id) ON DELETE CASCADE
                    )");
                Console.WriteLine("InstanceVersions table ready.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (InstanceVersions table): {ex.Message}");
            }

            // Create AppSpecificSettings table if it doesn't exist
            try
            {
                Console.WriteLine("Checking for AppSpecificSettings table...");
                await context.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS AppSpecificSettings (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        AppId INTEGER NOT NULL,
                        Key TEXT NOT NULL,
                        Value TEXT,
                        UpdatedAt TEXT NOT NULL DEFAULT (datetime('now')),
                        FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE
                    )");
                Console.WriteLine("AppSpecificSettings table ready.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (AppSpecificSettings table): {ex.Message}");
            }

            // Add StickyNoteColor column for sticky note background color
            try
            {
                Console.WriteLine("Attempting to add StickyNoteColor column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN StickyNoteColor TEXT NULL");
                Console.WriteLine("StickyNoteColor column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("StickyNoteColor column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (StickyNoteColor): {ex.Message}");
            }

            // Add StickyNoteFontFamily column for sticky note font
            try
            {
                Console.WriteLine("Attempting to add StickyNoteFontFamily column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN StickyNoteFontFamily TEXT NULL");
                Console.WriteLine("StickyNoteFontFamily column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("StickyNoteFontFamily column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (StickyNoteFontFamily): {ex.Message}");
            }

            // Add StickyNoteFontSize column for sticky note font size
            try
            {
                Console.WriteLine("Attempting to add StickyNoteFontSize column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN StickyNoteFontSize REAL NULL");
                Console.WriteLine("StickyNoteFontSize column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("StickyNoteFontSize column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (StickyNoteFontSize): {ex.Message}");
            }

            // Add StickyNoteFontColor column for sticky note text color
            try
            {
                Console.WriteLine("Attempting to add StickyNoteFontColor column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN StickyNoteFontColor TEXT NULL");
                Console.WriteLine("StickyNoteFontColor column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("StickyNoteFontColor column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (StickyNoteFontColor): {ex.Message}");
            }

            // Add EventAutomationConfigJson column for event automation link type configuration
            try
            {
                Console.WriteLine("Attempting to add EventAutomationConfigJson column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN EventAutomationConfigJson TEXT NULL");
                Console.WriteLine("EventAutomationConfigJson column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("EventAutomationConfigJson column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (EventAutomationConfigJson): {ex.Message}");
            }

            // Add WebServiceConfigJson column for web service link type configuration
            try
            {
                Console.WriteLine("Attempting to add WebServiceConfigJson column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN WebServiceConfigJson TEXT NULL");
                Console.WriteLine("WebServiceConfigJson column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("WebServiceConfigJson column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (WebServiceConfigJson): {ex.Message}");
            }

            // Add MenuPlacement column for dock/menu placement
            try
            {
                Console.WriteLine("Attempting to add MenuPlacement column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN MenuPlacement TEXT DEFAULT ''");
                Console.WriteLine("MenuPlacement column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("MenuPlacement column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (MenuPlacement): {ex.Message}");
            }

            // Add TerminalsConfigJson column for multi-session terminal workspace configuration
            try
            {
                Console.WriteLine("Attempting to add TerminalsConfigJson column...");
                await context.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Links ADD COLUMN TerminalsConfigJson TEXT NULL");
                Console.WriteLine("TerminalsConfigJson column added successfully.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("duplicate column name"))
            {
                Console.WriteLine("TerminalsConfigJson column already exists.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Schema update warning (TerminalsConfigJson): {ex.Message}");
            }

            // Update existing component types with proper ConfigSchema for dynamic UI
            await UpdateComponentTypesConfigSchemaAsync(context);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Schema update error: {ex.Message}");
            // Don't throw here - prefer app to continue with potentially missing columns
        }
    }

    /// <summary>
    /// Update existing component types with proper ConfigSchema for dynamic form UI
    /// </summary>
    private static async Task UpdateComponentTypesConfigSchemaAsync(WinWorkDbContext context)
    {
        try
        {
            Console.WriteLine("Updating component types with dynamic ConfigSchema...");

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
    ""inputs"": [
        { ""name"": ""data"", ""label"": ""Data"", ""type"": ""any"" },
        { ""name"": ""title_var"", ""label"": ""Title Variable"", ""type"": ""string"" },
        { ""name"": ""message_var"", ""label"": ""Message Variable"", ""type"": ""string"" }
    ],
    ""outputs"": [
        { ""name"": ""clicked"", ""label"": ""Clicked"", ""type"": ""boolean"" },
        { ""name"": ""button"", ""label"": ""Button Pressed"", ""type"": ""string"" }
    ],
    ""settings"": [
        { ""name"": ""title"", ""label"": ""Title"", ""type"": ""string"", ""default"": ""Message"" },
        { ""name"": ""message"", ""label"": ""Message"", ""type"": ""textarea"" },
        { ""name"": ""type"", ""label"": ""Type"", ""type"": ""select"", ""options"": [""info"", ""warning"", ""error"", ""success""], ""default"": ""info"" },
        { ""name"": ""buttons"", ""label"": ""Buttons"", ""type"": ""select"", ""options"": [""ok"", ""okcancel"", ""yesno""], ""default"": ""ok"" },
        { ""name"": ""showData"", ""label"": ""Show Input Data"", ""type"": ""boolean"", ""default"": false }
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

                var isDefaultSchema = string.IsNullOrWhiteSpace(ct.ConfigSchema) || ct.ConfigSchema == "{}";
                var missingShowData = ct.Name == "display_modal" && (string.IsNullOrEmpty(ct.ConfigSchema) || !ct.ConfigSchema.Contains("showData", StringComparison.OrdinalIgnoreCase));
                var needsUpdate = isDefaultSchema || missingShowData;

                if (newSchema != null && needsUpdate)
                {
                    ct.ConfigSchema = newSchema;
                    if (newCategory != null)
                    {
                        ct.Category = newCategory;
                    }
                    ct.UpdatedAt = DateTime.UtcNow;
                    updated++;
                    Console.WriteLine($"Updated {ct.Name} with ConfigSchema");
                }
            }

            if (updated > 0)
            {
                await context.SaveChangesAsync();
                Console.WriteLine($"Component types ConfigSchema updated successfully. {updated} components updated.");
            }
            else
            {
                Console.WriteLine("No component types needed ConfigSchema updates.");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to update ConfigSchema: {ex.Message}");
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
            ["ComponentInstances"] = async () => await TableExistsAsync(context, "ComponentInstances"),
            ["AppVersions"] = async () => await TableExistsAsync(context, "AppVersions"),
            ["InstanceVersions"] = async () => await TableExistsAsync(context, "InstanceVersions"),
            ["AppSpecificSettings"] = async () => await TableExistsAsync(context, "AppSpecificSettings")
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
            },
            // String utilities
            new WinWork.Models.ComponentType
            {
                Name = "string_to_upper",
                Category = "Data Processing",
                DisplayName = "To Uppercase",
                Description = "Convert text to uppercase",
                Icon = "🔠",
                ConfigSchema = @"{""inputs"":[{""name"":""text"",""label"":""Text"",""type"":""string""}],""outputs"":[{""name"":""result"",""label"":""Result"",""type"":""string""},{""name"":""length"",""label"":""Length"",""type"":""number""}],""settings"":[{""name"":""fallback"",""label"":""Fallback Text"",""type"":""string""}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.StringToUpperComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "string_to_lower",
                Category = "Data Processing",
                DisplayName = "To Lowercase",
                Description = "Convert text to lowercase",
                Icon = "🔡",
                ConfigSchema = @"{""inputs"":[{""name"":""text"",""label"":""Text"",""type"":""string""}],""outputs"":[{""name"":""result"",""label"":""Result"",""type"":""string""},{""name"":""length"",""label"":""Length"",""type"":""number""}],""settings"":[{""name"":""fallback"",""label"":""Fallback Text"",""type"":""string""}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.StringToLowerComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "string_trim",
                Category = "Data Processing",
                DisplayName = "Trim",
                Description = "Trim whitespace from text",
                Icon = "✂️",
                ConfigSchema = @"{""inputs"":[{""name"":""text"",""label"":""Text"",""type"":""string""}],""outputs"":[{""name"":""result"",""label"":""Result"",""type"":""string""},{""name"":""length"",""label"":""Length"",""type"":""number""}],""settings"":[{""name"":""mode"",""label"":""Mode"",""type"":""select"",""options"":[""both"",""start"",""end""],""default"":""both""}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.StringTrimComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "string_replace",
                Category = "Data Processing",
                DisplayName = "Replace",
                Description = "Replace text occurrences",
                Icon = "🔁",
                ConfigSchema = @"{""inputs"":[{""name"":""text"",""label"":""Text"",""type"":""string""}],""outputs"":[{""name"":""result"",""label"":""Result"",""type"":""string""},{""name"":""count"",""label"":""Replacements"",""type"":""number""}],""settings"":[{""name"":""search"",""label"":""Search For"",""type"":""string"",""required"":true},{""name"":""replace"",""label"":""Replace With"",""type"":""string"",""default"":""""}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.StringReplaceComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "regex_match",
                Category = "Data Processing",
                DisplayName = "Regex Match",
                Description = "Match text with regex",
                Icon = "🔎",
                ConfigSchema = @"{""inputs"":[{""name"":""text"",""label"":""Text"",""type"":""string""}],""outputs"":[{""name"":""isMatch"",""label"":""Is Match"",""type"":""boolean""},{""name"":""matches"",""label"":""Matches"",""type"":""array""},{""name"":""firstMatch"",""label"":""First Match"",""type"":""string""}],""settings"":[{""name"":""pattern"",""label"":""Pattern"",""type"":""string"",""required"":true},{""name"":""ignoreCase"",""label"":""Ignore Case"",""type"":""boolean"",""default"":true}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.RegexMatchComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "regex_replace",
                Category = "Data Processing",
                DisplayName = "Regex Replace",
                Description = "Replace text using regex",
                Icon = "🧵",
                ConfigSchema = @"{""inputs"":[{""name"":""text"",""label"":""Text"",""type"":""string""}],""outputs"":[{""name"":""result"",""label"":""Result"",""type"":""string""},{""name"":""count"",""label"":""Replacements"",""type"":""number""}],""settings"":[{""name"":""pattern"",""label"":""Pattern"",""type"":""string"",""required"":true},{""name"":""replace"",""label"":""Replace With"",""type"":""string"",""default"":""""},{""name"":""ignoreCase"",""label"":""Ignore Case"",""type"":""boolean"",""default"":true}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.RegexReplaceComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            // Array utilities
            new WinWork.Models.ComponentType
            {
                Name = "array_map",
                Category = "Data Processing",
                DisplayName = "Array Map",
                Description = "Map array items using a template",
                Icon = "🗺️",
                ConfigSchema = @"{""inputs"":[{""name"":""items"",""label"":""Items"",""type"":""array""}],""outputs"":[{""name"":""mapped"",""label"":""Mapped Items"",""type"":""array""},{""name"":""count"",""label"":""Count"",""type"":""number""}],""settings"":[{""name"":""template"",""label"":""Template (use {{item}})"",""type"":""string"",""default"":""{{item}}""},{""name"":""asString"",""label"":""Force String Output"",""type"":""boolean"",""default"":false}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.ArrayMapComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "array_unique",
                Category = "Data Processing",
                DisplayName = "Array Unique",
                Description = "Remove duplicate array items",
                Icon = "🧊",
                ConfigSchema = @"{""inputs"":[{""name"":""items"",""label"":""Items"",""type"":""array""}],""outputs"":[{""name"":""unique"",""label"":""Unique Items"",""type"":""array""},{""name"":""count"",""label"":""Count"",""type"":""number""}],""settings"":[{""name"":""stringify"",""label"":""Stringify for Comparison"",""type"":""boolean"",""default"":true}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.ArrayUniqueComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "array_reverse",
                Category = "Data Processing",
                DisplayName = "Array Reverse",
                Description = "Reverse array order",
                Icon = "🔄",
                ConfigSchema = @"{""inputs"":[{""name"":""items"",""label"":""Items"",""type"":""array""}],""outputs"":[{""name"":""reversed"",""label"":""Reversed"",""type"":""array""},{""name"":""count"",""label"":""Count"",""type"":""number""}],""settings"":[]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.ArrayReverseComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            // Date/Time utilities
            new WinWork.Models.ComponentType
            {
                Name = "format_date",
                Category = "Utilities",
                DisplayName = "Format Date",
                Description = "Format a date/time string",
                Icon = "🗓️",
                ConfigSchema = @"{""inputs"":[{""name"":""value"",""label"":""Date Value"",""type"":""string""}],""outputs"":[{""name"":""formatted"",""label"":""Formatted"",""type"":""string""},{""name"":""timestamp"",""label"":""Unix Timestamp"",""type"":""number""}],""settings"":[{""name"":""format"",""label"":""Output Format"",""type"":""string"",""default"":""yyyy-MM-dd HH:mm:ss""},{""name"":""assumeUtc"",""label"":""Assume UTC"",""type"":""boolean"",""default"":true}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.FormatDateComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "parse_date",
                Category = "Utilities",
                DisplayName = "Parse Date",
                Description = "Parse date string into parts",
                Icon = "⏰",
                ConfigSchema = @"{""inputs"":[{""name"":""value"",""label"":""Date Value"",""type"":""string""}],""outputs"":[{""name"":""year"",""label"":""Year"",""type"":""number""},{""name"":""month"",""label"":""Month"",""type"":""number""},{""name"":""day"",""label"":""Day"",""type"":""number""},{""name"":""time"",""label"":""Time"",""type"":""string""},{""name"":""timestamp"",""label"":""Unix Timestamp"",""type"":""number""}],""settings"":[{""name"":""assumeUtc"",""label"":""Assume UTC"",""type"":""boolean"",""default"":true}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.ParseDateComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "add_duration",
                Category = "Utilities",
                DisplayName = "Add Duration",
                Description = "Add duration to a date/time",
                Icon = "➕🕒",
                ConfigSchema = @"{""inputs"":[{""name"":""value"",""label"":""Date Value"",""type"":""string""}],""outputs"":[{""name"":""result"",""label"":""Result"",""type"":""string""},{""name"":""timestamp"",""label"":""Unix Timestamp"",""type"":""number""}],""settings"":[{""name"":""amount"",""label"":""Amount"",""type"":""number"",""default"":1},{""name"":""unit"",""label"":""Unit"",""type"":""select"",""options"":[""seconds"",""minutes"",""hours"",""days""],""default"":""minutes""},{""name"":""assumeUtc"",""label"":""Assume UTC"",""type"":""boolean"",""default"":true}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.AddDurationComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            // Object utilities
            new WinWork.Models.ComponentType
            {
                Name = "get_prop",
                Category = "Data Processing",
                DisplayName = "Get Property",
                Description = "Get a property using dot notation",
                Icon = "🧭",
                ConfigSchema = @"{""inputs"":[{""name"":""object"",""label"":""Object"",""type"":""object""}],""outputs"":[{""name"":""value"",""label"":""Value"",""type"":""any""}],""settings"":[{""name"":""path"",""label"":""Path (dot notation)"",""type"":""string"",""required"":true},{""name"":""defaultValue"",""label"":""Default Value"",""type"":""string""}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.GetPropComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "set_prop",
                Category = "Data Processing",
                DisplayName = "Set Property",
                Description = "Set a property using dot notation",
                Icon = "🧱",
                ConfigSchema = @"{""inputs"":[{""name"":""object"",""label"":""Object"",""type"":""object""},{""name"":""value"",""label"":""Value"",""type"":""any""}],""outputs"":[{""name"":""result"",""label"":""Result Object"",""type"":""object""}],""settings"":[{""name"":""path"",""label"":""Path (dot notation)"",""type"":""string"",""required"":true},{""name"":""createMissing"",""label"":""Create Missing Nodes"",""type"":""boolean"",""default"":true}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.SetPropComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "merge_objects",
                Category = "Data Processing",
                DisplayName = "Merge Objects",
                Description = "Merge two objects with second overriding first",
                Icon = "🧬",
                ConfigSchema = @"{""inputs"":[{""name"":""primary"",""label"":""Primary Object"",""type"":""object""},{""name"":""secondary"",""label"":""Secondary Object"",""type"":""object""}],""outputs"":[{""name"":""merged"",""label"":""Merged Object"",""type"":""object""}],""settings"":[{""name"":""deepMerge"",""label"":""Deep Merge"",""type"":""boolean"",""default"":true}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.MergeObjectsComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            // Flow & validation
            new WinWork.Models.ComponentType
            {
                Name = "try_catch",
                Category = "Logic & Flow",
                DisplayName = "Try/Catch",
                Description = "Handle errors and continue",
                Icon = "🛟",
                ConfigSchema = @"{""inputs"":[{""name"":""input"",""label"":""Input"",""type"":""any""},{""name"":""error"",""label"":""Error"",""type"":""any""}],""outputs"":[{""name"":""success"",""label"":""Success"",""type"":""boolean""},{""name"":""result"",""label"":""Result"",""type"":""any""},{""name"":""caughtError"",""label"":""Caught Error"",""type"":""any""}],""settings"":[{""name"":""rethrow"",""label"":""Rethrow Error"",""type"":""boolean"",""default"":false}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.TryCatchComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "validate_schema",
                Category = "Data Processing",
                DisplayName = "Validate Schema",
                Description = "Validate object against a simple schema",
                Icon = "✅",
                ConfigSchema = @"{""inputs"":[{""name"":""object"",""label"":""Object"",""type"":""object""}],""outputs"":[{""name"":""isValid"",""label"":""Is Valid"",""type"":""boolean""},{""name"":""errors"",""label"":""Errors"",""type"":""array""}],""settings"":[{""name"":""requiredFields"",""label"":""Required Fields (comma-separated)"",""type"":""string""}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.ValidateSchemaComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            // File utilities
            new WinWork.Models.ComponentType
            {
                Name = "read_file",
                Category = "Files",
                DisplayName = "Read File",
                Description = "Read a text file from a sandboxed path",
                Icon = "📖",
                ConfigSchema = @"{""inputs"":[{""name"":""relativePath"",""label"":""Relative Path"",""type"":""string""}],""outputs"":[{""name"":""content"",""label"":""Content"",""type"":""string""},{""name"":""exists"",""label"":""Exists"",""type"":""boolean""},{""name"":""fullPath"",""label"":""Full Path"",""type"":""string""}],""settings"":[{""name"":""basePath"",""label"":""Base Directory"",""type"":""string"",""required"":true},{""name"":""relativePath"",""label"":""Relative Path"",""type"":""string""}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.ReadFileComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            new WinWork.Models.ComponentType
            {
                Name = "write_file",
                Category = "Files",
                DisplayName = "Write File",
                Description = "Write text to a sandboxed path",
                Icon = "✍️",
                ConfigSchema = @"{""inputs"":[{""name"":""content"",""label"":""Content"",""type"":""string""},{""name"":""relativePath"",""label"":""Relative Path"",""type"":""string""}],""outputs"":[{""name"":""written"",""label"":""Written"",""type"":""boolean""},{""name"":""fullPath"",""label"":""Full Path"",""type"":""string""}],""settings"":[{""name"":""basePath"",""label"":""Base Directory"",""type"":""string"",""required"":true},{""name"":""relativePath"",""label"":""Relative Path"",""type"":""string""},{""name"":""append"",""label"":""Append"",""type"":""boolean"",""default"":false}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.WriteFileComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            },
            // Database utility
            new WinWork.Models.ComponentType
            {
                Name = "sql_query",
                Category = "Databases",
                DisplayName = "SQL Query",
                Description = "Execute SQL queries (SQLite/MySQL/PostgreSQL)",
                Icon = "🗄️",
                ConfigSchema = @"{""inputs"":[{""name"":""parameters"",""label"":""Parameters"",""type"":""object""}],""outputs"":[{""name"":""rows"",""label"":""Rows"",""type"":""array""},{""name"":""count"",""label"":""Row Count"",""type"":""number""}],""settings"":[{""name"":""provider"",""label"":""Provider"",""type"":""select"",""options"":[""sqlite"",""mysql"",""postgres""],""default"":""sqlite""},{""name"":""connectionString"",""label"":""Connection String"",""type"":""string"",""required"":true},{""name"":""query"",""label"":""Query"",""type"":""textarea"",""required"":true}]}",
                IsBuiltIn = true,
                IsEnabled = true,
                ExecutorClass = "WinWork.Core.Components.SqlQueryComponent, WinWork.Core",
                CreatedAt = now,
                UpdatedAt = now
            }
        };
        await context.ComponentTypes.AddRangeAsync(componentTypes);
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Seed only missing component types (for database upgrades)
    /// </summary>
    private static async Task SeedMissingComponentTypesAsync(WinWorkDbContext context)
    {
        var now = DateTime.UtcNow;
        var existingNames = await context.ComponentTypes.Select(c => c.Name).ToListAsync();
        var newComponents = new List<WinWork.Models.ComponentType>();

        // Define all component types
        var allComponentTypes = new[]
        {
            ("http_request", "DataSource", "HTTP Request", "Make HTTP/HTTPS requests to APIs or web services", "🌐", "WinWork.Core.Components.HttpRequestComponent, WinWork.Core"),
            ("display_modal", "Action", "Display Modal", "Show a modal dialog with information", "💬", "WinWork.Core.Components.DisplayModalComponent, WinWork.Core"),
            ("show_notification", "Action", "Show Notification", "Display a system notification", "🔔", "WinWork.Core.Components.NotificationComponent, WinWork.Core"),
            ("invoke_app", "Action", "Invoke App", "Call another app within the system", "🔗", "WinWork.Core.Components.InvokeAppComponent, WinWork.Core"),
            ("condition", "Logic", "Condition", "Branch execution based on a condition", "🔀", "WinWork.Core.Components.ConditionComponent, WinWork.Core"),
            ("form_input", "DataSource", "Form Input", "Collect input from user via form", "📝", "WinWork.Core.Services.Components.FormComponent, WinWork.Core"),
            ("string_to_upper", "Data Processing", "To Uppercase", "Convert text to uppercase", "🔠", "WinWork.Core.Components.StringToUpperComponent, WinWork.Core"),
            ("string_to_lower", "Data Processing", "To Lowercase", "Convert text to lowercase", "🔡", "WinWork.Core.Components.StringToLowerComponent, WinWork.Core"),
            ("string_trim", "Data Processing", "Trim", "Trim whitespace from text", "✂️", "WinWork.Core.Components.StringTrimComponent, WinWork.Core"),
            ("string_replace", "Data Processing", "Replace", "Replace text occurrences", "🔁", "WinWork.Core.Components.StringReplaceComponent, WinWork.Core"),
            ("regex_match", "Data Processing", "Regex Match", "Match text with regex", "🔎", "WinWork.Core.Components.RegexMatchComponent, WinWork.Core"),
            ("regex_replace", "Data Processing", "Regex Replace", "Replace text using regex", "🧵", "WinWork.Core.Components.RegexReplaceComponent, WinWork.Core"),
            ("array_map", "Data Processing", "Array Map", "Map array items using a template", "🗺️", "WinWork.Core.Components.ArrayMapComponent, WinWork.Core"),
            ("array_unique", "Data Processing", "Array Unique", "Remove duplicate array items", "🧊", "WinWork.Core.Components.ArrayUniqueComponent, WinWork.Core"),
            ("array_reverse", "Data Processing", "Array Reverse", "Reverse array order", "🔄", "WinWork.Core.Components.ArrayReverseComponent, WinWork.Core"),
            ("format_date", "Utilities", "Format Date", "Format a date/time string", "🗓️", "WinWork.Core.Components.FormatDateComponent, WinWork.Core"),
            ("parse_date", "Utilities", "Parse Date", "Parse date string into parts", "⏰", "WinWork.Core.Components.ParseDateComponent, WinWork.Core"),
            ("add_duration", "Utilities", "Add Duration", "Add duration to a date/time", "➕🕒", "WinWork.Core.Components.AddDurationComponent, WinWork.Core"),
            ("get_prop", "Data Processing", "Get Property", "Get a property using dot notation", "🧭", "WinWork.Core.Components.GetPropComponent, WinWork.Core"),
            ("set_prop", "Data Processing", "Set Property", "Set a property using dot notation", "🧱", "WinWork.Core.Components.SetPropComponent, WinWork.Core"),
            ("merge_objects", "Data Processing", "Merge Objects", "Merge two objects with second overriding first", "🧬", "WinWork.Core.Components.MergeObjectsComponent, WinWork.Core"),
            ("try_catch", "Logic & Flow", "Try/Catch", "Handle errors and continue", "🛟", "WinWork.Core.Components.TryCatchComponent, WinWork.Core"),
            ("validate_schema", "Data Processing", "Validate Schema", "Validate object against a simple schema", "✅", "WinWork.Core.Components.ValidateSchemaComponent, WinWork.Core"),
            ("read_file", "Files", "Read File", "Read a text file from a sandboxed path", "📖", "WinWork.Core.Components.ReadFileComponent, WinWork.Core"),
            ("write_file", "Files", "Write File", "Write text to a sandboxed path", "✍️", "WinWork.Core.Components.WriteFileComponent, WinWork.Core"),
            ("sql_query", "Databases", "SQL Query", "Execute SQL queries (SQLite/MySQL/PostgreSQL)", "🗄️", "WinWork.Core.Components.SqlQueryComponent, WinWork.Core")
        };

        foreach (var (name, category, displayName, description, icon, executorClass) in allComponentTypes)
        {
            if (!existingNames.Contains(name))
            {
                newComponents.Add(new WinWork.Models.ComponentType
                {
                    Name = name,
                    Category = category,
                    DisplayName = displayName,
                    Description = description,
                    Icon = icon,
                    ConfigSchema = "{}",
                    IsBuiltIn = true,
                    IsEnabled = true,
                    ExecutorClass = executorClass,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
        }

        if (newComponents.Count > 0)
        {
            await context.ComponentTypes.AddRangeAsync(newComponents);
            await context.SaveChangesAsync();
            Console.WriteLine($"Added {newComponents.Count} new component types during upgrade.");
        }
    }

    /// <summary>
    /// Seed educational sample apps for new users
    /// </summary>
    private static async Task SeedSampleAppsAsync(WinWorkDbContext context)
    {
        // Get component types
        var showNotification = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "show_notification");
        var httpRequest = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "http_request");
        var displayModal = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "display_modal");
        var condition = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "condition");
        var formInput = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "form_input");
        var runCommand = await context.ComponentTypes.FirstOrDefaultAsync(c => c.Name == "run_command");
        
        if (showNotification == null || httpRequest == null || displayModal == null)
        {
            Console.WriteLine("Required component types not found for sample apps. Skipping sample app seeding.");
            return;
        }

        // ============================================
        // LESSON 1: Hello World - Basic Notification
        // ============================================
        var helloApp = new WinWork.Models.App
        {
            Name = "Learn: 1. Hello World",
            Description = "The simplest workflow - just one notification component. Start here to understand the basics.",
            Icon = "👋",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Apps.Add(helloApp);
        await context.SaveChangesAsync();

        context.AppSteps.Add(new WinWork.Models.AppStep
        {
            AppId = helloApp.Id,
            StepName = "Say Hello",
            ComponentTypeId = showNotification.Id,
            Configuration = @"{""title"":""Hello, World!"",""message"":""Congratulations! You just ran your first workflow."",""type"":""success"",""duration"":5}",
            StepOrder = 1,
            PositionX = 250,
            PositionY = 150
        });

        // ============================================
        // LESSON 2: Two Steps Connected
        // ============================================
        var twoStepsApp = new WinWork.Models.App
        {
            Name = "Learn: 2. Connected Steps",
            Description = "Learn how to connect two components. The output of the first flows to the second.",
            Icon = "🔗",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Apps.Add(twoStepsApp);
        await context.SaveChangesAsync();

        var step1 = new WinWork.Models.AppStep
        {
            AppId = twoStepsApp.Id,
            StepName = "Step 1",
            ComponentTypeId = showNotification.Id,
            Configuration = @"{""title"":""Step 1 of 2"",""message"":""This runs first. When done, the next step runs automatically."",""type"":""info"",""duration"":3}",
            StepOrder = 1,
            PositionX = 100,
            PositionY = 150
        };
        var step2 = new WinWork.Models.AppStep
        {
            AppId = twoStepsApp.Id,
            StepName = "Step 2",
            ComponentTypeId = showNotification.Id,
            Configuration = @"{""title"":""Step 2 of 2"",""message"":""This is the second step. Workflow complete!"",""type"":""success"",""duration"":4}",
            StepOrder = 2,
            PositionX = 450,
            PositionY = 150
        };
        context.AppSteps.AddRange(new[] { step1, step2 });
        await context.SaveChangesAsync();

        context.StepConnections.Add(new WinWork.Models.StepConnection
        {
            AppId = twoStepsApp.Id,
            FromStepId = step1.Id,
            ToStepId = step2.Id,
            ConnectionCondition = "success",
            OutputMappingsJson = "{}"
        });

        // ============================================
        // LESSON 3: HTTP Request - Fetch Your IP
        // ============================================
        var apiApp = new WinWork.Models.App
        {
            Name = "Learn: 3. Web API Request",
            Description = "Learn to fetch data from web APIs. This example gets your public IP address.",
            Icon = "🌐",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Apps.Add(apiApp);
        await context.SaveChangesAsync();

        var apiStep1 = new WinWork.Models.AppStep
        {
            AppId = apiApp.Id,
            StepName = "Get My IP",
            ComponentTypeId = httpRequest.Id,
            Configuration = @"{""url"":""https://api.ipify.org?format=json"",""method"":""GET"",""timeout"":10000}",
            StepOrder = 1,
            PositionX = 100,
            PositionY = 150
        };
        var apiStep2 = new WinWork.Models.AppStep
        {
            AppId = apiApp.Id,
            StepName = "Show Result",
            ComponentTypeId = displayModal.Id,
            Configuration = @"{""title"":""Your Public IP Address"",""message"":""Your public IP: {{ip}}"",""type"":""info"",""buttons"":""ok"",""showData"":true}",
            StepOrder = 2,
            PositionX = 450,
            PositionY = 150
        };
        context.AppSteps.AddRange(new[] { apiStep1, apiStep2 });
        await context.SaveChangesAsync();

        context.StepConnections.Add(new WinWork.Models.StepConnection
        {
            AppId = apiApp.Id,
            FromStepId = apiStep1.Id,
            ToStepId = apiStep2.Id,
            ConnectionCondition = "success",
            OutputMappingsJson = "{}"
        });

        // ============================================
        // LESSON 4: User Input with Form (if available)
        // ============================================
        if (formInput != null)
        {
            var formApp = new WinWork.Models.App
            {
                Name = "Learn: 4. User Input",
                Description = "Learn to collect user input with forms. Enter your name and see personalized output.",
                Icon = "📝",
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            context.Apps.Add(formApp);
            await context.SaveChangesAsync();

            var formStep1 = new WinWork.Models.AppStep
            {
                AppId = formApp.Id,
                StepName = "Enter Details",
                ComponentTypeId = formInput.Id,
                Configuration = @"{""title"":""Welcome Form"",""fields"":[{""name"":""username"",""label"":""Your Name"",""type"":""text"",""required"":true,""placeholder"":""Enter your name""},{""name"":""favoriteColor"",""label"":""Favorite Color"",""type"":""text"",""required"":false,""placeholder"":""e.g., Blue""}]}",
                StepOrder = 1,
                PositionX = 100,
                PositionY = 150
            };
            var formStep2 = new WinWork.Models.AppStep
            {
                AppId = formApp.Id,
                StepName = "Greet User",
                ComponentTypeId = displayModal.Id,
                Configuration = @"{""title"":""Hello!"",""message"":""Nice to meet you! Here's what you entered:"",""type"":""success"",""buttons"":""ok"",""showData"":true}",
                StepOrder = 2,
                PositionX = 450,
                PositionY = 150
            };
            context.AppSteps.AddRange(new[] { formStep1, formStep2 });
            await context.SaveChangesAsync();

            context.StepConnections.Add(new WinWork.Models.StepConnection
            {
                AppId = formApp.Id,
                FromStepId = formStep1.Id,
                ToStepId = formStep2.Id,
                ConnectionCondition = "success",
                OutputMappingsJson = "{}"
            });
        }

        // ============================================
        // LESSON 5: Conditional Logic (if available)
        // ============================================
        if (condition != null && formInput != null)
        {
            var conditionApp = new WinWork.Models.App
            {
                Name = "Learn: 5. Conditions",
                Description = "Learn conditional branching. The workflow takes different paths based on input.",
                Icon = "🔀",
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            context.Apps.Add(conditionApp);
            await context.SaveChangesAsync();

            var condStep1 = new WinWork.Models.AppStep
            {
                AppId = conditionApp.Id,
                StepName = "Enter Number",
                ComponentTypeId = formInput.Id,
                Configuration = @"{""title"":""Number Check"",""fields"":[{""name"":""number"",""label"":""Enter a number"",""type"":""text"",""required"":true,""placeholder"":""e.g., 42""}]}",
                StepOrder = 1,
                PositionX = 50,
                PositionY = 150
            };
            var condStep2 = new WinWork.Models.AppStep
            {
                AppId = conditionApp.Id,
                StepName = "Check if > 10",
                ComponentTypeId = condition.Id,
                Configuration = @"{""expression"":""@{int(input.number) > 10}"",""trueLabel"":""Greater than 10"",""falseLabel"":""10 or less""}",
                StepOrder = 2,
                PositionX = 300,
                PositionY = 150
            };
            var condStep3 = new WinWork.Models.AppStep
            {
                AppId = conditionApp.Id,
                StepName = "Yes Path",
                ComponentTypeId = showNotification.Id,
                Configuration = @"{""title"":""Big Number!"",""message"":""Your number is greater than 10"",""type"":""success"",""duration"":4}",
                StepOrder = 3,
                PositionX = 550,
                PositionY = 50
            };
            var condStep4 = new WinWork.Models.AppStep
            {
                AppId = conditionApp.Id,
                StepName = "No Path",
                ComponentTypeId = showNotification.Id,
                Configuration = @"{""title"":""Small Number"",""message"":""Your number is 10 or less"",""type"":""warning"",""duration"":4}",
                StepOrder = 4,
                PositionX = 550,
                PositionY = 250
            };
            context.AppSteps.AddRange(new[] { condStep1, condStep2, condStep3, condStep4 });
            await context.SaveChangesAsync();

            context.StepConnections.AddRange(new[]
            {
                new WinWork.Models.StepConnection
                {
                    AppId = conditionApp.Id,
                    FromStepId = condStep1.Id,
                    ToStepId = condStep2.Id,
                    ConnectionCondition = "success",
                    OutputMappingsJson = "{}"
                },
                new WinWork.Models.StepConnection
                {
                    AppId = conditionApp.Id,
                    FromStepId = condStep2.Id,
                    ToStepId = condStep3.Id,
                    ConnectionCondition = "true",
                    OutputMappingsJson = "{}"
                },
                new WinWork.Models.StepConnection
                {
                    AppId = conditionApp.Id,
                    FromStepId = condStep2.Id,
                    ToStepId = condStep4.Id,
                    ConnectionCondition = "false",
                    OutputMappingsJson = "{}"
                }
            });
        }

        // ============================================
        // PRACTICAL: Weather Checker
        // ============================================
        var weatherApp = new WinWork.Models.App
        {
            Name = "Sample: Weather Checker",
            Description = "Practical example: Fetches current weather conditions from wttr.in API",
            Icon = "☁️",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Apps.Add(weatherApp);
        await context.SaveChangesAsync();

        var weatherStep1 = new WinWork.Models.AppStep
        {
            AppId = weatherApp.Id,
            StepName = "Get Weather",
            ComponentTypeId = httpRequest.Id,
            Configuration = @"{""url"":""https://wttr.in/?format=j1"",""method"":""GET"",""timeout"":15000}",
            StepOrder = 1,
            PositionX = 100,
            PositionY = 100
        };
        var weatherStep2 = new WinWork.Models.AppStep
        {
            AppId = weatherApp.Id,
            StepName = "Show Weather",
            ComponentTypeId = displayModal.Id,
            Configuration = @"{""title"":""Current Weather"",""message"":""Weather data from wttr.in"",""type"":""info"",""buttons"":""ok"",""showData"":true}",
            StepOrder = 2,
            PositionX = 450,
            PositionY = 100
        };
        context.AppSteps.AddRange(new[] { weatherStep1, weatherStep2 });
        await context.SaveChangesAsync();

        context.StepConnections.Add(new WinWork.Models.StepConnection
        {
            AppId = weatherApp.Id,
            FromStepId = weatherStep1.Id,
            ToStepId = weatherStep2.Id,
            ConnectionCondition = "success",
            OutputMappingsJson = "{}"
        });

        await context.SaveChangesAsync();
        Console.WriteLine("Sample apps seeded successfully.");
    }
}
