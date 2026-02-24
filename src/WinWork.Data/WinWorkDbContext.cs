using Microsoft.EntityFrameworkCore;
using WinWork.Models;

namespace WinWork.Data;

/// <summary>
/// Entity Framework DbContext for the LinkerApp database
/// </summary>
public class WinWorkDbContext : DbContext
{
    public WinWorkDbContext(DbContextOptions<WinWorkDbContext> options)
        : base(options)
    {
    }

    public DbSet<Link> Links { get; set; }
    public DbSet<Tag> Tags { get; set; }
    public DbSet<LinkTag> LinkTags { get; set; }
    public DbSet<AppSettings> AppSettings { get; set; }
    public DbSet<WinWork.Models.HotNav> HotNavs { get; set; }
    public DbSet<WinWork.Models.HotNavRoot> HotNavRoots { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    
    // Apps Management
    public DbSet<ComponentType> ComponentTypes { get; set; }
    public DbSet<ComponentInstance> ComponentInstances { get; set; }
    public DbSet<InstanceVersion> InstanceVersions { get; set; }
    public DbSet<App> Apps { get; set; }
    public DbSet<AppVersion> AppVersions { get; set; }
    public DbSet<AppStep> AppSteps { get; set; }
    public DbSet<StepConnection> StepConnections { get; set; }
    public DbSet<AppTrigger> AppTriggers { get; set; }
    public DbSet<AppExecutionLog> AppExecutionLogs { get; set; }
    public DbSet<AppSetting> AppSpecificSettings { get; set; }

    // Sync Tracking
    public DbSet<SyncTrackingEntry> SyncTrackingEntries { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Configure Link entity
        modelBuilder.Entity<Link>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(255);
            entity.Property(e => e.Url).HasMaxLength(2048);
            entity.Property(e => e.Command).HasMaxLength(2000);
            entity.Property(e => e.TerminalType).HasMaxLength(100);
            entity.Property(e => e.CronSchedule).HasMaxLength(100);
            entity.Property(e => e.EnableCronSchedule).HasDefaultValue(false);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.Notes).HasMaxLength(10000);
            entity.Property(e => e.IconPath).HasMaxLength(500);
            entity.Property(e => e.Type).HasConversion<int>();
            // Time-type fields
            entity.Property(e => e.StartAt);
            entity.Property(e => e.RecurrenceKind);
            entity.Property(e => e.NotifyBeforeMinutes);
            entity.Property(e => e.SnoozedUntil);
            entity.Property(e => e.EnableReminder);
            entity.Property(e => e.MinutesInterval);
            entity.Property(e => e.NotificationType).HasDefaultValue(0);
            entity.Property(e => e.TrayMenuPlacement).HasMaxLength(50).HasDefaultValue("");

            // Self-referencing relationship for hierarchical structure
            entity.HasOne(e => e.Parent)
                  .WithMany(e => e.Children)
                  .HasForeignKey(e => e.ParentId)
                  .OnDelete(DeleteBehavior.Restrict);

            // Index on ParentId for performance
            entity.HasIndex(e => e.ParentId);
            entity.HasIndex(e => e.SortOrder);
            entity.HasIndex(e => new { e.ParentId, e.SortOrder });
            entity.HasIndex(e => e.StartAt);
        });

        // Configure Tag entity
        modelBuilder.Entity<Tag>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Color).IsRequired().HasMaxLength(7); // #FFFFFF format
            entity.Property(e => e.Description).HasMaxLength(500);

            // Unique constraint on tag name
            entity.HasIndex(e => e.Name).IsUnique();
        });

        // Configure LinkTag junction table
        modelBuilder.Entity<LinkTag>(entity =>
        {
            entity.HasKey(e => new { e.LinkId, e.TagId });

            entity.HasOne(e => e.Link)
                  .WithMany(e => e.LinkTags)
                  .HasForeignKey(e => e.LinkId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Tag)
                  .WithMany(e => e.LinkTags)
                  .HasForeignKey(e => e.TagId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Configure AppSettings entity
        modelBuilder.Entity<AppSettings>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Value).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(500);

            // Unique constraint on setting key
            entity.HasIndex(e => e.Key).IsUnique();
        });

        // Configure Notification entity
        modelBuilder.Entity<Notification>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(255);
            entity.Property(e => e.Message).HasMaxLength(4000);
            entity.Property(e => e.Status).HasMaxLength(100);
            entity.HasIndex(e => e.CreatedAt);
            entity.HasIndex(e => e.ReadAt);
        });

        // Configure Apps Management entities
        
        // ComponentType
        modelBuilder.Entity<ComponentType>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Category).IsRequired().HasMaxLength(50);
            entity.Property(e => e.DisplayName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.ExecutorClass).IsRequired().HasMaxLength(500);
            entity.HasIndex(e => e.Name).IsUnique();
        });

        // ComponentInstance
        modelBuilder.Entity<ComponentInstance>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.Configuration).IsRequired();
            entity.Property(e => e.Icon).HasMaxLength(10);
            entity.Property(e => e.Color).HasMaxLength(20);
            entity.Property(e => e.Version).HasDefaultValue(1);
            
            entity.HasOne(e => e.ComponentType)
                  .WithMany()
                  .HasForeignKey(e => e.ComponentTypeId)
                  .OnDelete(DeleteBehavior.Restrict);
            
            entity.HasMany(e => e.AppSteps)
                  .WithOne(e => e.ComponentInstance)
                  .HasForeignKey(e => e.ComponentInstanceId)
                  .OnDelete(DeleteBehavior.SetNull);
            
            entity.HasMany(e => e.VersionHistory)
                  .WithOne(e => e.ComponentInstance)
                  .HasForeignKey(e => e.ComponentInstanceId)
                  .OnDelete(DeleteBehavior.Cascade);
            
            // Unique constraint on instance name
            entity.HasIndex(e => e.Name).IsUnique();
            entity.HasIndex(e => e.ComponentTypeId);
            entity.HasIndex(e => e.CreatedAt);
        });
        
        // InstanceVersion
        modelBuilder.Entity<InstanceVersion>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Configuration).IsRequired();
            entity.Property(e => e.ChangeNotes).HasMaxLength(1000);
            
            entity.HasOne(e => e.ComponentInstance)
                  .WithMany(e => e.VersionHistory)
                  .HasForeignKey(e => e.ComponentInstanceId)
                  .OnDelete(DeleteBehavior.Cascade);
            
            entity.HasIndex(e => new { e.ComponentInstanceId, e.VersionNumber });
            entity.HasIndex(e => e.CreatedAt);
        });

        // App
        modelBuilder.Entity<App>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(255);
            entity.Property(e => e.Description).HasMaxLength(2000);
            entity.Property(e => e.Icon).HasMaxLength(100);
            entity.Property(e => e.DraftVersion).HasDefaultValue(0);
            entity.Property(e => e.PublishedVersion).HasDefaultValue(0);
            
            entity.HasMany(e => e.Steps)
                  .WithOne(e => e.App)
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Cascade);
                  
            entity.HasMany(e => e.Triggers)
                  .WithOne(e => e.App)
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Cascade);
            
            entity.HasMany(e => e.Versions)
                  .WithOne(e => e.App)
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Cascade);
                  
            entity.HasMany(e => e.Settings)
                  .WithOne(e => e.App)
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Cascade);
        });
        
        // AppSetting (per-app settings overrides)
        modelBuilder.Entity<AppSetting>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Value).HasMaxLength(2000);
            
            entity.HasOne(e => e.App)
                  .WithMany(e => e.Settings)
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Cascade);
            
            // Unique constraint: one setting per key per app
            entity.HasIndex(e => new { e.AppId, e.Key }).IsUnique();
        });
        
        // AppVersion
        modelBuilder.Entity<AppVersion>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.WorkflowJson).IsRequired();
            entity.Property(e => e.ReleaseNotes).HasMaxLength(2000);
            
            entity.HasOne(e => e.App)
                  .WithMany(e => e.Versions)
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Cascade);
            
            entity.HasIndex(e => new { e.AppId, e.VersionNumber }).IsUnique();
            entity.HasIndex(e => new { e.AppId, e.IsActive });
            entity.HasIndex(e => e.PublishedAt);
        });

        // AppStep
        modelBuilder.Entity<AppStep>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.StepName).HasMaxLength(255);
            entity.Property(e => e.Configuration).IsRequired();
            
            entity.HasOne(e => e.App)
                  .WithMany(e => e.Steps)
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Cascade);
                  
            entity.HasOne(e => e.ComponentType)
                  .WithMany()
                  .HasForeignKey(e => e.ComponentTypeId)
                  .OnDelete(DeleteBehavior.Restrict);
            
            entity.HasOne(e => e.ComponentInstance)
                  .WithMany(e => e.AppSteps)
                  .HasForeignKey(e => e.ComponentInstanceId)
                  .OnDelete(DeleteBehavior.SetNull);
                  
            entity.HasOne(e => e.InvokedApp)
                  .WithMany()
                  .HasForeignKey(e => e.InvokedAppId)
                  .OnDelete(DeleteBehavior.Restrict);
                  
            entity.HasMany(e => e.OutgoingConnections)
                  .WithOne(e => e.FromStep)
                  .HasForeignKey(e => e.FromStepId)
                  .OnDelete(DeleteBehavior.Cascade);
                  
            entity.HasMany(e => e.IncomingConnections)
                  .WithOne(e => e.ToStep)
                  .HasForeignKey(e => e.ToStepId)
                  .OnDelete(DeleteBehavior.Restrict);
                  
            entity.HasIndex(e => e.AppId);
            entity.HasIndex(e => e.ComponentInstanceId);
        });

        // StepConnection
        modelBuilder.Entity<StepConnection>(entity =>
        {
            entity.HasKey(e => e.Id);
            // Legacy fields - kept for backward compatibility
            entity.Property(e => e.FromOutput).HasMaxLength(255);
            entity.Property(e => e.ToInput).HasMaxLength(255);
            entity.Property(e => e.Condition).HasMaxLength(1000);
            // New fields
            entity.Property(e => e.OutputMappingsJson).HasMaxLength(8000);
            entity.Property(e => e.ConnectionCondition).HasMaxLength(2000);
            entity.Property(e => e.Priority).HasDefaultValue(0);
            
            entity.HasOne(e => e.App)
                  .WithMany()
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Cascade);
                  
            entity.HasOne(e => e.FromStep)
                  .WithMany(e => e.OutgoingConnections)
                  .HasForeignKey(e => e.FromStepId)
                  .OnDelete(DeleteBehavior.Cascade);
                  
            entity.HasOne(e => e.ToStep)
                  .WithMany(e => e.IncomingConnections)
                  .HasForeignKey(e => e.ToStepId)
                  .OnDelete(DeleteBehavior.Restrict);
                  
            entity.HasIndex(e => e.AppId);
            entity.HasIndex(e => new { e.FromStepId, e.Priority });
        });

        // AppTrigger
        modelBuilder.Entity<AppTrigger>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.TriggerType).IsRequired().HasMaxLength(50);
            entity.Property(e => e.TriggerConfig).IsRequired();
            entity.Property(e => e.CronExpression).HasMaxLength(100);
            entity.Property(e => e.HotkeyCombo).HasMaxLength(100);
            
            entity.HasOne(e => e.App)
                  .WithMany(e => e.Triggers)
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Cascade);
                  
            entity.HasIndex(e => e.AppId);
        });

        // AppExecutionLog
        modelBuilder.Entity<AppExecutionLog>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.TriggeredBy).HasMaxLength(255);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(50);
            entity.Property(e => e.ErrorMessage).HasMaxLength(4000);
            
            entity.HasOne(e => e.App)
                  .WithMany()
                  .HasForeignKey(e => e.AppId)
                  .OnDelete(DeleteBehavior.Restrict);
                  
            entity.HasOne(e => e.ParentExecution)
                  .WithMany()
                  .HasForeignKey(e => e.ParentExecutionId)
                  .OnDelete(DeleteBehavior.Restrict);
                  
            entity.HasIndex(e => new { e.AppId, e.StartedAt });
        });

        // Configure SyncTrackingEntry
        modelBuilder.Entity<SyncTrackingEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EntityType).IsRequired().HasMaxLength(50);
            entity.Property(e => e.PendingAction).HasMaxLength(20).HasDefaultValue("create");
            entity.Property(e => e.ConflictAction).HasMaxLength(20);
            entity.Property(e => e.Status).HasConversion<int>();
            
            // Unique: one tracking entry per entity type + local ID
            entity.HasIndex(e => new { e.EntityType, e.LocalId }).IsUnique();
            // Fast lookup by status
            entity.HasIndex(e => e.Status);
            // Fast lookup by entity type + status (for summary queries)
            entity.HasIndex(e => new { e.EntityType, e.Status });
        });

        // Seed some default data
        SeedData(modelBuilder);
    }

    private static void SeedData(ModelBuilder modelBuilder)
    {
        // Use a fixed datetime for seeded data to avoid dynamic values
        var seedDateTime = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // Default tags
        modelBuilder.Entity<Tag>().HasData(
            new Tag { Id = 1, Name = "Work", Color = "#0078d4", Description = "Work-related links", CreatedAt = seedDateTime, UpdatedAt = seedDateTime },
            new Tag { Id = 2, Name = "Personal", Color = "#107c10", Description = "Personal links", CreatedAt = seedDateTime, UpdatedAt = seedDateTime },
            new Tag { Id = 3, Name = "Development", Color = "#e74c3c", Description = "Development tools and resources", CreatedAt = seedDateTime, UpdatedAt = seedDateTime },
            new Tag { Id = 4, Name = "Frequently Used", Color = "#f39c12", Description = "Most frequently accessed links", CreatedAt = seedDateTime, UpdatedAt = seedDateTime },
            new Tag { Id = 5, Name = "Learning", Color = "#9b59b6", Description = "Educational resources", CreatedAt = seedDateTime, UpdatedAt = seedDateTime }
        );

        // Default application settings
        modelBuilder.Entity<AppSettings>().HasData(
            new AppSettings { Id = 1, Key = "Theme", Value = "Dark", Description = "Application theme (Light/Dark)", UpdatedAt = seedDateTime },
            new AppSettings { Id = 2, Key = "GlobalHotkey", Value = "Ctrl+Alt+L", Description = "Global hotkey to show application", UpdatedAt = seedDateTime },
            new AppSettings { Id = 3, Key = "MinimizeToTray", Value = "true", Description = "Minimize to system tray when closed", UpdatedAt = seedDateTime },
            new AppSettings { Id = 4, Key = "StartWithWindows", Value = "false", Description = "Start application with Windows", UpdatedAt = seedDateTime },
            new AppSettings { Id = 5, Key = "AutoBackup", Value = "true", Description = "Automatically backup data", UpdatedAt = seedDateTime },
            new AppSettings { Id = 6, Key = "BackupInterval", Value = "7", Description = "Backup interval in days", UpdatedAt = seedDateTime },
            // Terminal configuration defaults
            new AppSettings { Id = 7, Key = "Terminal.PowerShellPath", Value = "powershell.exe", Description = "Path to PowerShell executable", UpdatedAt = seedDateTime },
            new AppSettings { Id = 8, Key = "Terminal.GitBashPath", Value = "", Description = "Path to Git Bash executable (optional)", UpdatedAt = seedDateTime },
            new AppSettings { Id = 9, Key = "Terminal.CmdPath", Value = "cmd.exe", Description = "Path to CMD executable", UpdatedAt = seedDateTime },
            new AppSettings { Id = 10, Key = "Terminal.Default", Value = "PowerShell", Description = "Default terminal when opening Terminal items", UpdatedAt = seedDateTime }
        );

        // Sample root folders
        modelBuilder.Entity<Link>().HasData(
            new Link 
            { 
                Id = 1, 
                Name = "Bookmarks", 
                Type = LinkType.Folder, 
                SortOrder = 1,
                ParentId = null,
                Description = "Root folder for all bookmarks",
                CreatedAt = seedDateTime,
                UpdatedAt = seedDateTime
            },
            new Link 
            { 
                Id = 2, 
                Name = "Development Tools", 
                Type = LinkType.Folder, 
                SortOrder = 2,
                ParentId = null,
                Description = "Development-related applications and links",
                CreatedAt = seedDateTime,
                UpdatedAt = seedDateTime
            },
            new Link 
            { 
                Id = 3, 
                Name = "Productivity", 
                Type = LinkType.Folder, 
                SortOrder = 3,
                ParentId = null,
                Description = "Productivity applications and resources",
                CreatedAt = seedDateTime,
                UpdatedAt = seedDateTime
            }
        );

        // Seed HotNav groups and roots (basic paths)
        modelBuilder.Entity<HotNav>().HasData(
            new HotNav { Id = 1, Name = "Projects", IncludeFiles = true, MaxDepth = 4, SortOrder = 1, CreatedAt = seedDateTime, UpdatedAt = seedDateTime },
            new HotNav { Id = 2, Name = "Utilities", IncludeFiles = false, MaxDepth = 3, SortOrder = 2, CreatedAt = seedDateTime, UpdatedAt = seedDateTime }
        );

        modelBuilder.Entity<HotNavRoot>().HasData(
            new HotNavRoot { Id = 1, HotNavId = 1, Path = "C:\\Users\\Public\\Documents", SortOrder = 1, CreatedAt = seedDateTime, UpdatedAt = seedDateTime },
            new HotNavRoot { Id = 2, HotNavId = 2, Path = "C:\\ProgramData", SortOrder = 1, CreatedAt = seedDateTime, UpdatedAt = seedDateTime }
        );
    }
}
