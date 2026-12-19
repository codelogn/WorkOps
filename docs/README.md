# WinWork Documentation

## Overview

WinWork is a modern Windows desktop application for organizing, searching, and launching any type of link — web URLs, files, folders, applications, system locations, notes, terminals, timers, to-dos, embedded web views, and slideshows. It also includes a visual workflow automation engine (Apps Management) and optional cloud sync.

Built with **.NET 9**, **WPF**, **Entity Framework Core**, and **SQLite**.

---

## Key Features

### Link Management
- **14 Link Types**: Folder, Web URL, File Path, Folder Path, Application, Windows Store App, System Location, Notes, Terminal, Time/Reminder, ToDo, WebView (embedded browser), Slideshow, Sticky Note
- **Hierarchical Organization**: Unlimited folder nesting with tree view
- **Tagging System**: Color-coded tags with multi-assignment
- **Real-time Search**: Instant filtering across names, URLs, descriptions, notes
- **Global Search**: Taskbar search bar for system-wide quick access
- **Import/Export**: Browser bookmarks (Chrome, Firefox, Edge), JSON, HTML, CSV
- **Context Menus**: Right-click actions for Open, Edit, Add, Delete

### Specialized Link Types
- **Notes**: Freeform text notes (no URL required)
- **Terminal**: Execute shell commands directly
- **Time/Reminder**: Scheduled notifications with reminder service
- **ToDo**: Task management with completion tracking
- **WebView**: Embedded mini-browser windows with transparency support
- **Slideshow**: Multi-panel URL cycling with configurable transitions (Fade, SlideLeft/Right/Up/Down), layouts (FullScreen, TwoColumns, TwoRows, FourSquares), and full-screen mode
- **Sticky Note**: Floating sticky notes with color swatches (background + font color), custom color picker, font family/size; auto-hide name bar and toolbar on mouse leave; auto-save on content/style changes

### Apps Management (Workflow Automation)
- **Visual Designer**: Drag-and-drop workflow canvas with connection lines
- **48 Components**: Logic, data sources, actions, input, string/array/variable operations
- **Trigger System**: Cron scheduling, startup triggers, hotkey triggers
- **Execution Engine**: Full history, nested invocation, circular dependency detection
- **GoToApp Menu**: Quick-launch dropdown for active workflow apps

### System Integration
- **System Tray**: Unified tray with Hotnavs (tree hierarchy) and Hotclicks (favorites)
- **Start with Windows**: Silent startup in tray via registry Run entry
- **MCP Server**: Built-in Model Context Protocol server with optional HTTPS/TLS
- **Notifications**: Bell icon with unread count badge, activity logging

### Storage & Sync
- **Local Only**: Pure offline SQLite (default)
- **Remote Only**: Direct API calls to Flask backend
- **Local + Sync**: Bidirectional sync with offline capability and conflict resolution
- **Auto-sync**: Configurable interval (default 5 minutes)

### UI
- Modern glassmorphism design with dark/light theme support
- Color swatch pickers (background and font color) with custom color dialog
- WebView transparency (Win32 HWND + CSS injection)
- Resizable dialogs and panels
- Toast notifications for user feedback

---

## Technical Stack

| Layer | Technology |
|-------|-----------|
| Framework | .NET 9 (net9.0-windows10.0.19041.0) |
| UI | WPF with MVVM |
| Database | SQLite via Entity Framework Core |
| Backend (optional) | Flask + MySQL via Docker Compose |
| Web Frontend (optional) | React 19 + Vite 7 |
| Deployment | Self-contained single-file .exe (~226MB) |

## Architecture

```
WinWork/
├── src/
│   ├── WinWork.UI/          # WPF Application (Views, ViewModels, Controls)
│   ├── WinWork.Core/        # Business Logic (Services, Components, Interfaces)
│   ├── WinWork.Data/        # Data Access (EF Core DbContext, Repositories)
│   └── WinWork.Models/      # Domain Models (Entities, Enums)
├── docs/                    # Documentation
└── tools/                   # Migration and setup utilities
```

## Getting Started

1. **Prerequisites**: .NET 9 SDK, Windows 10/11
2. **Build**: `dotnet build`
3. **Run**: `dotnet run --project apps/desktop/WinWork.UI`
4. **Publish**: `powershell -File run_and_publish.ps1` → output at `C:\bin\WinWork\`

See [DEVELOPMENT.md](dev/DEVELOPMENT.md) for full setup instructions.

---

## Documentation

See [INDEX.md](INDEX.md) for the complete documentation index.

### Organized Hubs (Incremental Migration)

- [Getting Started](getting-started/index.md)
- [User Guides](user-guides/index.md)
- [Developer Guides](developer-guides/index.md)
- [Operations](operations/index.md)
- [Product](product/index.md)
- [Reference](reference/index.md)
