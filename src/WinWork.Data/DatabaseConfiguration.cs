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
        connectionString ??= $"Data Source={GetDatabasePath()}";
    services.AddDbContext<WinWorkDbContext>(options =>
    {
        options.UseSqlite(connectionString);

#if DEBUG
        options.EnableSensitiveDataLogging();
        options.LogTo(Console.WriteLine, LogLevel.Information);
#endif
    });

    // Make sure EF logs pending model changes (so we can see them in logs) but
    // do not let that warning abort startup. The migration application code will
    // attempt to run migrations and will handle failures gracefully.
    services.AddDbContext<WinWorkDbContext>(options => { options.ConfigureWarnings(w => w.Log(RelationalEventId.PendingModelChangesWarning)); });

        // Register repositories
        services.AddScoped<ILinkRepository, LinkRepository>();
        services.AddScoped<ITagRepository, TagRepository>();
        services.AddScoped<ISettingsRepository, SettingsRepository>();
    services.AddScoped<IHotNavRepository, HotNavRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();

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

            // Verify schema — if migrations did not create the tables (for example
            // when migrations are not present in the published binary), fall back to
            // EnsureCreated which will create the schema from the current model.
            try
            {
                var schemaOk = await VerifySchemaAsync(context);
                if (!schemaOk)
                {
                    Console.WriteLine("Schema verification failed after migrations — attempting EnsureCreated fallback...");
                    try
                    {
                        // Creates the database and schema for the current model if they do not exist.
                        var ensureCreatedResult = await context.Database.EnsureCreatedAsync();
                        await LogAsync($"EnsureCreated result: {ensureCreatedResult}");
                    }
                    catch (Exception ex)
                    {
                        await LogAsync($"Warning: EnsureCreated failed: {ex.ToString()}");
                    }

                    // Re-check schema and log if still missing
                    schemaOk = await VerifySchemaAsync(context);
                    if (!schemaOk)
                    {
                        await LogAsync("Schema still missing after EnsureCreated fallback.");

                        // As a last-resort fallback, generate the create script from the current EF model
                        // and execute it directly. This is only used when EnsureCreated did not create tables
                        // (which can happen in some single-file publish scenarios). We log the generated
                        // script (truncated) for diagnostics and attempt to run it.
                        try
                        {
                            await LogAsync("Attempting GenerateCreateScript fallback...");
                            var createSql = context.Database.GenerateCreateScript();
                            // Log a truncated portion of the script to avoid extremely large logs
                            var truncated = createSql.Length > 4000 ? createSql.Substring(0, 4000) + "...[truncated]" : createSql;
                            await LogAsync($"Generated create script (truncated): {truncated}");

                            await context.Database.ExecuteSqlRawAsync(createSql);
                            await LogAsync("Executed generated create script.");
                        }
                        catch (Exception ex)
                        {
                            await LogAsync($"Warning: GenerateCreateScript fallback failed: {ex.ToString()}");
                        }

                        // Re-check again
                        schemaOk = await VerifySchemaAsync(context);
                        if (!schemaOk)
                        {
                            await LogAsync("Schema still missing after GenerateCreateScript fallback.");
                        }
                        else
                        {
                            await LogAsync("Schema present after GenerateCreateScript fallback.");
                        }
                    }
                    else
                    {
                        await LogAsync("Schema verified present after migrations/EnsureCreated.");
                    }
                }
                else
                {
                    Console.WriteLine("Schema verified present after migrations.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Warning: schema verification encountered an error: {ex.Message}");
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
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Schema update error: {ex.Message}");
            // Don't throw here - prefer app to continue with potentially missing columns
        }
    }
    
    /// <summary>
    /// Verify that all required tables exist in the database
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
            // Verify HotNav tables exist as well (added in later schema versions)
            _ = await context.Set<WinWork.Models.HotNav>().FirstOrDefaultAsync();
            _ = await context.Set<WinWork.Models.HotNavRoot>().FirstOrDefaultAsync();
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

        // Save all changes
        await context.SaveChangesAsync();
    }
}
