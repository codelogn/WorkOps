# Cron Scheduling Feature Implementation

## Overview
This implementation adds cron scheduling capability for Terminal type items in WinWork. Terminal commands can now be executed automatically based on cron expressions (Linux cron job style).

## Changes Made

### 1. Database Schema
- **New Fields in Links table:**
  - `CronSchedule` (TEXT): Stores the cron expression (e.g., "*/5 * * * *")
  - `EnableCronSchedule` (INTEGER): Boolean flag to enable/disable the cron job

### 2. Migration Tool
- **Location:** `tools/add-cron-schedule-columns/`
- **Purpose:** Adds the new columns to existing databases
- **Pattern:** Follows existing migration pattern (standalone C# console tool)

### 3. Core Services
- **CronSchedulerService:** 
  - Checks enabled cron schedules every 60 seconds
  - Uses Cronos library for cron expression parsing
  - Executes terminal commands via ILinkOpenerService
  - Logs all executions to FileLogger
  - Validates cron expressions before saving

### 4. UI Changes
- **Link Dialog (Terminal type only):**
  - Checkbox: "Enable Cron Schedule"
  - Text field: Cron expression input
  - Preset menu: Common cron patterns (every 5 min, hourly, daily, etc.)
  - Live validation: Shows ✓/❌ with validation message
  - Helper text: Examples and tooltips

### 5. Dependencies
- **Cronos (v0.11.1):** NuGet package for cron expression parsing

## How to Use

### Running the Migration
Before using the cron scheduling feature, run the migration tool on your database:

```powershell
# Navigate to the migration tool
cd tools\add-cron-schedule-columns

# Build and run
dotnet run
```

**Note:** Update the connection string in `Program.cs` to point to your database path.

### Creating a Scheduled Terminal Command

1. **Create/Edit a Terminal Item:**
   - Open WinWork
   - Create a new Terminal item or edit an existing one
   - Select Terminal Type (PowerShell, CMD, Git Bash, etc.)
   - Enter command(s) to execute

2. **Configure Cron Schedule:**
   - Check "Enable Cron Schedule" checkbox
   - Enter a cron expression or select from presets:
     - Every 5 minutes: `*/5 * * * *`
     - Every 15 minutes: `*/15 * * * *`
     - Every 30 minutes: `*/30 * * * *`
     - Every hour: `0 * * * *`
     - Daily at 9:00 AM: `0 9 * * *`
     - Daily at 5:00 PM: `0 17 * * *`
     - Monday 9:00 AM: `0 9 * * 1`
     - Weekdays 9:00 AM: `0 9 * * 1-5`

3. **Verify:**
   - Validation message appears below the cron expression field
   - ✓ Green checkmark = valid expression
   - ❌ Red error = invalid expression with details

4. **Save and Monitor:**
   - Save the item
   - CronSchedulerService will check every 60 seconds
   - Executions are logged to `%APPDATA%\WinWork\logs\debug\debug_YYYYMMDD.log`

### Cron Expression Format
Standard cron format (5 fields):
```
* * * * *
│ │ │ │ │
│ │ │ │ └─── Day of week (0-6, Sunday=0)
│ │ │ └───── Month (1-12)
│ │ └─────── Day of month (1-31)
│ └───────── Hour (0-23)
└─────────── Minute (0-59)
```

**Examples:**
- `*/5 * * * *` - Every 5 minutes
- `0 */2 * * *` - Every 2 hours
- `30 9 * * *` - Daily at 9:30 AM
- `0 0 * * 0` - Every Sunday at midnight
- `15 14 1 * *` - 1st of every month at 2:15 PM

### Viewing Logs
Cron execution logs are written to the daily log file:
```
C:\Users\<YourUsername>\AppData\Roaming\WinWork\logs\debug\debug_YYYYMMDD.log
```

**Log entries include:**
- Schedule check cycles
- Cron expression evaluations
- Execution attempts (success/failure)
- Invalid expression warnings
- Error details

## Testing the Feature

### Test 1: Every Minute Execution
```
Cron: * * * * *
Command: echo "Test execution at $(Get-Date)" >> C:\temp\cron-test.log
```

### Test 2: Every 5 Minutes
```
Cron: */5 * * * *
Command: Get-Date | Out-File -Append C:\temp\cron-5min.log
```

### Test 3: Daily Report
```
Cron: 0 9 * * *
Command: Get-ChildItem C:\temp | Out-File C:\temp\daily-report.txt
```

### Verification Steps:
1. Create a Terminal item with above settings
2. Enable cron schedule
3. Wait for the scheduled time
4. Check the output file for execution
5. Check debug logs for execution confirmation

## Architecture Notes

### Service Lifecycle
- **Startup:** CronSchedulerService is started in App.xaml.cs after database initialization
- **Timer:** Checks every 60 seconds (configurable in CronSchedulerService.Start())
- **Execution:** Uses ILinkOpenerService.OpenAsync() to execute commands
- **Logging:** FileLogger is wired via SetLogger() method

### Dependencies
- **WinWork.Core:** CronSchedulerService, validation logic
- **WinWork.Data:** Database schema, DbContext configuration
- **WinWork.Models:** Link model with CronSchedule/EnableCronSchedule properties
- **WinWork.UI:** UI fields, ViewModel logic, converters

### Migration Pattern
This implementation follows the existing project pattern:
- Standalone migration tools in `tools/` folder
- Direct SQL ALTER TABLE commands
- Idempotent (safe to run multiple times)
- Transaction-wrapped for safety

## Troubleshooting

### Cron Not Executing
1. Check "Enable Cron Schedule" is checked
2. Verify cron expression is valid (green checkmark)
3. Check logs for error messages
4. Ensure CronSchedulerService started successfully (check startup logs)

### Invalid Cron Expression
- Use the preset menu for common patterns
- Verify 5 fields separated by spaces
- Check Cronos library documentation for advanced patterns

### Logs Not Appearing
- Verify FileLogger is initialized in App.xaml.cs
- Check AppData folder permissions
- Look for alternative log locations in code

## Future Enhancements
- UI to view execution history
- Email/notification on execution failure
- Ability to pause/resume schedules globally
- Next execution time display in UI
- Execution timeout configuration
- Retry logic for failed executions
