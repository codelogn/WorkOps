using Microsoft.Data.Sqlite;
using System;
using System.IO;

namespace WinWork.Tools.AddAppsTables;

class Program
{
    static void Main(string[] args)
    {
        Console.WriteLine("WinWork - Add Apps Management Tables Migration");
        Console.WriteLine("==============================================\n");

        var dbPath = GetDatabasePath();
        
        if (!File.Exists(dbPath))
        {
            Console.WriteLine($"Error: Database not found at {dbPath}");
            Console.WriteLine("Please ensure WinWork has been run at least once.");
            return;
        }

        Console.WriteLine($"Database: {dbPath}");
        Console.Write("This will add new tables for Apps Management. Continue? (y/n): ");
        
        var response = Console.ReadLine()?.ToLower();
        if (response != "y")
        {
            Console.WriteLine("Migration cancelled.");
            return;
        }

        try
        {
            RunMigration(dbPath);
            SeedInitialData(dbPath);
            Console.WriteLine("\n✓ Migration completed successfully!");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\n✗ Migration failed: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
        }
    }

    static string GetDatabasePath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var winworkDir = Path.Combine(appData, "WinWork");
        return Path.Combine(winworkDir, "winwork.db");
    }

    static void RunMigration(string dbPath)
    {
        using var connection = new SqliteConnection($"Data Source={dbPath}");
        connection.Open();

        Console.WriteLine("\nCreating tables...");

        // ComponentTypes table
        ExecuteNonQuery(connection, @"
            CREATE TABLE IF NOT EXISTS ComponentTypes (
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
            )");
        Console.WriteLine("  ✓ ComponentTypes");

        // Apps table
        ExecuteNonQuery(connection, @"
            CREATE TABLE IF NOT EXISTS Apps (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                Description TEXT NOT NULL DEFAULT '',
                ShowInMenu INTEGER NOT NULL DEFAULT 1,
                RunAsService INTEGER NOT NULL DEFAULT 0,
                Icon TEXT NOT NULL DEFAULT '',
                IsActive INTEGER NOT NULL DEFAULT 1,
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                UpdatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
            )");
        Console.WriteLine("  ✓ Apps");

        // AppSteps table
        ExecuteNonQuery(connection, @"
            CREATE TABLE IF NOT EXISTS AppSteps (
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
            )");
        Console.WriteLine("  ✓ AppSteps");

        // StepConnections table
        ExecuteNonQuery(connection, @"
            CREATE TABLE IF NOT EXISTS StepConnections (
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
            )");
        Console.WriteLine("  ✓ StepConnections");

        // AppTriggers table
        ExecuteNonQuery(connection, @"
            CREATE TABLE IF NOT EXISTS AppTriggers (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AppId INTEGER NOT NULL,
                TriggerType TEXT NOT NULL,
                TriggerConfig TEXT NOT NULL DEFAULT '{}',
                IsEnabled INTEGER NOT NULL DEFAULT 1,
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE
            )");
        Console.WriteLine("  ✓ AppTriggers");

        // AppExecutionLog table
        ExecuteNonQuery(connection, @"
            CREATE TABLE IF NOT EXISTS AppExecutionLog (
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
            )");
        Console.WriteLine("  ✓ AppExecutionLog");

        // Create indexes
        Console.WriteLine("\nCreating indexes...");
        ExecuteNonQuery(connection, "CREATE INDEX IF NOT EXISTS idx_app_steps_app_id ON AppSteps(AppId)");
        ExecuteNonQuery(connection, "CREATE INDEX IF NOT EXISTS idx_step_connections_app_id ON StepConnections(AppId)");
        ExecuteNonQuery(connection, "CREATE INDEX IF NOT EXISTS idx_app_triggers_app_id ON AppTriggers(AppId)");
        ExecuteNonQuery(connection, "CREATE INDEX IF NOT EXISTS idx_execution_log_app_id ON AppExecutionLog(AppId, StartedAt DESC)");
        Console.WriteLine("  ✓ All indexes created");
    }

    static void SeedInitialData(string dbPath)
    {
        using var connection = new SqliteConnection($"Data Source={dbPath}");
        connection.Open();

        Console.WriteLine("\nSeeding initial component types...");

        // Check if data already exists
        using var checkCmd = connection.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM ComponentTypes";
        var count = Convert.ToInt32(checkCmd.ExecuteScalar());
        
        if (count > 0)
        {
            Console.WriteLine("  Component types already exist, skipping seed.");
            return;
        }

        // Seed basic component types
        var componentTypes = new[]
        {
            ("VariableSet", "Logic", "Set Variable", "Set a static value to a variable", "📝"),
            ("DisplayModal", "Action", "Display Modal", "Show a message in a modal dialog", "💬"),
            ("Condition", "Logic", "Condition (If/Else)", "Branch execution based on a condition", "🔀"),
            ("HttpRequest", "DataSource", "HTTP Request", "Make an HTTP GET/POST request", "📡"),
            ("Wait", "Logic", "Wait/Delay", "Pause execution for a specified duration", "⏸️"),
            ("Notification", "Action", "Notification", "Show a toast notification", "🔔"),
            ("InvokeApp", "Logic", "Invoke App", "Call another app", "📱"),
        };

        foreach (var (name, category, displayName, description, icon) in componentTypes)
        {
            ExecuteNonQuery(connection, 
                $@"INSERT INTO ComponentTypes (Name, Category, DisplayName, Description, Icon, ExecutorClass) 
                   VALUES ('{name}', '{category}', '{displayName}', '{description}', '{icon}', 'WinWork.Core.Components.{name}Component')");
            Console.WriteLine($"  ✓ {displayName}");
        }
    }

    static void ExecuteNonQuery(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
