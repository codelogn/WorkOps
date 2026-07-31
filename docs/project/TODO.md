# WinWork — TODO & Roadmap

**Updated:** June 2026

---

## Known Issues

- [ ] Some Settings submenu items remain white-on-white in Light theme (Data & Storage, Advanced sections)
- [ ] Theme ComboBox dropdown not fully opaque in Light mode
- [ ] Saved theme may not apply reliably if settings load asynchronously on reopen

---

## Planned Enhancements

### UI / UX
- [ ] Customizable toolbar layout
- [ ] Keyboard shortcut configuration panel (user-editable bindings)
- [ ] Advanced search filter UI (by type, date range, tag)
- [ ] Multi-monitor window positioning
- [ ] High-contrast accessibility mode

### Workflow Automation
- [ ] Additional workflow components (expanding beyond current 48)
- [ ] Plugin architecture for custom components
- [ ] Workflow templates / marketplace
- [ ] Visual debugger with step-through execution

### Integration
- [ ] Browser extension for quick link saving
- [ ] REST API for external clients (beyond MCP)
- [ ] Windows context menu integration ("Send to WinWork")

### Performance
- [ ] Full-text search indexing (FTS5) for large link databases
- [ ] Background processing for large imports
- [ ] Caching layer for frequently accessed data

### Testing
- [ ] Automated UI tests for core workflows
- [x] Unit test suite for services and components (841 xUnit tests in `tests/WinWork.Core.Tests`)
- [ ] Integration tests for sync and conflict resolution
- [ ] DI container smoke test (resolve top-level windows/services to catch missing registrations)

---

## Completed Features

All items below are fully implemented and in production:

- [x] Hierarchical link tree with unlimited nesting
- [x] 14 link types (Folder, WebUrl, FilePath, Application, FolderPath, WindowsStoreApp, SystemLocation, Notes, Terminal, Time, ToDo, WebView, Slideshow, StickyNote)
- [x] Real-time search and global search overlay
- [x] Color-coded tag system with CRUD
- [x] Drag-and-drop tree reordering
- [x] Import from Chrome, Firefox, Edge; export to JSON, HTML, CSV
- [x] System tray integration with per-item menu placement
- [x] Global hotkeys (Win32 API)
- [x] Windows startup auto-launch
- [x] Toast / Balloon / Text-to-Speech notifications
- [x] Notes rich-text editor
- [x] Terminal with PowerShell / Git Bash / CMD and cron scheduling
- [x] Time reminders with recurrence and snooze
- [x] ToDo with status tracking
- [x] WebView embedded browser (WebView2)
- [x] Slideshow with multi-panel layouts and per-panel transitions
- [x] Sticky Notes with custom color, font color, font family/size, auto-save, floating window
- [x] Sticky Note color swatches replacing dropdown color pickers
- [x] Sticky Note font color picker with presets and custom picker
- [x] Sticky Note auto-hide name bar and toolbar on mouse leave
- [x] Edge Dock pinning (Show in Dock checkbox / MenuPlacement field)
- [x] Backend sync: toggle-favorite route, favorites query param, menu_placement in API
- [x] Apps Management: 48 components, visual designer, triggers, versioning
- [x] Reusable component instances with version history
- [x] MCP Server with HTTPS/TLS support
- [x] Three storage modes (Local, Remote, Hybrid Sync)
- [x] Bidirectional sync with conflict resolution
- [x] Dark/Light theme support
- [x] Hotclicks and Hot Navigation panels
- [x] Self-contained single-file exe packaging
- [x] Event Automation: multi-source monitoring (Web, FileSystem, Time, OS, Network, Audio)
- [x] Event Automation: visual condition builder with grouped AND/OR logic
- [x] Event Automation: Load & Select picker for JSON path, XPath, HTML selectors
- [x] Event Automation: Test Rules with WebView2 HTML results display
- [x] Event Automation: Test Source button for individual web source testing
- [x] Event Automation: action system (Toast, Email, TTS, Popup, Webhook, Audio Alarm)
- [x] Event Automation: security hardening (XXE, command injection, CSS selector injection)
- [x] Event Automation: remote sync support for config
