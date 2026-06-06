using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Threading.Tasks;

namespace WinWork.Core.Services;

/// <summary>
/// Service for managing database migrations with automatic backup
/// </summary>
public interface IDatabaseMigrationService
{
    Task<bool> RunMigrationsAsync();
    Task<string?> BackupDatabaseAsync();
    Task<bool> IsMigrationNeededAsync();
}

public class DatabaseMigrationService : IDatabaseMigrationService
{
    private readonly string _dbPath;

    public DatabaseMigrationService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var winworkDir = Path.Combine(appData, "WinWork");
        _dbPath = Path.Combine(winworkDir, "winwork.db");
    }

    public async Task<bool> IsMigrationNeededAsync()
    {
        if (!File.Exists(_dbPath))
            return false;

        try
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            await connection.OpenAsync();

            // Check if Apps table exists
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name='Apps'";
            var result = await command.ExecuteScalarAsync();

            return result == null; // Migration needed if table doesn't exist
        }
        catch
        {
            return false;
        }
    }

    public async Task<string?> BackupDatabaseAsync()
    {
        if (!File.Exists(_dbPath))
            return null;

        try
        {
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var backupPath = Path.Combine(
                Path.GetDirectoryName(_dbPath)!,
                $"winwork_bk_{timestamp}.db"
            );

            // Copy database file
            await Task.Run(() => File.Copy(_dbPath, backupPath, false));

            return backupPath;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Database backup failed: {ex.Message}");
            return null;
        }
    }

    public async Task<bool> RunMigrationsAsync()
    {
        if (!File.Exists(_dbPath))
            return false;

        try
        {
            // Check if migration is needed
            if (!await IsMigrationNeededAsync())
            {
                System.Diagnostics.Debug.WriteLine("Apps tables already exist, skipping migration");
                return true;
            }

            // Create backup before migration
            var backupPath = await BackupDatabaseAsync();
            if (backupPath != null)
            {
                System.Diagnostics.Debug.WriteLine($"Database backed up to: {backupPath}");
            }

            // Run migration
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            await connection.OpenAsync();

            // Create tables
            await CreateTablesAsync(connection);
            await CreateIndexesAsync(connection);
            await SeedInitialDataAsync(connection);

            System.Diagnostics.Debug.WriteLine("Apps Management migration completed successfully");
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Migration failed: {ex.Message}");
            return false;
        }
    }

    private async Task CreateTablesAsync(SqliteConnection connection)
    {
        var tables = new[]
        {
            @"CREATE TABLE IF NOT EXISTS ComponentTypes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                Category TEXT NOT NULL,
                DisplayName TEXT NOT NULL,
                Description TEXT NOT NULL DEFAULT '',
                Icon TEXT NOT NULL DEFAULT '',
                ConfigSchema TEXT NOT NULL DEFAULT '{}',
                IsBuiltIn INTEGER NOT NULL DEFAULT 1,
                IsEnabled INTEGER NOT NULL DEFAULT 1,
                ExecutorClass TEXT NOT NULL DEFAULT '',
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                UpdatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
            )",

            @"CREATE TABLE IF NOT EXISTS Apps (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                Description TEXT NOT NULL DEFAULT '',
                ShowInMenu INTEGER NOT NULL DEFAULT 1,
                RunAsService INTEGER NOT NULL DEFAULT 0,
                Icon TEXT NOT NULL DEFAULT '',
                IsActive INTEGER NOT NULL DEFAULT 1,
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                UpdatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
            )",

            @"CREATE TABLE IF NOT EXISTS AppSteps (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AppId INTEGER NOT NULL,
                ComponentTypeId INTEGER NOT NULL,
                StepName TEXT NOT NULL DEFAULT '',
                StepOrder INTEGER NOT NULL DEFAULT 0,
                Configuration TEXT NOT NULL DEFAULT '{}',
                PositionX REAL NOT NULL DEFAULT 0,
                PositionY REAL NOT NULL DEFAULT 0,
                InvokedAppId INTEGER,
                FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE,
                FOREIGN KEY (ComponentTypeId) REFERENCES ComponentTypes(Id),
                FOREIGN KEY (InvokedAppId) REFERENCES Apps(Id)
            )",

            @"CREATE TABLE IF NOT EXISTS StepConnections (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AppId INTEGER NOT NULL,
                FromStepId INTEGER NOT NULL,
                ToStepId INTEGER NOT NULL,
                FromOutput TEXT NOT NULL DEFAULT '',
                ToInput TEXT NOT NULL DEFAULT '',
                Condition TEXT,
                FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE,
                FOREIGN KEY (FromStepId) REFERENCES AppSteps(Id) ON DELETE CASCADE,
                FOREIGN KEY (ToStepId) REFERENCES AppSteps(Id) ON DELETE CASCADE
            )",

            @"CREATE TABLE IF NOT EXISTS AppTriggers (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AppId INTEGER NOT NULL,
                TriggerType TEXT NOT NULL,
                TriggerConfig TEXT NOT NULL DEFAULT '{}',
                CronExpression TEXT,
                HotkeyCombo TEXT,
                IsEnabled INTEGER NOT NULL DEFAULT 1,
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE
            )",

            @"CREATE TABLE IF NOT EXISTS AppExecutionLog (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AppId INTEGER NOT NULL,
                TriggeredBy TEXT NOT NULL DEFAULT '',
                StartedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                CompletedAt TEXT,
                Status TEXT NOT NULL DEFAULT 'Running',
                ErrorMessage TEXT,
                ExecutionData TEXT,
                ParentExecutionId INTEGER,
                FOREIGN KEY (AppId) REFERENCES Apps(Id),
                FOREIGN KEY (ParentExecutionId) REFERENCES AppExecutionLog(Id)
            )"
        };

        foreach (var sql in tables)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }
    }

    private async Task CreateIndexesAsync(SqliteConnection connection)
    {
        var indexes = new[]
        {
            "CREATE INDEX IF NOT EXISTS idx_app_steps_app_id ON AppSteps(AppId)",
            "CREATE INDEX IF NOT EXISTS idx_step_connections_app_id ON StepConnections(AppId)",
            "CREATE INDEX IF NOT EXISTS idx_app_triggers_app_id ON AppTriggers(AppId)",
            "CREATE INDEX IF NOT EXISTS idx_execution_log_app_id ON AppExecutionLog(AppId, StartedAt DESC)"
        };

        foreach (var sql in indexes)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }
    }

    private async Task SeedInitialDataAsync(SqliteConnection connection)
    {
        // Check if data already exists
        using var checkCmd = connection.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM ComponentTypes";
        var count = Convert.ToInt32(await checkCmd.ExecuteScalarAsync());

        if (count > 0)
            return;

        // Seed basic component types
        var componentTypes = new[]
        {
            ("VariableSet", "Logic", "Set Variable", "Set a static value to a variable", "📝"),
            ("DisplayModal", "Action", "Display Modal", "Show a message in a modal dialog", "💬"),
            ("Condition", "Logic", "Condition (If/Else)", "Branch execution based on a condition", "🔀"),
            ("HttpRequest", "DataSource", "HTTP Request", "Make an HTTP GET/POST request", "📡"),
            ("Wait", "Logic", "Wait/Delay", "Pause execution for a specified duration", "⏸️"),
            ("Notification", "Action", "Notification", "Show notifications (toast, email, telegram, sound)", "🔔"),
            ("InvokeApp", "Logic", "Invoke App", "Call another app", "📱"),
            ("Form", "Input", "Form Input", "Display form fields and collect user input", "📋"),
            ("Database", "DataSource", "Database Query", "Execute SQL queries on databases", "💾"),
            ("WebSearch", "DataSource", "Web Search", "Search Google, Bing, or DuckDuckGo", "🔍"),
            ("TextToSpeech", "Action", "Text to Speech", "Convert text to spoken audio", "🔊"),
        };

        foreach (var (name, category, displayName, description, icon) in componentTypes)
        {
            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO ComponentTypes (Name, Category, DisplayName, Description, Icon, ExecutorClass) 
                VALUES ($name, $category, $displayName, $description, $icon, $executorClass)";
            
            command.Parameters.AddWithValue("$name", name);
            command.Parameters.AddWithValue("$category", category);
            command.Parameters.AddWithValue("$displayName", displayName);
            command.Parameters.AddWithValue("$description", description);
            command.Parameters.AddWithValue("$icon", icon);
            
            // Map executor class based on component location
            var executorClass = name switch
            {
                "Form" => "WinWork.Core.Services.Components.FormComponent",
                "Database" => "WinWork.Core.Services.Components.DatabaseComponent",
                "WebSearch" => "WinWork.Core.Services.Components.WebSearchComponent",
                "TextToSpeech" => "WinWork.Core.Services.Components.TextToSpeechComponent",
                _ => $"WinWork.Core.Components.{name}Component"
            };
            
            command.Parameters.AddWithValue("$executorClass", executorClass);
            
            await command.ExecuteNonQueryAsync();
        }
    }
}
