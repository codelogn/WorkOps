using System;
using Microsoft.EntityFrameworkCore;
using WinWork.Data;

// This utility adds the Status column directly to the database
// bypassing EF migrations to avoid the NotificationType conflict

var dbPath = @"C:\Users\RIslam\OneDrive - NRG Energy, Inc\data\apps\WinWork\winwork.db";

var optionsBuilder = new DbContextOptionsBuilder<WinWorkDbContext>();
optionsBuilder.UseSqlite($"Data Source={dbPath}");

using var context = new WinWorkDbContext(optionsBuilder.Options);

try
{
    // Check if Status column already exists
    var checkSql = "SELECT COUNT(*) FROM pragma_table_info('Links') WHERE name='Status'";
    var count = context.Database.ExecuteSqlRaw($"SELECT CASE WHEN EXISTS({checkSql}) THEN 1 ELSE 0 END");
    
    Console.WriteLine("Checking if Status column exists...");
    
    // Add Status column if it doesn't exist
    var addColumnSql = "ALTER TABLE Links ADD COLUMN Status TEXT NULL";
    context.Database.ExecuteSqlRaw(addColumnSql);
    
    Console.WriteLine("✓ Status column added successfully!");
}
catch (Exception ex)
{
    if (ex.Message.Contains("duplicate column"))
    {
        Console.WriteLine("Status column already exists. No action needed.");
    }
    else
    {
        Console.WriteLine($"Error: {ex.Message}");
        return 1;
    }
}

return 0;
