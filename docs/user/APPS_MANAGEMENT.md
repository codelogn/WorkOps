# Apps Management - Complete Implementation

> **Currently hidden in shipped builds.** Apps Management is gated behind the
> `FeatureFlags.AppsAutomation` flag at `Experimental` maturity (see
> [Feature Flags Plan](../ms-store/FEATURE_FLAGS.md)) — its toolbar button, sidebar entry, dock tile,
> and quick-launch dropdown are all collapsed until it's promoted to `Stable`. This document
> describes the feature as implemented in code; it just isn't reachable from the UI right now.

## Overview

Apps Management is a Power Automate-like workflow automation system built into WinWork. It allows you to create, design, and execute automated workflows using visual components connected through a drag-and-drop designer.

## Table of Contents

1. [Features](#features)
2. [Components](#components)
3. [User Interface](#user-interface)
4. [Triggers](#triggers)
5. [Database Schema](#database-schema)
6. [Architecture](#architecture)
7. [Usage Examples](#usage-examples)

---

## Features

### ✅ Visual Workflow Designer
- Drag-and-drop component placement on canvas
- Visual connection lines between components
- Component palette with categorized components
- Save/load workflow designs with position persistence

### ✅ Component System
- 48 built-in components across 8 categories
- Extensible component architecture via `IAppComponent` interface
- Dependency injection support for components
- JSON-based configuration per component

### ✅ Connection System
- Visual connections with variable mapping (FromOutput → ToInput)
- Optional conditional data flow using conditions
- Dynamic line drawing that updates during drag operations
- Connection management (create, delete, edit)

### ✅ Trigger System
- **Cron Triggers**: Schedule app execution using cron expressions
- **Startup Triggers**: Execute apps when WinWork starts
- **Hotkey Triggers**: Execute apps with keyboard shortcuts
- Trigger management UI with enable/disable functionality

### ✅ Execution System
- App execution with full execution history
- Nested app invocation support (apps calling apps)
- Circular dependency detection
- Variable context merging between steps
- Error handling and logging

### ✅ Quick Launch
- GoToApp dropdown menu in main navigation
- Lists all active menu apps
- One-click app execution

---

## Components

### Logic Components

#### **VariableSet** 📝
Set a static value to a variable.

**Configuration:**
```json
{
  "VariableName": "MyVar",
  "Value": "Hello World"
}
```

**Outputs:** `{VariableName}: Value`

---

#### **Condition** 🔀
Branch execution based on a condition (If/Else).

**Configuration:**
```json
{
  "LeftOperand": "{{InputVar}}",
  "Operator": "equals",
  "RightOperand": "expected value",
  "TrueOutput": "Success",
  "FalseOutput": "Failed"
}
```

**Operators:** equals, notequals, contains, notcontains, startswith, endswith, greaterthan, lessthan, regex, empty, notempty

**Outputs:** `Result`, `BranchTaken`

---

#### **Wait** ⏸️
Pause execution for a specified duration.

**Configuration:**
```json
{
  "DurationMs": 5000
}
```

**Outputs:** `WaitedMs`

---

#### **InvokeApp** 📱
Call another app and pass variables.

**Configuration:**
```json
{
  "AppId": 5,
  "InputMappings": {
    "TargetVar": "{{SourceVar}}"
  }
}
```

**Outputs:** Outputs from invoked app

---

### Data Source Components

#### **HttpRequest** 📡
Make HTTP GET/POST/PUT/DELETE requests.

**Configuration:**
```json
{
  "Url": "https://api.example.com/data",
  "Method": "GET",
  "Headers": {
    "Authorization": "Bearer {{Token}}"
  },
  "Body": "{\"key\": \"{{Value}}\"}"
}
```

**Outputs:** `ResponseBody`, `StatusCode`, `Success`

---

#### **Database** 💾
Execute SQL queries on SQLite, MySQL, or PostgreSQL databases.

**Configuration:**
```json
{
  "DatabaseType": "sqlite",
  "ConnectionString": "Data Source=mydb.db",
  "Query": "SELECT * FROM Users WHERE Id = {{UserId}}"
}
```

**Outputs:** `Results`, `ResultCount`, `ResultsJson`, `Success`

---

#### **WebSearch** 🔍
Search Google, Bing, or DuckDuckGo.

**Configuration:**
```json
{
  "Query": "{{SearchTerm}}",
  "SearchEngine": "google",
  "MaxResults": 10
}
```

**Outputs:** `Results`, `ResultCount`, `SearchUrl`, `Success`

---

### Action Components

#### **DisplayModal** 💬
Show a message in a modal dialog.

**Configuration:**
```json
{
  "Title": "Alert",
  "Message": "Processing complete: {{Result}}"
}
```

**Outputs:** `Shown`

---

#### **Notification** 🔔
Show notifications via toast, email, Telegram, or sound.

**Configuration:**
```json
{
  "Type": "toast",
  "Title": "Notification",
  "Message": "Task completed: {{TaskName}}",
  
  // Email settings (if Type = "email" or "all")
  "EmailTo": "user@example.com",
  "SmtpHost": "smtp.gmail.com",
  "SmtpPort": 587,
  "SmtpUseSsl": true,
  "SmtpUsername": "sender@gmail.com",
  "SmtpPassword": "app-password",
  
  // Telegram settings (if Type = "telegram" or "all")
  "TelegramBotToken": "123456:ABC-DEF",
  "TelegramChatId": "123456789",
  
  // Sound settings (if Type = "sound" or "all")
  "SoundPath": "C:\\Windows\\Media\\notify.wav"
}
```

**Types:** toast, email, telegram, sound, all

**Outputs:** `Success`, `Title`, `Message`, `EmailSent`, `TelegramSent`, `SoundPlayed`

---

#### **TextToSpeech** 🔊
Convert text to spoken audio.

**Configuration:**
```json
{
  "Text": "{{Message}}",
  "Voice": "Microsoft David Desktop",
  "Rate": 0,
  "Volume": 100,
  "Async": false
}
```

**Outputs:** `Success`, `Text`, `Voice`

---

### Input Components

#### **Form** 📋
Display form fields and collect user input.

**Configuration:**
```json
{
  "Title": "User Input",
  "Fields": [
    {
      "Name": "Username",
      "Label": "Enter your name:",
      "Type": "text",
      "Required": true,
      "DefaultValue": ""
    },
    {
      "Name": "Age",
      "Label": "Enter your age:",
      "Type": "number",
      "Required": false
    }
  ]
}
```

**Outputs:** Individual field values + `FormData` (JSON)

---

### Additional Components

Beyond the original core components documented above, WinWork includes many more components organized by category:

#### Data Processing
| Component | Icon | Description |
|-----------|------|-------------|
| To Uppercase | 🔠 | Convert text to uppercase |
| To Lowercase | 🔡 | Convert text to lowercase |
| Trim | ✂️ | Trim whitespace from text |
| Replace | 🔁 | Replace text occurrences |
| Regex Match | 🔎 | Match text with regex pattern |
| Regex Replace | 🧵 | Replace text using regex |
| String Concat | 📎 | Concatenate strings |
| String Split | ✂️ | Split string into array |
| Array Map | 🗺️ | Map array items using a template |
| Array Unique | 🧊 | Remove duplicate array items |
| Array Reverse | 🔄 | Reverse array order |
| Array Filter | 🔍 | Filter array items |
| Array Join | 🔗 | Join array into string |
| Append to Array | ➕ | Add item to array |
| Append to String | ➕ | Append text to string |
| Get Property | 🧭 | Get a property using dot notation |
| Set Property | 🧱 | Set a property using dot notation |
| Merge Objects | 🧬 | Merge two objects |
| JSON Parse | 📋 | Parse JSON string into object |
| Validate Schema | ✅ | Validate object against a schema |
| Compose | 🧩 | Compose output from inputs |

#### Logic & Flow
| Component | Icon | Description |
|-----------|------|-------------|
| Switch | 🔀 | Multi-branch switching |
| Loop | 🔁 | Loop N times |
| Try/Catch | 🛟 | Handle errors and continue |
| Delay | ⏱️ | Pause execution for duration |
| Initialize Variable | 📝 | Initialize a variable |
| Set Variable | 📝 | Set a variable value |
| Increment Variable | ➕ | Increment a numeric variable |
| Decrement Variable | ➖ | Decrement a numeric variable |
| Variable Get | 📖 | Get a variable value |
| Math Operation | 🔢 | Perform math operations |

#### Utilities
| Component | Icon | Description |
|-----------|------|-------------|
| Format Date | 🗓️ | Format a date/time string |
| Parse Date | ⏰ | Parse date string into parts |
| Add Duration | ➕🕒 | Add duration to a date/time |
| Get Current DateTime | 🕐 | Get current date and time |
| Number Input | 🔢 | Collect numeric input |
| Text Input | 📝 | Collect text input from user |
| Text Output | 📄 | Display text output |

#### Files
| Component | Icon | Description |
|-----------|------|-------------|
| Read File | 📖 | Read a text file from a sandboxed path |
| Write File | ✍️ | Write text to a sandboxed path |

#### Databases
| Component | Icon | Description |
|-----------|------|-------------|
| SQL Query | 🗄️ | Execute SQL queries (SQLite/MySQL/PostgreSQL) |

---

## User Interface

### Apps Management Window

**Access:** Main navigation → Apps button

**Features:**
- List view of all apps with icons, descriptions, status
- Toolbar actions:
  - ➕ New App
  - ✏️ Edit
  - 🗑️ Delete
  - ▶️ Run
  - 🎨 Design (opens designer)
  - ⏰ Triggers (opens trigger management)
  - 📋 Components (opens component library)
  - 📊 History (opens execution history)
  - 🔄 Refresh

### App Designer Window

**Access:** Apps Management → Design button

**Layout:**
- **Left Panel:** Component palette (categorized: Logic, Logic & Flow, DataSource, Action, Data Processing, Utilities, Files, Databases)
- **Center Canvas:** Drag-drop area for designing workflows
- **Components:** Visual blocks with icons and names

**Actions:**
- **Add Component:** Click component in palette
- **Move Component:** Drag component on canvas
- **Configure:** Double-click component
- **Create Connection:** Right-click source component → select "Create Connection From Here" → click target component
- **Delete Component:** Right-click → Delete
- **Save Design:** Positions auto-saved

### Connection Editor Dialog

**Features:**
- Shows source and target step names
- **FromOutput:** Variable name from source component
- **ToInput:** Variable name for target component
- **Condition (Optional):** Conditional expression for data flow
- Help button with examples
- Validation for required fields

### Triggers Window

**Access:** Apps Management → Triggers button

**Features:**
- DataGrid showing all triggers for selected app
- Columns: Type, Cron Expression, Hotkey, Enabled, Created
- Actions:
  - Add Trigger
  - Edit
  - Delete
  - Toggle Enable

### Trigger Editor Dialog

**Trigger Types:**

1. **Cron** - Schedule using cron expressions
   - Expression format: `minute hour day month dayOfWeek`
   - Examples:
     - `*/5 * * * *` = Every 5 minutes
     - `0 9 * * *` = Daily at 9:00 AM
     - `0 */2 * * *` = Every 2 hours

2. **Startup** - Execute when WinWork starts
   - No additional configuration needed

3. **Hotkey** - Execute with keyboard shortcut
   - Format: `Ctrl+Alt+Key` or `Win+Shift+Key`
   - Examples: `Ctrl+Alt+A`, `Win+Shift+F`

### Component Library Window

**Features:**
- Browse all available components
- Filter by category or search
- Enable/disable components
- View component details
- Component icons and descriptions

### Execution History Window

**Features:**
- View all executions for selected app
- Filter by status (All, Success, Failed, Running)
- Show duration, triggered by, error messages
- Real-time status updates

### GoToApp Dropdown

**Location:** Main navigation bar (between Apps button and Settings)

**Features:**
- Lists all active menu apps
- Shows app icons and names
- One-click execution
- Auto-resets after execution

---

## Triggers

### Cron Scheduling

**Service:** `AppCronSchedulerService` (implements `ICronSchedulerService`)

**Features:**
- Parses cron expressions (5-field format)
- Schedules using `System.Threading.Timer`
- Auto-reschedules after execution
- Starts automatically on app startup

**Supported Patterns:**
- `* * * * *` - Every minute
- `*/N * * * *` - Every N minutes
- `0 H * * *` - Daily at hour H
- `0 */N * * *` - Every N hours

### Startup Triggers

**Execution:**
- Queries `GetStartupTriggersAsync()` during app initialization
- Executes apps in background tasks
- Non-blocking (doesn't delay UI startup)

### Hotkey Triggers

**Service:** `AppHotkeyService`

**Features:**
- Integrates with `IGlobalHotkeysService`
- Parses hotkey combos: `Ctrl+Alt+Key`, `Win+Shift+Key`
- Registers all active hotkey triggers at startup
- Executes apps when hotkey pressed

**Supported Modifiers:**
- Ctrl/Control
- Alt
- Shift
- Win/Windows

---

## Database Schema

### Tables

#### **ComponentTypes**
Component catalog with executor classes.

```sql
CREATE TABLE ComponentTypes (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL UNIQUE,
    Category TEXT NOT NULL,
    DisplayName TEXT NOT NULL,
    Description TEXT,
    Icon TEXT,
    ExecutorClass TEXT NOT NULL,
    IsEnabled INTEGER NOT NULL DEFAULT 1
)
```

#### **Apps**
Workflow definitions.

```sql
CREATE TABLE Apps (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL,
    Description TEXT,
    Icon TEXT,
    ShowInMenu INTEGER NOT NULL DEFAULT 0,
    RunAsService INTEGER NOT NULL DEFAULT 0,
    IsActive INTEGER NOT NULL DEFAULT 1,
    CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt TEXT
)
```

#### **AppSteps**
Component instances in workflows.

```sql
CREATE TABLE AppSteps (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AppId INTEGER NOT NULL,
    ComponentTypeId INTEGER NOT NULL,
    StepName TEXT NOT NULL DEFAULT '',
    StepOrder INTEGER NOT NULL DEFAULT 0,
    Configuration TEXT NOT NULL DEFAULT '{}',
    PositionX REAL NOT NULL DEFAULT 0,
    PositionY REAL NOT NULL DEFAULT 0,
    InvokedAppId INTEGER,
    FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE,
    FOREIGN KEY (ComponentTypeId) REFERENCES ComponentTypes(Id),
    FOREIGN KEY (InvokedAppId) REFERENCES Apps(Id)
)
```

#### **StepConnections**
Data flow connections between steps.

```sql
CREATE TABLE StepConnections (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AppId INTEGER NOT NULL,
    FromStepId INTEGER NOT NULL,
    ToStepId INTEGER NOT NULL,
    FromOutput TEXT NOT NULL DEFAULT '',
    ToInput TEXT NOT NULL DEFAULT '',
    Condition TEXT,
    FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE,
    FOREIGN KEY (FromStepId) REFERENCES AppSteps(Id) ON DELETE CASCADE,
    FOREIGN KEY (ToStepId) REFERENCES AppSteps(Id) ON DELETE CASCADE
)
```

#### **AppTriggers**
Trigger definitions (cron, startup, hotkey).

```sql
CREATE TABLE AppTriggers (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AppId INTEGER NOT NULL,
    TriggerType TEXT NOT NULL,
    TriggerConfig TEXT NOT NULL DEFAULT '{}',
    CronExpression TEXT,
    HotkeyCombo TEXT,
    IsEnabled INTEGER NOT NULL DEFAULT 1,
    CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (AppId) REFERENCES Apps(Id) ON DELETE CASCADE
)
```

#### **AppExecutionLog**
Execution history with nested execution support.

```sql
CREATE TABLE AppExecutionLog (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AppId INTEGER NOT NULL,
    TriggeredBy TEXT NOT NULL DEFAULT '',
    StartedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CompletedAt TEXT,
    Status TEXT NOT NULL DEFAULT 'Running',
    ErrorMessage TEXT,
    ExecutionData TEXT,
    ParentExecutionId INTEGER,
    FOREIGN KEY (AppId) REFERENCES Apps(Id),
    FOREIGN KEY (ParentExecutionId) REFERENCES AppExecutionLog(Id)
)
```

### Indexes

```sql
CREATE INDEX idx_app_steps_app_id ON AppSteps(AppId)
CREATE INDEX idx_step_connections_app_id ON StepConnections(AppId)
CREATE INDEX idx_app_triggers_app_id ON AppTriggers(AppId)
CREATE INDEX idx_execution_log_app_id ON AppExecutionLog(AppId, StartedAt DESC)
```

---

## Architecture

### Core Services

#### **IAppService** / **AppService**
- App CRUD operations
- App execution engine
- Circular dependency detection
- Variable context management
- Execution logging

#### **IComponentTypeService** / **ComponentTypeService**
- Component type management
- DI-based component instantiation using `IServiceProvider`
- Component enable/disable

#### **IAppStepService** / **AppStepService**
- Step CRUD operations
- Connection management
- Position persistence

#### **IAppTriggerService** / **AppTriggerService**
- Trigger CRUD operations
- Query active triggers by type

#### **ICronSchedulerService** / **AppCronSchedulerService**
- Cron expression parsing
- Timer-based scheduling
- App execution on schedule

#### **AppHotkeyService**
- Hotkey registration
- App execution on hotkey press

#### **IDatabaseMigrationService** / **DatabaseMigrationService**
- Automatic database migration
- Backup creation before migration
- Migration detection

### Component Architecture

**Base Interface:**
```csharp
public interface IAppComponent
{
    Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default);
}
```

**Registration:**
Components are registered in `ComponentTypes` table with `ExecutorClass` pointing to the implementation class. The `ComponentTypeService` uses reflection and DI to instantiate components.

**Execution Flow:**
1. App execution starts via `AppService.ExecuteAppAsync()`
2. Steps are retrieved and ordered
3. For each step:
   - Component is instantiated via DI
   - Configuration is loaded
   - Input variables from previous steps are passed
   - Component executes
   - Outputs are merged into context
4. Execution log is created

### UI Architecture

**Pattern:** MVVM (Model-View-ViewModel)

**Dependency Injection:** All services are registered via `ServiceCollectionExtensions` and accessed through `IServiceProvider`.

**Modal Service:** `IModalService` provides abstraction for WPF dialogs, allowing Core layer to show dialogs without WPF dependency.

---

## Usage Examples

### Example 1: Daily Weather Report

**Components:**
1. HttpRequest → Fetch weather data
2. VariableSet → Set location
3. Notification → Send email report

**Connection:**
- HttpRequest.ResponseBody → Notification.Message

**Trigger:**
- Cron: `0 8 * * *` (Daily at 8 AM)

### Example 2: Form Input to Database

**Components:**
1. Form → Collect user data
2. Database → Insert into SQLite
3. Notification → Confirm success

**Connections:**
- Form.Username → Database query parameter
- Form.Email → Database query parameter

### Example 3: Web Search Automation

**Components:**
1. VariableSet → Set search term
2. WebSearch → Search Google
3. Condition → Check if results found
4. Notification → Alert user

**Connections:**
- VariableSet.SearchTerm → WebSearch.Query
- WebSearch.ResultCount → Condition.LeftOperand

**Trigger:**
- Hotkey: `Ctrl+Alt+S`

### Example 4: Workflow Chaining

**App 1: Data Collector**
- Components: HttpRequest, Database
- Outputs: DataId

**App 2: Data Processor**
- Components: InvokeApp (App 1), TextToSpeech
- Connection: InvokeApp.DataId → TextToSpeech.Text

---

## Migration

The database migration runs automatically on first app startup after updating to a version with Apps Management.

**Process:**
1. App startup checks if `Apps` table exists
2. If not, migration is triggered
3. Backup created: `winwork_bk_YYYYMMDD_HHmmss.db`
4. All 6 tables created with indexes
5. 48 component types seeded
6. Setup window shows "Apps Management tables created successfully"

**Backup Location:** Same directory as `winwork.db`

---

## Configuration Examples

### Cron Trigger
```json
{
  "TriggerType": "Cron",
  "CronExpression": "0 9 * * *",
  "IsEnabled": true
}
```

### Email Notification
```json
{
  "Type": "email",
  "Title": "Daily Report",
  "Message": "Report generated successfully",
  "EmailTo": "user@example.com",
  "SmtpHost": "smtp.gmail.com",
  "SmtpPort": 587,
  "SmtpUseSsl": true,
  "SmtpUsername": "sender@gmail.com",
  "SmtpPassword": "app-specific-password"
}
```

### Database Query with Variables
```json
{
  "DatabaseType": "sqlite",
  "ConnectionString": "Data Source=C:\\data\\myapp.db",
  "Query": "INSERT INTO Logs (Message, Timestamp) VALUES ('{Message}', datetime('now'))"
}
```

---

## Future Enhancements

**Potential additions:**
- Loop components (ForEach, While)
- File operations (Read, Write, Copy, Move)
- Image processing components
- PDF generation
- Excel file operations
- API authentication flows (OAuth)
- Custom component development UI
- Workflow templates/marketplace
- Visual debugging with breakpoints
- Performance metrics per step

---

## Related Documentation

- [Architecture](../dev/ARCHITECTURE.md) - Overall system architecture
- [Development](../dev/DEVELOPMENT.md) - Development guidelines
- [Database](../dev/database.md) - Database details
- [User Manual](USER_MANUAL.md) - End-user documentation
