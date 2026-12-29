# WinWork Database Schema

## Overview

WinWork uses **SQLite** with **Entity Framework Core** for data persistence. The database file is located at `%AppData%\WinWork\workops.db` (override via `%AppData%\WinWork\database.config`) and is created automatically on first run with schema migrations applied. Installs from before the rename are migrated automatically: an existing `winwork.db` (and its `-wal`/`-shm` sidecars) is renamed to `workops.db` on first run.

---

## Tables

The database contains 18 tables:

| Table | Entity | Purpose |
|-------|--------|---------|
| Links | Link | All links, folders, notes, and other item types |
| Tags | Tag | Tag definitions with colors |
| LinkTags | LinkTag | Many-to-many link ↔ tag relationship |
| AppSettings | AppSettings | Global key-value application settings |
| HotNavs | HotNav | Hot navigation folder definitions |
| HotNavRoots | HotNavRoot | Root paths for each HotNav |
| Notifications | Notification | Activity log and system notifications |
| ComponentTypes | ComponentType | Component catalog for workflow automation |
| ComponentInstances | ComponentInstance | Reusable component instances with configuration |
| InstanceVersions | InstanceVersion | Version history for component instances |
| Apps | App | Workflow app definitions |
| AppVersions | AppVersion | Published workflow snapshots |
| AppSteps | AppStep | Individual steps (component instances) in a workflow |
| StepConnections | StepConnection | Data flow connections between steps |
| AppTriggers | AppTrigger | Cron/startup/hotkey trigger definitions |
| AppExecutionLogs | AppExecutionLog | Execution history with nested execution support |
| AppSpecificSettings | AppSetting | Per-app key-value settings |
| SyncTrackingEntries | SyncTrackingEntry | Sync status tracking per entity |

---

## Link Types (LinkType Enum)

| Value | Name | Description |
|-------|------|-------------|
| 0 | Folder | Container for other items |
| 1 | WebUrl | Web URL (HTTP/HTTPS) |
| 2 | FilePath | Local file path |
| 3 | Application | Application executable |
| 4 | FolderPath | Folder path (opens in Explorer and/or shells) |
| 5 | WindowsStoreApp | Windows Store app |
| 6 | SystemLocation | System location (Control Panel, Settings, shell:) |
| 7 | Notes | Freeform text notes |
| 8 | Terminal | Execute shell commands |
| 9 | Time | Deprecated — merged into ToDo; retained for back-compat |
| 10 | ToDo | Task item with completion tracking |
| 11 | WebView | Embedded mini-browser window |
| 12 | Slideshow | Multi-panel URL cycling with transitions |
| 13 | StickyNote | Floating sticky note with custom color/font |
| 14 | EventAutomation | Event monitor with response actions |
| 15 | WebService | Custom HTTP API calls |
| 16 | Terminals | Multi-session tabbed terminal workspace |
| 17 | Server | SSH / RDP connection profile |
| 18 | Whiteboard | Excalidraw infinite canvas |
| 19 | Spreadsheet | Excel-like free-form grid with sheet tabs |

---

## Entity Details

### Links

The main entity. Stores all item types (links, folders, notes, terminals, timers, etc.) distinguished by `Type`.

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| Name | string | Display name |
| Url | string? | Destination URL/path |
| Type | int | LinkType enum value |
| Command | string? | Terminal command |
| TerminalType | string? | Terminal type (cmd, powershell, etc.) |
| CronSchedule | string? | Cron expression for scheduled execution |
| EnableCronSchedule | bool | Whether cron schedule is active |
| Description | string? | Item description |
| Notes | string? | Freeform notes content |
| ParentId | int? (FK) | Self-referencing parent for hierarchy |
| SortOrder | int | Display order within parent |
| IconPath | string? | Custom icon path |
| CreatedAt | DateTime | Creation timestamp |
| UpdatedAt | DateTime | Last modified timestamp |
| LastAccessedAt | DateTime? | Last opened timestamp |
| AccessCount | int | Open count |
| IsExpanded | bool | Tree view expansion state |
| IsSelected | bool | Tree view selection state |
| IsHotclick | bool | Whether shown in Hotclicks tray menu |
| IsWinStartEnabled | bool | Auto-start with Windows |
| StartAt | DateTime? | Reminder/timer start time |
| PreviousStartAt | DateTime? | Previous reminder time |
| RecurrenceKind | int | Recurrence type for timers |
| NotifyBeforeMinutes | int | Reminder lead time |
| SnoozedUntil | DateTime? | Snooze timestamp |
| EnableReminder | bool | Whether reminder is active |
| MinutesInterval | int | Reminder interval |
| NotificationType | int | Notification delivery type |
| Status | string? | Item status (e.g., ToDo completion) |
| TrayMenuPlacement | string | Tray menu position |
| MenuPlacement | string | Comma-separated placements (e.g., "Dock") |
| FolderOpenTargets | string? | Comma-separated Folder Path open targets (e.g. `Explorer,PowerShell`); null/empty = Explorer only |
| SlideshowConfigJson | string? | JSON-serialized SlideshowConfig |
| StickyNoteColor | string? | Background color hex (e.g., #FFFACD) |
| StickyNoteFontColor | string? | Font/text color hex (e.g., #333311) |
| StickyNoteFontFamily | string? | Font family name |
| StickyNoteFontSize | double? | Font size in points |
| StickyNotePinned | bool | Sticky note always-on-top (desktop) |
| IsFavorite | bool | Whether the link is marked as favorite |
| EventAutomationConfigJson | string? | JSON-serialized EventAutomationConfig |
| WebServiceConfigJson | string? | JSON web service request config |
| TerminalsConfigJson | string? | JSON terminal workspace profiles |
| ServerConfigJson | string? | JSON SSH/RDP server connection config |
| WhiteboardConfigJson | string? | JSON: Excalidraw scene, checklist, template, background |
| WhiteboardSearchText | string? | Denormalized searchable text from board content |
| SpreadsheetConfigJson | string? | JSON: sheets, active sheet, sparse cells (Spreadsheet links) |
| SpreadsheetSearchText | string? | Denormalized searchable cell text (regenerated on spreadsheet save) |

`WhiteboardConfigJson` structure:

| Field | Description |
|-------|-------------|
| excalidrawData | JSON string: elements, appState, files |
| checklistItems | Array of `{ text, done }` |
| selectedTemplate | First-open template key (`blank`, `kanban`, …) |
| backgroundPattern | `grid`, `dots`, `none`, `transparent` |
| backgroundColor | Hex color (e.g. `#f8f9fa`) |

`SpreadsheetConfigJson` structure:

| Field | Description |
|-------|-------------|
| sheets | Array of sheets (`id`, `name`, `cells`, `columnCount`, `rowCount`) |
| activeSheetId | Id of the currently active sheet tab |
| cells (per sheet) | Sparse list of `{ r, c, value }` — only non-empty cells; row/col are 0-based |
| columnCount / rowCount | Grid size (defaults: 26 × 50) |

### WhiteboardSnapshots

Named point-in-time saves for whiteboard links.

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Snapshot id |
| LinkId | int (FK) | Whiteboard link |
| Name | string | User-defined snapshot name |
| SceneJson | string | Full scene JSON at save time |
| CreatedAt | DateTime | UTC timestamp |

### Tags

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| Name | string | Tag name |
| Color | string | Hex color code |
| Description | string? | Tag description |
| CreatedAt | DateTime | Creation timestamp |
| UpdatedAt | DateTime | Last modified timestamp |

### LinkTags (Composite Key: LinkId + TagId)

| Column | Type | Description |
|--------|------|-------------|
| LinkId | int (FK) | References Links.Id |
| TagId | int (FK) | References Tags.Id |
| CreatedAt | DateTime | Assignment timestamp |

### Notifications

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| Title | string | Notification title |
| Message | string | Notification message |
| NotificationType | int | Type code |
| LinkId | int? (FK) | Related link (optional) |
| CreatedAt | DateTime | Creation timestamp |
| ReadAt | DateTime? | When marked as read |
| Status | string? | Status flag |

### HotNavs

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| Name | string | HotNav name |
| IncludeFiles | bool | Include files in navigation |
| MaxDepth | int? | Maximum folder depth |
| SortOrder | int | Display order |
| CreatedAt | DateTime | Creation timestamp |
| UpdatedAt | DateTime | Last modified timestamp |

### HotNavRoots

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| HotNavId | int (FK) | References HotNavs.Id |
| Path | string | Root folder path |
| SortOrder | int | Display order |
| CreatedAt | DateTime | Creation timestamp |
| UpdatedAt | DateTime | Last modified timestamp |

### AppSettings (Global)

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| Key | string | Setting key |
| Value | string | Setting value |
| Description | string? | Setting description |
| UpdatedAt | DateTime | Last modified timestamp |

### Apps

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| Name | string | App/workflow name |
| Description | string | App description |
| ShowInMenu | bool | Show in GoToApp dropdown |
| RunAsService | bool | Can be triggered by automation |
| Icon | string | Display icon |
| IsActive | bool | Whether app is active |
| DraftVersion | int | Current draft version number |
| PublishedVersion | int? | Last published version number |
| CreatedAt | DateTime | Creation timestamp |
| UpdatedAt | DateTime | Last modified timestamp |

### AppSteps

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| AppId | int (FK) | References Apps.Id |
| ComponentTypeId | int (FK) | References ComponentTypes.Id |
| StepName | string | Step display name |
| StepOrder | int | Execution order |
| Configuration | string | JSON configuration |
| PositionX | double | Canvas X position |
| PositionY | double | Canvas Y position |
| ComponentInstanceId | int? (FK) | Shared component instance |
| InstanceVersion | int? | Pinned instance version |
| InvokedAppId | int? (FK) | For InvokeApp steps |

### StepConnections

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| AppId | int (FK) | References Apps.Id |
| FromStepId | int (FK) | Source step |
| ToStepId | int (FK) | Target step |
| OutputMappingsJson | string | JSON array of output mappings |
| ConnectionCondition | string? | Conditional expression |
| Priority | int | Execution priority |

### AppTriggers

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| AppId | int (FK) | References Apps.Id |
| TriggerType | string | "cron", "startup", or "hotkey" |
| TriggerConfig | string | Configuration JSON |
| CronExpression | string? | Cron schedule expression |
| HotkeyCombo | string? | Keyboard shortcut |
| IsEnabled | bool | Whether trigger is active |
| CreatedAt | DateTime | Creation timestamp |

### AppExecutionLogs

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| AppId | int (FK) | References Apps.Id |
| TriggeredBy | string | What initiated execution |
| StartedAt | DateTime | Execution start time |
| CompletedAt | DateTime? | Execution end time |
| Status | string | Running, Success, Failed |
| ErrorMessage | string? | Error details |
| ExecutionData | string? | Runtime data JSON |
| ParentExecutionId | int? (FK) | For nested app invocations |

### ComponentTypes

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| Name | string | Internal name |
| Category | string | Logic, DataSource, Action, Input, etc. |
| DisplayName | string | UI display name |
| Description | string | Component description |
| Icon | string | Display icon |
| ConfigSchema | string | JSON schema for configuration |
| IsBuiltIn | bool | System-provided component |
| IsEnabled | bool | Whether available for use |
| ExecutorClass | string | C# class name for execution |
| CreatedAt | DateTime | Creation timestamp |
| UpdatedAt | DateTime | Last modified timestamp |

### ComponentInstances

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| ComponentTypeId | int (FK) | References ComponentTypes.Id |
| Name | string | Instance name |
| Description | string? | Instance description |
| Configuration | string | JSON configuration |
| Icon | string? | Custom icon |
| Color | string? | Custom color |
| Version | int | Current version number |
| CreatedAt | DateTime | Creation timestamp |
| UpdatedAt | DateTime | Last modified timestamp |

### InstanceVersions

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| ComponentInstanceId | int (FK) | References ComponentInstances.Id |
| VersionNumber | int | Version number |
| Configuration | string | Snapshot of configuration |
| ChangeNotes | string? | Version notes |
| CreatedAt | DateTime | Creation timestamp |

### AppVersions

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| AppId | int (FK) | References Apps.Id |
| VersionNumber | int | Version number |
| WorkflowJson | string | Full workflow snapshot |
| ReleaseNotes | string? | Version notes |
| IsActive | bool | Whether this version is active |
| PublishedBy | string? | Who published |
| PublishedAt | DateTime | Publication timestamp |

### AppSpecificSettings

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| AppId | int (FK) | References Apps.Id |
| Key | string | Setting key |
| Value | string | Setting value |
| UpdatedAt | DateTime | Last modified timestamp |

### SyncTrackingEntries

| Column | Type | Description |
|--------|------|-------------|
| Id | int (PK) | Auto-increment primary key |
| EntityType | string | Entity name (Link, Tag, etc.) |
| LocalId | int | Local entity ID |
| ServerId | int? | Server-side ID |
| Status | int | SyncStatus enum (0=Synced, 1=PendingPush, 2=Conflicted, 3=PulledFromServer, 4=NewLocal) |
| ServerSyncVersion | long | Server version counter |
| LastPushedAt | DateTime? | Last push timestamp |
| LastPulledAt | DateTime? | Last pull timestamp |
| LocalModifiedAt | DateTime? | Local modification timestamp |
| ConflictServerData | string? | Server data during conflict |
| ConflictLocalData | string? | Local data during conflict |
| ConflictAction | string? | Resolution action taken |
| PendingAction | string | Pending sync action |
| IsDeleted | bool | Soft-delete flag |

---

## Key Relationships

- **Links** → self-referencing hierarchy via `ParentId`
- **Links** ↔ **Tags** → many-to-many via **LinkTags**
- **Apps** → has many **AppSteps**, **AppTriggers**, **AppVersions**, **AppSettings**
- **AppSteps** → belongs to **ComponentType**, optionally to **ComponentInstance**
- **AppSteps** ↔ **AppSteps** → connected via **StepConnections**
- **AppExecutionLogs** → self-referencing via `ParentExecutionId` for nested executions
- **ComponentInstances** → has many **InstanceVersions**
- **HotNavs** → has many **HotNavRoots**

## Performance indexes (Links)

Applied automatically on startup via `EnsureSchemaUpdatesAsync`:

| Index | Column(s) | Used by |
|-------|-----------|---------|
| `IX_Links_Type_StartAt` | Type, StartAt | Reminder polling |
| `IX_Links_IsWinStartEnabled` | IsWinStartEnabled | Windows startup links |
| `IX_Links_EnableCronSchedule` | EnableCronSchedule | Cron scheduler |
| `IX_Links_StickyNotePinned` | StickyNotePinned | Pinned sticky notes at launch |
| `IX_Links_IsHotclick` | IsHotclick | Hotclicks filtering |
| `IX_Links_IsFavorite` | IsFavorite | Favorites bar |

## Migrations

- Managed via EF Core `MigrateAsync()` plus manual `EnsureSchemaUpdatesAsync()` on every startup
- Database auto-created on first run with seed data (sample folders and component types)
- **SchemaRevision** — `DatabaseConfiguration.SchemaRevision` is currently **7** (revision 7 creates tables that were missing on databases made new by revision 6, such as `SyncTrackingEntries`: `GetMissingTablesAsync` now compares the whole EF model with `sqlite_master`; revision 6 added the LAN sync tables; revision 5 forces existing installs to re-run schema work for `Links.NotesSearchText` and its backfill from `Notes`; revision 4 added `Links.FolderOpenTargets` for multi-select Folder Path open targets; revision 3 added `Links.SpreadsheetSearchText`; revision 2 added `Links.SpreadsheetConfigJson`). Stored in the `App.SchemaRevision` setting so pending manual schema work is detected on upgrade
- **Column reconciliation** — on **every** startup (fast and full paths), `ReconcileMissingColumnsAsync()` diffs the EF model against `PRAGMA table_info` for each table and `ALTER TABLE ADD COLUMN`s any missing columns. This self-heals schema drift so a mapped column added without bumping `SchemaRevision` cannot cause a `no such column` failure. Bump `SchemaRevision` only when a step needs data backfill or must run in the full path
- **Pre-migration backup**: automatic (default) or prompted when schema work is required; if backup fails, user must confirm before migration proceeds
- Failed schema steps block startup (`Success=false`); `App.SchemaRevision` is not advanced until all steps succeed
- Backup files: `winwork_bk_YYYYMMDD_HHmmss.db` in `Documents\WinWork\Backups` (or custom **BackupFolder**)
- **Integrity check** (`PRAGMA integrity_check`) runs before migration; failures block DDL
- **Logs**: `%AppData%\WinWork\winwork_db_init.log`, `%AppData%\WinWork\logs\startup\latest.log`
- Database location: `%AppData%\WinWork\workops.db`
