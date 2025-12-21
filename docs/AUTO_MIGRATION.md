# Automatic Database Migration - Implementation Summary

## What Was Added

### DatabaseMigrationService
Location: `src/WinWork.Core/Services/DatabaseMigrationService.cs`

**Features:**
- ✅ **Automatic detection** - checks if Apps tables exist
- ✅ **Backup before migration** - creates `winwork_bk_YYYYMMDD_HHmmss.db`
- ✅ **Safe execution** - only runs once, won't re-run if tables exist
- ✅ **Progress indication** - shows status in setup window
- ✅ **Async operation** - non-blocking during startup
- ✅ **Error handling** - graceful failure with logging

### Integration Points

1. **Service Registration** (`ServiceCollectionExtensions.cs`)
   ```csharp
   services.AddSingleton<IDatabaseMigrationService, DatabaseMigrationService>();
   ```

2. **App Startup** (`App.xaml.cs`)
   - Runs after database initialization
   - Before showing main window
   - Shows progress: "Migrating database for Apps Management..."

## How It Works

### Startup Flow
```
App Starts
  ↓
Database Init (existing migrations)
  ↓
Check if Apps tables exist
  ↓
[If NO] → Create backup → Run migration → Seed data
  ↓
[If YES] → Skip migration
  ↓
Show Main Window
```

### Backup Process
1. Detects database at: `%LocalAppData%\WinWork\winwork.db`
2. Creates backup: `%LocalAppData%\WinWork\winwork_bk_20251220_143022.db`
3. Timestamp format: `YYYYMMDD_HHmmss`
4. Only backs up if migration is needed

### Migration Process
1. **Creates 6 tables**: ComponentTypes, Apps, AppSteps, StepConnections, AppTriggers, AppExecutionLog
2. **Creates 4 indexes**: For optimal query performance
3. **Seeds 7 component types**: VariableSet, DisplayModal, Condition, HttpRequest, Wait, Notification, InvokeApp

## User Experience

**First Run (migration needed):**
```
[Setup Window]
Setting up application...
  ↓
Migrating database for Apps Management...  ← 1-2 seconds
  ↓
Setup complete
  ↓
[Main Window opens]
```

**Subsequent Runs (no migration needed):**
```
[Setup Window]
Setting up application...
  ↓
Setup complete  ← Fast, skips migration
  ↓
[Main Window opens]
```

## Backup Examples

Created backups will look like:
```
%LocalAppData%\WinWork\
├── winwork.db                      ← Active database
├── winwork_bk_20251220_143022.db  ← Backup before migration
├── winwork_bk_20251220_150315.db  ← Another backup (if manually run)
```

## Testing

To test the migration:
1. **First time**: Just run WinWork - migration happens automatically
2. **Force re-run**: Delete Apps table and restart WinWork
3. **Manual run**: Use `tools/add-apps-tables` if needed

## Safety Features

✅ **Idempotent** - safe to run multiple times
✅ **Backup first** - always creates backup before changes
✅ **Detection** - checks if migration already ran
✅ **Transaction safe** - SQLite handles atomicity
✅ **Non-blocking** - async execution
✅ **Error logged** - failures are logged for debugging

## Files Modified

**New:**
- `src/WinWork.Core/Services/DatabaseMigrationService.cs`

**Modified:**
- `src/WinWork.Core/ServiceCollectionExtensions.cs` (added service registration)
- `src/WinWork.UI/App.xaml.cs` (added migration call during startup)

## No Manual Steps Required

✨ **Just build and run** - migration happens automatically!

Users will see:
1. Backup created (if migration needed)
2. Brief progress message
3. App starts normally with new tables ready

The standalone migration tool (`tools/add-apps-tables`) is still available for manual use if needed.
