# WinWork Manual Test Checklist

Comprehensive checklist covering all major features. Run through before releases.

---

## 1. Startup & General

- [ ] App starts without errors
- [ ] Window icon appears in taskbar and title bar
- [ ] Tree view loads with existing data (or sample data on first run)
- [ ] Database (`linker.db`) created automatically on first launch
- [ ] No console window appears

## 2. Link CRUD (All Types)

- [ ] **Add** — click [+], fill form, save → item appears in tree
- [ ] **Edit** — single-click item, modify fields, save → changes persist
- [ ] **Delete** — right-click → Delete → item removed
- [ ] **Parent preselection** — select folder, click Add → parent pre-filled
- [ ] Verify each of the 14 link types can be created:
  - [ ] Folder
  - [ ] Web URL → opens in browser
  - [ ] File Path → opens file (browse button works)
  - [ ] Application → launches exe with args (browse button works)
  - [ ] Folder Path → opens in Explorer (browse button works)
  - [ ] Windows Store App → launches store app
  - [ ] System Location → opens settings/shell location
  - [ ] Notes → opens notes editor, no URL required
  - [ ] Terminal → executes commands in chosen shell
  - [ ] Time → reminder fires at scheduled time
  - [ ] ToDo → status tracking works
  - [ ] WebView → embedded browser renders URL
  - [ ] Slideshow → multi-panel slideshow opens
  - [ ] Sticky Note → floating sticky note opens with custom color/font

## 3. Folders & Tree

- [ ] Create nested folders (3+ levels)
- [ ] Expand/collapse folders with arrow icons
- [ ] Move items between folders via Parent Item dropdown
- [ ] Delete folder → children deleted recursively
- [ ] Sort order respected within folders

## 4. Tags

- [ ] Create tag with name and color
- [ ] Assign tag to item during edit
- [ ] Multiple tags on one item
- [ ] Edit tag name/color
- [ ] Delete tag
- [ ] Tags display as colored badges

## 5. Search

- [ ] Type in search bar → tree filters in real-time
- [ ] Searches across Name, URL, Description, Notes
- [ ] Case-insensitive
- [ ] Clear search → all items visible again

## 6. System Tray

- [ ] Tray icon appears on launch
- [ ] Close main window → app hides to tray (not exit)
- [ ] Tray right-click → Hotnavs submenu with folder structure
- [ ] Tray right-click → Hotclicks submenu
- [ ] Click link from tray → opens correctly
- [ ] Exit WinWork from tray → app closes

## 7. Hotclicks & Hot Navigation

- [ ] Mark item as Hotclick → appears in Hotclicks panel/tray
- [ ] Unmark Hotclick → removed from Hotclicks
- [ ] Create HotNav group → appears in tray Hotnavs
- [ ] Delete HotNav group → removed from tray

## 8. Windows Startup

- [ ] Enable "Start with Windows" in Settings → registry entry created
- [ ] Launch with `--startup` → starts silently in tray
- [ ] Balloon notification on startup launch
- [ ] Disable setting → registry entry removed

## 9. Terminal Items

- [ ] Create Terminal item with PowerShell command → executes
- [ ] Test Git Bash terminal type (if Git installed)
- [ ] Test CMD terminal type
- [ ] Enable cron schedule → command runs on schedule
- [ ] Disable cron → stops scheduled execution

## 10. Time & Reminders

- [ ] Set reminder with Start At date/time
- [ ] Notification fires at correct time
- [ ] Test each notification type: Balloon, Toast, Custom, Text-to-Speech
- [ ] Recurrence: set Daily → fires again next day
- [ ] Snooze reminder when notified
- [ ] Notify Before minutes works correctly

## 11. ToDo Items

- [ ] Create ToDo item
- [ ] Change status: Not Started → In Progress → Completed → On Hold
- [ ] Status persists after app restart

## 12. WebView

- [ ] Create WebView item with URL
- [ ] Double-click → embedded browser opens
- [ ] Page renders correctly
- [ ] Close WebView window

## 13. Slideshow

- [ ] Create Slideshow item
- [ ] Configure layout: Full Screen, Two Columns, Two Rows, Four Squares
- [ ] Add panels with URLs and refresh intervals
- [ ] Set transition effects (Fade, Slide Left/Right/Up/Down)
- [ ] Double-click → slideshow opens
- [ ] F11 → toggle full screen
- [ ] Auto-refresh works at configured interval

## 14. Import & Export

- [ ] Export to JSON → file created with all data
- [ ] Export to HTML → browser bookmarks format
- [ ] Export to CSV → spreadsheet format
- [ ] Import from JSON → items added correctly
- [ ] Import from Chrome bookmarks (if available)
- [ ] Import from Firefox bookmarks (if available)
- [ ] Import from Edge bookmarks (if available)
- [ ] Notification logged after import/export

## 15. Notifications

- [ ] Bell icon shows unread count badge
- [ ] Click bell → Notifications window opens
- [ ] Notification cards display title, message, timestamp
- [ ] Mark individual notification as read
- [ ] Mark All Read → badge clears
- [ ] Clear All → all notifications deleted
- [ ] Refresh button reloads from database

## 16. Global Hotkeys

- [ ] Register a global hotkey in Settings
- [ ] Hotkey works from any application
- [ ] Unregister hotkey

## 17. Settings

- [ ] Theme toggle (Dark / Light) → UI updates
- [ ] Storage mode change persists
- [ ] MCP Server enable/disable
- [ ] Settings persist after app restart

## 18. Apps (Workflow Automation)

- [ ] Create new app with name and description
- [ ] Open workflow designer
- [ ] Add component from palette to canvas
- [ ] Connect two components (FromOutput → ToInput)
- [ ] Configure component (double-click → edit JSON)
- [ ] Run app manually → execution completes
- [ ] Add Cron trigger → app runs on schedule
- [ ] Add Startup trigger → app runs on launch
- [ ] Add Hotkey trigger → app runs on key combo
- [ ] View execution history
- [ ] ShowInMenu → app appears in GoToApp dropdown
- [ ] Publish app version
- [ ] Restore to previous version

## 19. Sync (Local with Sync mode)

- [ ] Configure API URL and credentials
- [ ] Push changes to remote
- [ ] Pull changes from remote
- [ ] Full sync (bidirectional)
- [ ] Conflict resolution works

## 20. Publishing

- [ ] Run `run_and_publish.ps1`
- [ ] Single-file exe created at `C:\bin\WinWork\`
- [ ] Exe size ~220MB (self-contained with runtime)
- [ ] Exe launches without .NET installed on target
- [ ] Custom icon appears on exe file
- [ ] No console window on launch

---

## Notes

- If the icon doesn't refresh in Explorer, rename the exe or clear Windows icon cache
- For cron triggers, WinWork must be running
- Test on a clean machine (no .NET runtime) for publish verification
