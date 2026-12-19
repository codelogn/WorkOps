# WinWork Architecture Documentation

## Overview

WinWork is built using the MVVM (Model-View-ViewModel) pattern with .NET 9, WPF, Entity Framework Core, and SQLite. The application follows clean architecture with clear separation of concerns.

---

## Project Structure

```
WinWork.sln
│
├── src/
│   ├── WinWork.UI/              # Presentation Layer (WPF)
│   │   ├── Views/               # XAML windows and user controls
│   │   │   └── Apps/            # Workflow editor views
│   │   ├── ViewModels/          # View logic and data binding (14 files)
│   │   ├── Controls/            # Custom WPF controls (TaskbarSearchBar)
│   │   ├── Converters/          # XAML value converters
│   │   ├── Notifications/       # Toast/reminder notification infrastructure
│   │   ├── Services/            # UI-specific services
│   │   ├── Styles/              # XAML styles and themes
│   │   ├── Utils/               # UI helper utilities
│   │   └── wwwroot/             # Static web assets (WebView2)
│   │
│   ├── WinWork.Core/            # Business Logic Layer
│   │   ├── Interfaces/          # 19 service contracts
│   │   ├── Services/            # 31 service implementations
│   │   ├── Components/          # 48 workflow component executors
│   │   └── Utils/               # Core utilities
│   │
│   ├── WinWork.Data/            # Data Access Layer
│   │   ├── Context/             # EF DbContext (18 DbSets)
│   │   ├── Repositories/        # Repository pattern implementations
│   │   └── Migrations/          # EF Core auto-migrations
│   │
│   └── WinWork.Models/          # Domain Models
│       ├── Link.cs              # Core entity (40+ properties)
│       ├── LinkType.cs          # 14-value enum
│       ├── Tag.cs, LinkTag.cs
│       ├── HotNav.cs, HotNavRoot.cs
│       ├── Notification.cs
│       ├── AppSettings.cs, AppSetting.cs
│       ├── App.cs, AppVersion.cs
│       ├── AppStep.cs, StepConnection.cs, OutputMapping.cs
│       ├── AppTrigger.cs, AppExecutionLog.cs
│       ├── ComponentType.cs, ComponentInstance.cs, InstanceVersion.cs
│       └── SlideshowConfig.cs   # SlideshowLayout, SlideTransition enums
│
├── docs/                         # Documentation
└── tools/                        # Database utilities and scripts
```

---

## Architecture Layers

### 1. Presentation Layer (WinWork.UI)

**Responsibility:** User interface and user interaction via WPF + WebView2.

**Views (20 top-level + 9 Apps):**
- `MainWindow.xaml` — Primary application window with link tree, search, sidebar panels
- `LinkDialog.xaml` — Add/Edit dialog with per-type field visibility
- `NotificationsWindow.xaml` — Notification history viewer
- `NotificationOverlayWindow.xaml` — Overlay notification popup
- `TagManagementDialog.xaml` — Tag CRUD
- `SettingsWindow.xaml` — App settings with storage mode, sync, MCP
- `NotesWindow.xaml` — Rich-text notes editor
- `StickyNoteWindow.xaml` — Floating sticky note with custom color/font
- `SlideshowWindow.xaml` — Multi-panel URL slideshow with full-screen mode
- `WinWorkWebViewWindow.xaml` — Embedded browser (WebView2)
- `TimesWindow.xaml` — Time/reminder management
- `ToDoWindow.xaml` — Task list management
- `HotclicksWindow.xaml` — Quick-access favorites panel
- `HotNavsWindow.xaml` — Hot Navigation panel management
- `HotNavEditWindow.xaml` — HotNav group editor
- `SyncConflictWindow.xaml` — Sync conflict resolution UI
- `GlobalSearchWindow.xaml` — Cross-type search overlay
- `EdgeDockWindow.xaml` — Edge-docked sidebar panel
- `DockSearchResultsWindow.xaml` — Search results in docked panel
- `TaskbarSearchBar.xaml` — Global search overlay triggered by hotkey
- `Views/Apps/` — Workflow canvas, step editor, trigger editor, execution viewer

**ViewModels (14 files):**
- `MainWindowViewModel` — Link tree, search, import/export, all main commands
- `LinkDialogViewModel` — Add/edit with type-specific validation
- `LinkTreeItemViewModel` — Tree node wrapper with expand/collapse
- `NotificationsViewModel`, `TagManagementViewModel`
- `NotesViewModel`, `TimesViewModel`, `ToDoViewModel`
- `HotclicksViewModel`, `GlobalSearchViewModel`
- `SlideshowPanelViewModel`, `WebViewWindowViewModel`
- `StickyNoteViewModel` — Sticky note color, font, auto-save
- `LinkTypeProvider` — Display metadata for all 14 link types

**Custom Controls:**
- `TaskbarSearchBar` — Global search overlay triggered by hotkey

**Value Converters:**
- `BoolToVisibilityConverter`, `ZeroToCollapsedConverter`
- `NullToVisibilityConverter`, `NotNullToVisibilityConverter`
- `LinkTypeToVisibilityConverter`, `LinkTypeToIconConverter`

---

### 2. Business Logic Layer (WinWork.Core)

**Responsibility:** Application logic, validation, and orchestration.

**19 Service Interfaces (in Interfaces/):**

| Interface | Purpose |
|-----------|---------|
| `ILinkService` | Link CRUD, tree operations, search, startup items; flat load + `LinkTreeBuilder` for main tree |
| `ITagService` | Tag CRUD, link-tag associations |
| `ILinkOpenerService` | Opens links by type (fires UI events for Notes/WebView/Slideshow) |
| `INotificationService` | Activity logging, unread count, mark-read |
| `IHotNavService` | Hot Navigation panel CRUD |
| `IImportExportService` | Browser import (Chrome/Firefox/Edge), multi-format export |
| `IModalService` | Modal dialogs (MessageBox, InputBox) |
| `IToastService` | Windows toast/balloon notifications for reminders |
| `IGlobalHotkeysService` | Win32 global hotkey registration |
| `ISystemTrayService` | System tray icon, menu, balloon tips |
| `IMcpServerService` | MCP (Model Context Protocol) server for AI integration |
| `IBrowserBridgeService` | Loopback HTTP API for the browser extension (see [BROWSER_BRIDGE.md](BROWSER_BRIDGE.md)) |
| `IStorageConfiguration` | Storage mode management (Local/Remote/Sync) |
| `ISyncService` | Bidirectional sync with conflict resolution |
| `IRemoteApiClient` | HTTP/JWT client for remote API |
| `IAppService` | Workflow app CRUD, execution, versioning |
| `IAppStepService` | Workflow step and connection management |
| `IAppTriggerService` | Trigger management (manual, cron, startup, webhook) |
| `ICronSchedulerService` | Cron expression parsing and scheduled execution |
| `IComponentTypeService` | Component type registry (48 types) |
| `IComponentInstanceService` | Reusable component instances with versioning |
| `IAppComponent` | Interface for component executor implementations |

**48 Workflow Components (in Components/):**

| Category | Components |
|----------|-----------|
| Logic | If/Else, Switch, Loop, ForEach, Delay, TryCatch, Parallel, Sequence, Break, GoTo, Counter |
| DataSource | HttpRequest, ReadFile, WriteFile, Database, JsonParse, CsvParse, ApiCall, ScrapeWeb, ReadClipboard |
| Action | RunProcess, OpenUrl, SendEmail, SendNotification, ShowDialog, CopyFile, MoveFile, DeleteFile, ZipFiles, PlaySound, TextToSpeech, RunPowerShell, SetClipboard, RunApp |
| Input | TextInput, NumberInput, DropdownInput, FilePickerInput, DatePickerInput, ConfirmInput |
| String | StringReplace, StringSplit, StringJoin, RegexMatch, StringFormat, StringTrim |
| Array | ArrayFilter, ArraySort, ArrayMap, ArrayReduce |
| Variable | SetVariable, GetVariable, MathOperation |

---

### 3. Data Access Layer (WinWork.Data)

**Responsibility:** Database operations and persistence via EF Core + SQLite.

**AppDbContext — 18 DbSets:**

| DbSet | Table |
|-------|-------|
| `Links` | Hierarchical link tree (all 14 types) |
| `Tags` | Color-coded tags |
| `LinkTags` | Many-to-many link-tag join table |
| `AppSettings` | Key-value application settings |
| `HotNavs` | Hot Navigation panels |
| `HotNavRoots` | Root items within HotNav panels |
| `Notifications` | Activity log entries |
| `ComponentTypes` | Registered workflow component types |
| `ComponentInstances` | Reusable shared component instances |
| `InstanceVersions` | Component instance version history |
| `Apps` | Workflow definitions |
| `AppVersions` | Workflow version snapshots |
| `AppSteps` | Steps within a workflow |
| `StepConnections` | Edges connecting workflow steps |
| `AppTriggers` | Workflow trigger configurations |
| `AppExecutionLogs` | Workflow execution history |
| `AppSpecificSettings` | Per-app configuration |
| `SyncTrackingEntries` | Per-entity sync dirty tracking |

**Repositories:**
- `ILinkRepository` / `LinkRepository` — Link CRUD with hierarchical queries
- `ITagRepository` / `TagRepository` — Tag persistence and link-tag mapping
- `INotificationRepository` / `NotificationRepository` — Notification logging and queries
- `IAppSettingsRepository` / `AppSettingsRepository` — Key-value settings
- Additional repositories for App, HotNav, Component entities

**Database:** SQLite file (`linker.db`) in the application data folder. Auto-created with migrations on first run.

---

### 4. Domain Models (WinWork.Models)

**Link** — The core entity with 45+ properties supporting all 14 link types:
- Common: Id, Name, Url, Type, Description, Notes, ParentId, SortOrder, IconPath
- Tracking: CreatedAt, UpdatedAt, LastAccessedAt, AccessCount
- UI State: IsExpanded, IsSelected
- Features: IsHotclick, IsWinStartEnabled, TrayMenuPlacement, MenuPlacement, FolderOpenTargets
- Terminal: Command, TerminalType, CronSchedule, EnableCronSchedule
- Time: StartAt, PreviousStartAt, RecurrenceKind, NotifyBeforeMinutes, SnoozedUntil
- Reminder: EnableReminder, MinutesInterval, NotificationType
- ToDo: Status
- Slideshow: SlideshowConfigJson
- StickyNote: StickyNoteColor, StickyNoteFontColor, StickyNoteFontFamily, StickyNoteFontSize

**LinkType Enum (14 values):**

| Value | Type | Description |
|-------|------|-------------|
| 0 | Folder | Container for nested links |
| 1 | WebUrl | HTTP/HTTPS URL → browser |
| 2 | FilePath | Local file → default app |
| 3 | Application | Executable → launch with args |
| 4 | FolderPath | Directory → Explorer and/or shells (FolderOpenTargets) |
| 5 | WindowsStoreApp | UWP app URI |
| 6 | SystemLocation | Control Panel / Settings URI |
| 7 | Notes | Rich-text notes (no URL) |
| 8 | Terminal | Shell commands (PowerShell/Bash/CMD) |
| 9 | Time | Scheduled reminder with recurrence |
| 10 | ToDo | Task with status tracking |
| 11 | WebView | Embedded browser (WebView2) |
| 12 | Slideshow | Multi-panel URL slideshow |
| 13 | StickyNote | Floating sticky note with custom color/font |
| 14 | Whiteboard | Excalidraw canvas (WebView2 React app) |

**Whiteboard architecture:** `WhiteboardWindow` hosts WebView2 → virtual host `whiteboard.local` → `wwwroot/whiteboard-app/dist`. `WhiteboardBridge` handles auto-save, snapshots, export, screen snip, and AI callbacks. Config in `WhiteboardConfigJson`; see [WHITEBOARD.md](../user/WHITEBOARD.md).

---

## Design Patterns

### MVVM Pattern

**Model:** Domain entities in WinWork.Models
**View:** XAML in WinWork.UI/Views — data-bound to ViewModel properties and commands
**ViewModel:** UI logic in WinWork.UI/ViewModels — inherits `ViewModelBase` (INotifyPropertyChanged), uses `RelayCommand`/`AsyncRelayCommand`, no direct View references

### Dependency Injection

Services are registered in `ServiceCollectionExtensions`:

```csharp
// Singleton — shared across entire app lifetime
services.AddSingleton<ILinkOpenerService, LinkOpenerService>();
services.AddSingleton<ISystemTrayService, UnifiedTrayService>();
services.AddSingleton<IGlobalHotkeysService, GlobalHotkeysService>();
services.AddSingleton<IMcpServerService, McpServerService>();

// Scoped — per logical operation
services.AddScoped<ILinkService, LinkService>();
services.AddScoped<ITagService, TagService>();
services.AddScoped<INotificationService, NotificationService>();

// Transient — new instance each time
services.AddTransient<MainWindowViewModel>();

// DbContext — Scoped
services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(connectionString),
    ServiceLifetime.Scoped);
```

### Repository Pattern

Abstracts EF Core from business logic:
```csharp
public interface ILinkRepository
{
    Task<IEnumerable<Link>> GetAllAsync();
    Task<Link?> GetByIdAsync(int id);
    Task<Link> AddAsync(Link link);
    Task<Link> UpdateAsync(Link link);
    Task DeleteAsync(int id);
}
```

### Async/Await

All I/O operations are async. ViewModels use async commands to keep the UI responsive:
```csharp
private async Task LoadLinksAsync()
{
    IsLoading = true;
    try
    {
        var links = await _linkService.GetAllLinksAsync();
        RootLinks.Clear();
        foreach (var link in links)
            RootLinks.Add(new LinkTreeItemViewModel(link));
    }
    finally
    {
        IsLoading = false;
    }
}
```

---

## WPF-Specific Patterns

### StaticResource Loading Order

Resources must be added **before** `InitializeComponent()`:

```csharp
public NotificationsWindow(NotificationsViewModel viewModel)
{
    Resources.Add("MyConverter", new MyConverter());  // 1. Resources FIRST
    InitializeComponent();                            // 2. XAML parse (StaticResource lookups here)
    DataContext = viewModel;                           // 3. DataContext last
}
```

### Window Construction with DI

Windows with constructor parameters need manual construction:

```csharp
var scope = services.CreateScope();
var viewModel = scope.ServiceProvider.GetService<NotificationsViewModel>();
var window = new NotificationsWindow(viewModel);
window.Closed += (_, __) => scope.Dispose();
window.Show();
```

---

## Data Flow Example

**Opening a link:**

1. User double-clicks a tree item in `MainWindow`
2. `MainWindowViewModel.OpenLinkAsync()` calls `ILinkService.OpenLinkAsync(id)`
3. `LinkService` retrieves the `Link` entity and calls `ILinkOpenerService.OpenAsync(link)`
4. `LinkOpenerService` inspects `link.Type`:
   - WebUrl/FilePath/Application/FolderPath/WindowsStoreApp/SystemLocation → `Process.Start()`
   - Notes → raises `NotesOpenRequested` event → MainWindow opens `NotesWindow`
   - WebView → raises `WebViewOpenRequested` event → MainWindow opens `WebViewWindow`
   - Slideshow → deserializes `SlideshowConfigJson`, raises `SlideshowOpenRequested` → opens `SlideshowWindow`
   - StickyNote → raises `StickyNoteOpenRequested` event → MainWindow opens `StickyNoteWindow`
   - Terminal → launches terminal process with `Command` and `TerminalType`
5. `LinkService` updates `LastAccessedAt` and `AccessCount`
6. `NotificationService.LogAsync()` records the activity

---

## Storage Architecture

### Three Storage Modes

| Mode | Data Location | API | Sync |
|------|--------------|-----|------|
| **LocalOnly** | SQLite (`linker.db`) | No | No |
| **RemoteOnly** | Flask/MySQL API | Yes | No |
| **LocalWithSync** | SQLite + API | Yes | Bidirectional |

### Sync Flow (LocalWithSync)

1. Local changes are marked dirty via `ISyncService.MarkDirtyAsync()`
2. `SyncAsync()` acquires server lock → pushes dirty entities → pulls server changes
3. Conflicts detected when both sides modified the same entity
4. `SyncConflictWindow` lets user choose: KeepServer, KeepClient, Merge, or SaveAsCopy
5. Auto-sync timer polls at configurable intervals (default 300s)

---

## Error Handling

### FileLogger
- Writes to `logs/debug/WinWork_YYYYMMDD.log`
- Auto-cleanup of logs older than 3 days
- Captures exception stack traces and diagnostic info

### User Feedback
- `IModalService` for critical errors and confirmations
- `IToastService` for success/info balloon tips
- `INotificationService` for persistent activity logging
- Inline validation in `LinkDialogViewModel`

---

## Performance

- **Async I/O** — all database and network operations are non-blocking
- **Virtual scrolling** — large link trees use virtualized panels
- **Search debouncing** — real-time search waits for typing pause
- **Lazy child loading** — tree nodes load children on expand
- **EF Core indexes** on ParentId, Type for fast hierarchical queries
- **Connection pooling** via EF Core SQLite provider

---

## Technology Stack

| Layer | Technology |
|-------|-----------|
| Framework | .NET 9 (net9.0-windows10.0.19041.0) |
| UI | WPF + WebView2 |
| Database | SQLite via EF Core 9 |
| DI | Microsoft.Extensions.DependencyInjection |
| Remote API | Flask + MySQL (optional) |
| Web Frontend | React 19 + Vite 7 (optional) |
| Packaging | Self-contained single-file exe (~220 MB) |
