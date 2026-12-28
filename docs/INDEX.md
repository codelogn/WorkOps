# WinWork Documentation Index

Welcome to the WinWork documentation. This index helps you find the information you need.

---

## Organized Hubs (Incremental Migration)

- **[Getting Started](getting-started/index.md)** — onboarding and first-use guides
- **[User Guides](user-guides/index.md)** — end-user feature documentation
- **[Developer Guides](developer-guides/index.md)** — architecture and contributor docs
- **[Operations](operations/index.md)** — release and deployment operations
- **[Product](product/index.md)** — feature-tier and Store-planning docs
- **[Reference](reference/index.md)** — quick lookup and canonical references

> Existing docs under `user/`, `dev/`, `deployment/`, `support/`, `project/`, and `ms-store/`
> remain valid during this migration.

---

## For Users

- **[User Manual](user/USER_MANUAL.md)** — Complete usage guide
  - Getting started, interface overview
  - Managing links, folders, and tags
  - Link types including Web URL, File, Folder, Application, Notes, Terminal, ToDo, WebView, Slideshow, Sticky Note, Whiteboard, Spreadsheet, Terminals, Server, and more
  - Search (tree + global / desktop / Control Bar / dock — includes spreadsheet cell text)
  - In-app Help (**?** buttons) and WW-#### startup error codes
  - Import/export, system tray, startup
  - Apps Management (workflow automation)

- **[How to Use](user/HOW-TO-USE.md)** — Quick-start reference
  - Common tasks, in-app Help, spreadsheet Find/filters
  - Link type examples

- **[Apps Management](user/APPS_MANAGEMENT.md)** — Workflow automation *(currently hidden behind a feature flag — see [Feature Flags Plan](ms-store/FEATURE_FLAGS.md))*
  - Visual drag-and-drop designer
  - 48 built-in components (Logic, Data Source, Action, Input, String, Array, Variable, etc.)
  - Trigger system (cron, startup, hotkey)
  - Connection system with variable mapping
  - Execution engine and history

- **[Browser Extension](user/BROWSER_EXTENSION.md)** — Save pages and search links from Chrome/Edge
  - Frosted overlay pre-filled with page title, URL and meta description; folder picker, duplicate detection
  - Search web links and open them in a new, current or background tab
  - Local Browser Bridge API, developer reference: [dev/BROWSER_BRIDGE.md](dev/BROWSER_BRIDGE.md)

- **[LAN sync](user/LAN_SYNC.md)** — Sync your Windows and Mac computers on one network
- **[Share files](user/SHARE_FILES.md)** — Send files, a shelf and a shared folder between paired computers
- **[Computer chat](user/COMPUTER_CHAT.md)** — Send texts and files between paired computers like in a chat
- **[Remote API Sync Guide](user/SYNC_USER_GUIDE.md)** — Storage modes and sync
  - Local Only, Remote Only, Local + Sync (hybrid)
  - Setup, conflict resolution, auto-sync

- **[Terminals](user/TERMINALS.md)** — Terminal workspaces (link type 16)
  - Group multiple local shells + SSH sessions (or saved Server items) into one named workspace
  - In-app tabbed terminal window (ConPTY + VtNetCore VT100 rendering), Windows Credential Manager for secrets
  - Explorer right-click integration

- **[Servers](user/SERVERS.md)** — Server connections (link type 17)
  - SSH (Linux, default) or RDP (Windows) connection details with stored credentials
  - Opening a Server auto-logs in (SSH passphrase/password injection, or RDP via a temporary Windows credential)
  - Can be added to a Terminal Workspace as a "Saved Server" tab (live reference)

- **Desktop Widgets** — Always-available helpers (toggle in **Settings → Interface**)
  - Desktop search widget (taskbar-adjacent quick search)
  - Desktop terminal workspace widget (launch terminal workspaces from the desktop)
  - Edge dock (screen-edge launcher). All restored on startup when enabled.
  - **Widget control bar** — horizontal toolbar; hide with ✕, restore from Main window **📊 Show/Hide Control Bar** or tray menu
  - **Dock bar** — horizontal emoji toolbar; hide with ✕, restore from Main window **📎 Show/Hide Dock Bar** or tray menu
  - **[Whiteboard](user/WHITEBOARD.md)** — Excalidraw canvas link type with AI, snips, and templates

- **[Whiteboard](user/WHITEBOARD.md)** — Excalidraw-based infinite canvas
  - Background patterns, screen snip, selection export, snapshots, AI diagram/summary
  - Stored in `WhiteboardConfigJson`; WebView2 + React app (build with `npm run build`)

- **Spreadsheet** (link type 19) — Excel-like free-form grid with sheet tabs
  - Documented in [User Manual → Spreadsheet](user/USER_MANUAL.md#spreadsheet)
  - Sparse cells in `SpreadsheetConfigJson`; `SpreadsheetSearchText` indexes cells for global search (open-at-cell)
  - **Web:** `/spreadsheets/:linkId` (`SpreadsheetPage`) — same JSON via JWT links API; see [WEB_APP.md](dev/WEB_APP.md)
  - Find (Ctrl+F), column filters, cell/sheet context menus; native WPF window (not WebView)

## For Developers

- **[Architecture](dev/ARCHITECTURE.md)** — System design
  - Project structure (UI, Core, Data, Models)
  - MVVM, Repository, DI patterns
  - Data flow and WPF patterns

- **[API Documentation](dev/API.md)** — Service layer reference
  - All service interfaces (ILinkService, IAppService, ISyncService, IMcpServerService, etc.)
  - LinkType enum (including Spreadsheet = 19)
  - Method signatures

- **[Database Schema](dev/database.md)** — Tables and relationships
  - All tables (Links, Tags, Apps, AppSteps, StepConnections, AppTriggers, Notifications, HotNavs, etc.)
  - Entity models and migrations
  - Performance indexes on Links (reminders, startup, cron)

- **[Development Guide](dev/DEVELOPMENT.md)** — Setup, workflow, and performance notes
  - Prerequisites (.NET 9 SDK)
  - Building, running, testing
  - Database management (EF Core + SQLite)
  - WPF XAML patterns and DI

- **[Contributing](../CONTRIBUTING.md)** — How to contribute
  - Prerequisites, build/test commands, repo layout
  - Pull request guidelines

- **[File sharing](dev/FILE_SHARING.md)** — How files move between paired devices
- **[Computer chat](dev/COMPUTER_CHAT.md)** — Design of the chat between paired devices
- **[Sync Technical](dev/SYNC_TECHNICAL.md)** — Sync system internals
  - Storage modes and DI wiring
  - Sync tracking, server locking, conflict resolution
  - Backend API endpoints

## Project Information

- **[Project Status](project/PROJECT_STATUS.md)** — Current state
  - Feature implementation status
  - Build and runtime status

- **[TODO List](project/TODO.md)** — Planned features and known issues
- **[License](../LICENSE)** — MIT License
- **[Security Policy](../SECURITY.md)** — Reporting vulnerabilities
- **[Privacy Policy](legal/PRIVACY.md)** — What data WinWork accesses, stores, or transmits

## Support

- **[Troubleshooting](support/TROUBLESHOOTING.md)** — Common issues, [WW-#### error codes](support/TROUBLESHOOTING.md#ww-error-codes), and solutions
- **[Debug Guide](support/DEBUG.md)** — Debug console and logging
- In-app Help — **?** on major windows (topics ship with the app under `WinWork.UI/Help/topics/`)

## Deployment

- **[Release Guide](deployment/RELEASE.md)** — Publishing and distribution
- **[HTTPS Setup](deployment/HTTPS_SETUP.md)** — MCP server HTTPS/TLS configuration
- **[Test Checklist](deployment/TEST_CHECKLIST.md)** — Pre-release testing

### Microsoft Store

- **[Roadmap](ms-store/ROADMAP.md)** — Recommended path to a first Store submission
- **[MSIX Sideload Testing](ms-store/TESTING.md)** — Step-by-step build/install/verify guide
- **[Free vs. Pro Feature Tiers](ms-store/FEATURE_TIERS.md)** — Proposed split (draft, needs review)
- **[Feature Flags Plan](ms-store/FEATURE_FLAGS.md)** — Maturity and edition gating design

## Web Application

- **[Web App](dev/WEB_APP.md)** — React frontend (browser-based access)
  - Architecture, JWT auth, admin pages

---

## Quick Links

### Getting Started
1. [Installation](user/USER_MANUAL.md#-getting-started)
2. [Adding Your First Link](user/HOW-TO-USE.md#-adding-links-and-folders)
3. [Setting Up System Tray](user/USER_MANUAL.md#-system-tray--startup)

### Development
- [Dev Environment Setup](dev/DEVELOPMENT.md#prerequisites)
- [Building the Project](dev/DEVELOPMENT.md#building-the-solution)
- [Database Schema](dev/database.md)
- [MVVM Pattern](dev/ARCHITECTURE.md#mvvm-pattern)

---

**Last Updated:** July 2026  
**Platform:** .NET 9 / WPF / SQLite  
**Repository layout:** `apps/desktop` (WPF app), `apps/web` (Flask + React), `docs/`, `scripts/`, `tests/`, `tools/`

**Docs layout:** `docs/user/` (end-user guides), `docs/dev/` (architecture/API/dev setup),
`docs/deployment/` (release/CI/testing), `docs/support/` (troubleshooting/debug),
`docs/project/` (status/roadmap), `docs/legal/` (privacy), `docs/ms-store/` (Store publishing).
`README.md` and this file stay at the `docs/` root.
