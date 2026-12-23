using Microsoft.EntityFrameworkCore;
using WinWork.Data;
using WinWork.Models;

namespace WorkOps.Mac;

/// <summary>
/// Makes a new Mac library start out as a Mac one. The shared database model seeds two Hot Navs with
/// Windows folders (C:\Users\Public\Documents and C:\ProgramData), which show as "unavailable on this Mac".
/// On a Mac they point to your Documents folder and /Applications instead. Only a root that still holds
/// its exact seeded Windows path changes, and only while this Mac isn't paired for LAN sync, so a Hot Nav
/// you edited, or one shared with a Windows PC, is never rewritten.
/// </summary>
public static class MacFirstRun
{
    public const string WindowsDocuments = @"C:\Users\Public\Documents";
    public const string WindowsProgramData = @"C:\ProgramData";
    public const string SamplePromptSetting = "SampleDataPromptShown"; // Shared with Windows: one offer per library.

    /// <summary>The Mac folder for a seeded Windows Hot Nav root, or null when the path isn't a seed.</summary>
    public static string? MacPathFor(string? path, string home) => path switch
    {
        WindowsDocuments => Path.Combine(home, "Documents"),
        WindowsProgramData => "/Applications",
        _ => null
    };

    /// <returns>How many Hot Nav roots were moved to Mac folders.</returns>
    public static async Task<int> ApplyAsync(WinWorkDbContext db, bool paired, string? home = null)
    {
        if (paired) return 0;
        home ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var changed = 0;
        foreach (var root in await db.HotNavRoots.Where(r => r.Path == WindowsDocuments || r.Path == WindowsProgramData).ToListAsync())
        {
            if (MacPathFor(root.Path, home) is not { } mac) continue;
            root.Path = mac; root.UpdatedAt = DateTime.UtcNow; changed++;
            // Touch the parent too, so LAN sync sends the group before its changed folder (it refuses a root
            // whose Hot Nav it hasn't sent yet).
            if (await db.HotNavs.FindAsync(root.HotNavId) is { } nav) nav.UpdatedAt = DateTime.UtcNow;
        }
        if (changed > 0) await db.SaveChangesAsync();
        return changed;
    }
}
