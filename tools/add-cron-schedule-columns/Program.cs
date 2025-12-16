using Microsoft.Data.Sqlite;
using System;

namespace AddCronScheduleColumns
{
    class Program
    {
        static void Main(string[] args)
        {
            string connectionString = @"Data Source=C:\Users\RIslam\OneDrive - NRG Energy, Inc\data\apps\WinWork\winwork.db";
            
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            
            try
            {
                // Check if the columns already exist
                var checkCommand = connection.CreateCommand();
                checkCommand.CommandText = "SELECT sql FROM sqlite_master WHERE type='table' AND name='Links';";
                var tableSchema = checkCommand.ExecuteScalar()?.ToString();
                
                if (tableSchema == null)
                {
                    Console.WriteLine("Links table not found!");
                    return;
                }
                
                Console.WriteLine($"Current table schema: {tableSchema}");
                
                bool hasCronSchedule = tableSchema.Contains("CronSchedule");
                bool hasEnableCronSchedule = tableSchema.Contains("EnableCronSchedule");
                
                if (hasCronSchedule && hasEnableCronSchedule)
                {
                    Console.WriteLine("CronSchedule and EnableCronSchedule columns already exist!");
                }
                else
                {
                    using var transaction = connection.BeginTransaction();
                    
                    try
                    {
                        if (!hasCronSchedule)
                        {
                            Console.WriteLine("Adding CronSchedule column...");
                            var addCronScheduleCommand = connection.CreateCommand();
                            addCronScheduleCommand.Transaction = transaction;
                            addCronScheduleCommand.CommandText = "ALTER TABLE Links ADD COLUMN CronSchedule TEXT NULL;";
                            addCronScheduleCommand.ExecuteNonQuery();
                            Console.WriteLine("✓ CronSchedule column added successfully!");
                        }
                        
                        if (!hasEnableCronSchedule)
                        {
                            Console.WriteLine("Adding EnableCronSchedule column...");
                            var addEnableCommand = connection.CreateCommand();
                            addEnableCommand.Transaction = transaction;
                            addEnableCommand.CommandText = "ALTER TABLE Links ADD COLUMN EnableCronSchedule INTEGER NOT NULL DEFAULT 0;";
                            addEnableCommand.ExecuteNonQuery();
                            Console.WriteLine("✓ EnableCronSchedule column added successfully!");
                        }
                        
                        // Create index for efficient querying
                        Console.WriteLine("Creating index on EnableCronSchedule...");
                        var createIndexCommand = connection.CreateCommand();
                        createIndexCommand.Transaction = transaction;
                        createIndexCommand.CommandText = "CREATE INDEX IF NOT EXISTS IX_Links_EnableCronSchedule ON Links(EnableCronSchedule) WHERE EnableCronSchedule = 1;";
                        createIndexCommand.ExecuteNonQuery();
                        Console.WriteLine("✓ Index created successfully!");
                        
                        transaction.Commit();
                        Console.WriteLine("\n✓ Migration completed successfully!");
                    }
                    catch
                    {
                        transaction.Rollback();
                        throw;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
            }
        }
    }
}
