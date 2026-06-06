using Microsoft.EntityFrameworkCore;
using WinWork.Data;

namespace WinWork.Core.Tests.Helpers;

public static class DbContextFactory
{
    public static WinWorkDbContext Create(string? dbName = null)
    {
        var options = new DbContextOptionsBuilder<WinWorkDbContext>()
            .UseInMemoryDatabase(dbName ?? Guid.NewGuid().ToString())
            .Options;
        var ctx = new WinWorkDbContext(options);
        ctx.SkipSyncTracking = true;
        return ctx;
    }
}
