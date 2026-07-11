# WinWork Documentation Index

Welcome to the WinWork documentation. This index helps you find the information you need.

---

## For Users

- **[User Manual](USER_MANUAL.md)** — Complete usage guide
  - Getting started, interface overview
  - Managing links, folders, and tags
  - Link types including Web URL, File, Folder, Application, Notes, Terminal, ToDo, WebView, Slideshow, Sticky Note, Whiteboard, Spreadsheet, Terminals, Server, and more
  - Search (tree + global / desktop / Control Bar / dock — includes spreadsheet cell text)
  - In-app Help (**?** buttons) and WW-#### startup error codes
  - Import/export, system tray, startup
  - Apps Management (workflow automation)

- **[How to Use](HOW-TO-USE.md)** — Quick-start reference
  - Common tasks, in-app Help, spreadsheet Find/filters
  - Link type examples

- **[Apps Management](APPS_MANAGEMENT.md)** — Workflow automation
  - Visual drag-and-drop designer
  - 48 built-in components (Logic, Data Source, Action, Input, String, Array, Variable, etc.)
  - Trigger system (cron, startup, hotkey)
  - Connection system with variable mapping
  - Execution engine and history

- **[Sync User Guide](SYNC_USER_GUIDE.md)** — Storage modes and sync
  - Local Only, Remote Only, Local + Sync (hybrid)
  - Setup, conflict resolution, auto-sync

- **[Terminals](TERMINALS.md)** — Terminal workspaces (link type 16)
  - Group multiple local shells + SSH sessions (or saved Server items) into one named workspace
  - In-app tabbed terminal window (ConPTY + VtNetCore VT100 rendering), Windows Credential Manager for secrets
  - Explorer right-click integration

- **[Servers](SERVERS.md)** — Server connections (link type 17)
  - SSH (Linux, default) or RDP (Windows) connection details with stored credentials
  - Opening a Server auto-logs in (SSH passphrase/password injection, or RDP via a temporary Windows credential)
  - Can be added to a Terminal Workspace as a "Saved Server" tab (live reference)

- **Desktop Widgets** — Always-available helpers (toggle in **Settings → Interface**)
  - Desktop search widget (taskbar-adjacent quick search)
  - Desktop terminal workspace widget (launch terminal workspaces from the desktop)
  - Edge dock (screen-edge launcher). All restored on startup when enabled.
  - **Widget control bar** — horizontal toolbar; hide with ✕, restore from Main window **📊 Show/Hide Control Bar** or tray menu
  - **Dock bar** — horizontal emoji toolbar; hide with ✕, restore from Main window **📎 Show/Hide Dock Bar** or tray menu
  - **[Whiteboard](WHITEBOARD.md)** — Excalidraw canvas link type with AI, snips, and templates

- **[Whiteboard](WHITEBOARD.md)** — Excalidraw-based infinite canvas
  - Background patterns, screen snip, selection export, snapshots, AI diagram/summary
  - Stored in `WhiteboardConfigJson`; WebView2 + React app (build with `npm run build`)

- **Spreadsheet** (link type 19) — Excel-like free-form grid with sheet tabs
  - Documented in [User Manual → Spreadsheet](USER_MANUAL.md#spreadsheet)
  - Sparse cells in `SpreadsheetConfigJson`; `SpreadsheetSearchText` indexes cells for global search (open-at-cell)
  - **Web:** `/spreadsheets/:linkId` (`SpreadsheetPage`) — same JSON via JWT links API; see [WEB_APP.md](WEB_APP.md)
  - Find (Ctrl+F), column filters, cell/sheet context menus; native WPF window (not WebView)

## For Developers

- **[Architecture](ARCHITECTURE.md)** — System design
  - Project structure (UI, Core, Data, Models)
  - MVVM, Repository, DI patterns
  - Data flow and WPF patterns

- **[API Documentation](API.md)** — Service layer reference
  - All service interfaces (ILinkService, IAppService, ISyncService, IMcpServerService, etc.)
  - LinkType enum (including Spreadsheet = 19)
  - Method signatures

- **[Database Schema](database.md)** — Tables and relationships
  - All tables (Links, Tags, Apps, AppSteps, StepConnections, AppTriggers, Notifications, HotNavs, etc.)
  - Entity models and migrations
  - Performance indexes on Links (reminders, startup, cron)

- **[Development Guide](DEVELOPMENT.md)** — Setup, workflow, and performance notes
  - Prerequisites (.NET 9 SDK)
  - Building, running, testing
  - Database management (EF Core + SQLite)
  - WPF XAML patterns and DI

- **[Contributing](../CONTRIBUTING.md)** — How to contribute
  - Prerequisites, build/test commands, repo layout
  - Pull request guidelines

- **[Sync Technical](SYNC_TECHNICAL.md)** — Sync system internals
  - Storage modes and DI wiring
  - Sync tracking, server locking, conflict resolution
  - Backend API endpoints

## Project Information

- **[Project Status](PROJECT_STATUS.md)** — Current state
  - Feature implementation status
  - Build and runtime status

- **[TODO List](TODO.md)** — Planned features and known issues
- **[License](../LICENSE)** — MIT License
- **[Security Policy](../SECURITY.md)** — Reporting vulnerabilities

## Support

- **[Troubleshooting](TROUBLESHOOTING.md)** — Common issues, [WW-#### error codes](TROUBLESHOOTING.md#ww-error-codes), and solutions
- **[Debug Guide](DEBUG.md)** — Debug console and logging
- In-app Help — **?** on major windows (topics ship with the app under `WinWork.UI/Help/topics/`)

## Deployment

- **[Release Guide](RELEASE.md)** — Publishing and distribution
- **[HTTPS Setup](HTTPS_SETUP.md)** — MCP server HTTPS/TLS configuration
- **[Test Checklist](TEST_CHECKLIST.md)** — Pre-release testing

## Web Application

- **[Web App](WEB_APP.md)** — React frontend (browser-based access)
  - Architecture, JWT auth, admin pages

---

## Quick Links

### Getting Started
1. [Installation](USER_MANUAL.md#-getting-started)
2. [Adding Your First Link](HOW-TO-USE.md#-adding-links-and-folders)
3. [Setting Up System Tray](USER_MANUAL.md#-system-tray--startup)

### Development
- [Dev Environment Setup](DEVELOPMENT.md#prerequisites)
- [Building the Project](DEVELOPMENT.md#building-the-solution)
- [Database Schema](database.md)
- [MVVM Pattern](ARCHITECTURE.md#mvvm-pattern)

---

**Last Updated:** July 2026  
**Platform:** .NET 9 / WPF / SQLite  
**Repository layout:** `apps/desktop` (WPF app), `apps/web` (Flask + React), `docs/`, `scripts/`, `tests/`, `tools/`
