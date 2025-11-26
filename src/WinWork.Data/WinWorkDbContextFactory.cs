using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace WinWork.Data;

/// <summary>
/// Design-time factory for WinWorkDbContext to support EF migrations
/// </summary>
public class WinWorkDbContextFactory : IDesignTimeDbContextFactory<WinWorkDbContext>
{
    public WinWorkDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<WinWorkDbContext>();
        
        // Use the configured database path (custom or default)
        var connectionString = $"Data Source={DatabaseConfiguration.GetDatabasePath()}";
        optionsBuilder.UseSqlite(connectionString);

        return new WinWorkDbContext(optionsBuilder.Options);
    }
}
