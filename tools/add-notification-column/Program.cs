using Microsoft.Data.Sqlite;
using System;

namespace AddNotificationTypeColumn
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
                // Check if the column already exists
                var checkCommand = connection.CreateCommand();
                checkCommand.CommandText = "SELECT sql FROM sqlite_master WHERE type='table' AND name='Links';";
                var tableSchema = checkCommand.ExecuteScalar()?.ToString();
                
                if (tableSchema == null)
                {
                    Console.WriteLine("Links table not found!");
                    return;
                }
                
                Console.WriteLine($"Current table schema: {tableSchema}");
                
                if (tableSchema.Contains("NotificationType"))
                {
                    Console.WriteLine("NotificationType column already exists!");
                }
                else
                {
                    Console.WriteLine("Adding NotificationType column...");
                    var alterCommand = connection.CreateCommand();
                    alterCommand.CommandText = "ALTER TABLE Links ADD COLUMN NotificationType INTEGER NOT NULL DEFAULT 0;";
                    alterCommand.ExecuteNonQuery();
                    Console.WriteLine("NotificationType column added successfully!");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
            }
        }
    }
}