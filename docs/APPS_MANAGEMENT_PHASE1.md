# Apps Management - Phase 1 Implementation

## What's Been Implemented

### 1. Database Models (WinWork.Models)
Created core data models for the Apps Management feature:

- **ComponentType.cs** - Defines types of components (HTTP Request, Display Modal, etc.)
- **App.cs** - Represents an app/workflow with menu and service options
- **AppStep.cs** - Individual steps (component instances) in an app
- **StepConnection.cs** - Connections between steps showing data flow
- **AppTrigger.cs** - Defines how service apps are triggered (cron, startup, hotkey)
- **AppExecutionLog.cs** - Logs app execution history with nested execution support

### 2. Core Interfaces (WinWork.Core/Interfaces)
Defined service contracts:

- **IAppComponent.cs** - Interface for all component implementations
- **IAppService.cs** - Service for app CRUD and execution
- **IComponentTypeService.cs** - Service for managing component types
- **IAppStepService.cs** - Service for managing steps and connections

### 3. Basic Components (WinWork.Core/Components)
Implemented starter components:

- **VariableSetComponent** - Sets a static value to a variable
- **DisplayModalComponent** - Shows a message dialog
- **WaitComponent** - Delays execution

### 4. Database Migration Tool
Created **tools/add-apps-tables** to:
- Add 6 new tables to the SQLite database
- Create proper indexes for performance
- Seed 7 initial component types

### 5. Automatic Migration Service
Created **DatabaseMigrationService** that:
- **Auto-runs on app startup** if migration is needed
- **Creates backup** before migration (format: `winwork_bk_YYYYMMDD_HHmmss.db`)
- **Checks if migration is needed** by detecting if Apps table exists
- **Runs asynchronously** during app initialization
- **Shows progress** in the setup window
- **Safe and non-destructive** - only runs once

## Database Schema

```
ComponentTypes
├─ Component catalog (HTTP Request, Display Modal, etc.)

Apps
├─ Your workflows
├─ Can be Menu App, Service App, or both

AppSteps
├─ Individual steps in a workflow
├─ References ComponentTypes
├─ Can invoke other Apps

StepConnections
├─ Data flow between steps
├─ Maps output → input variables
├─ Optional conditions

AppTriggers
├─ How service apps start
├─ Cron, Startup, Hotkey

AppExecutionLog
├─ Execution history
├─ Supports nested app invocations
```

## Next Steps (Phase 2)

1. **Implement Services**
   - AppService with execution engine
   - ComponentTypeService with component factory
   - AppStepService for CRUD operations

2. **UI Windows**
   - Apps Management window (list/CRUD)
   - Component Library window
   - App Designer canvas (basic version)

3. **Additional Components**
   - HttpRequestComponent
   - ConditionComponent
   - NotificationComponent
   - InvokeAppComponent

4. **Integration**
   - Add "Apps" menu to MainWindow
   - Wire up service registration
   - Connect to existing notification system

## How to Run Migration

**Automatic (Recommended):**
The migration runs automatically when you start WinWork:
1. On first startup after updating, the app detects missing Apps tables
2. Creates a backup: `%LocalAppData%\WinWork\winwork_bk_YYYYMMDD_HHmmss.db`
3. Runs migration automatically
4. Shows "Migrating database for Apps Management..." in setup window
5. Completes in 1-2 seconds

**Manual (Optional):**
You can also run the migration tool manually:
```bash
cd tools/add-apps-tables
dotnet run
```

## Backup Location

Database backups are saved in:
```
%LocalAppData%\WinWork\winwork_bk_YYYYMMDD_HHmmss.db
```

Example: `winwork_bk_20251220_143022.db`

## Component Configuration Examples

### Variable Set
```json
{
  "variableName": "message",
  "value": "Hello World"
}
```

### Display Modal
```json
{
  "title": "Alert",
  "message": "Value is {{variableName}}"
}
```

### Wait
```json
{
  "seconds": 5
}
```

## Architecture Notes

- **SQLite Performance**: Optimized with indexes, no performance concerns for desktop app
- **Component System**: Modular, extensible design
- **App Invocation**: Supports nested app execution with circular dependency protection
- **Variable Mapping**: Simple key-value dictionary with string interpolation
- **Execution Engine**: Will support sequential and parallel execution modes

## Files Created

**Models (6 files):**
- src/WinWork.Models/ComponentType.cs
- src/WinWork.Models/App.cs
- src/WinWork.Models/AppStep.cs
- src/WinWork.Models/StepConnection.cs
- src/WinWork.Models/AppTrigger.cs
- src/WinWork.Models/AppExecutionLog.cs

**Interfaces (4 files):**
- src/WinWork.Core/Interfaces/IAppComponent.cs
- src/WinWork.Core/Interfaces/IAppService.cs
- src/WinWork.Core/Interfaces/IComponentTypeService.cs
- src/WinWork.Core/Interfaces/IAppStepService.cs

**Components (3 files):**
- src/WinWork.Core/Components/VariableSetComponent.cs
- src/WinWork.Core/Components/DisplayModalComponent.cs
- src/WinWork.Core/Components/WaitComponent.cs

**Migration Tool (2 files):**
- tools/add-apps-tables/AddAppsTables.csproj
- tools/add-apps-tables/Program.cs

**Migration Service (1 file):**
- src/WinWork.Core/Services/DatabaseMigrationService.cs

**Integration (2 files modified):**
- src/WinWork.Core/ServiceCollectionExtensions.cs
- src/WinWork.UI/App.xaml.cs

**Total: 16 new files, 2 modified files**
