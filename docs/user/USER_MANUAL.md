# WinWork User Manual

Complete reference for all WinWork features and functionality.

**Platform:** Windows 10/11 | **Runtime:** .NET 9 | **Database:** SQLite (auto-created)

---

## Table of Contents

1. [Getting Started](#getting-started)
2. [Main Interface](#main-interface)
3. [Link Types](#link-types)
4. [Managing Links](#managing-links)
5. [Folders & Organization](#folders--organization)
6. [Tags](#tags)
7. [Search](#search)
8. [System Tray](#system-tray)
9. [Hotclicks & Hot Navigation](#hotclicks--hot-navigation)
10. [Notes](#notes)
11. [Terminal](#terminal)
12. [Time & Reminders](#time--reminders)
13. [ToDo Items](#todo-items)
14. [WebView](#webview)
15. [Slideshow](#slideshow)
16. [Sticky Notes](#sticky-notes)
17. [Whiteboard](#whiteboard)
18. [Spreadsheet](#spreadsheet)
19. [Import & Export](#import--export)
20. [Notifications](#notifications)
21. [Global Hotkeys](#global-hotkeys)
22. [Event Automation](#event-automation)
23. [Settings](#settings)
24. [Apps (Workflow Automation)](#apps-workflow-automation)
25. [Keyboard Shortcuts](#keyboard-shortcuts)
26. [Deployment & Publishing](#deployment--publishing)
27. [Troubleshooting](#troubleshooting)

---

## Getting Started

### Requirements
- Windows 10 or 11
- ~50 MB disk space (self-contained build includes .NET runtime)

### First Launch
1. Extract the release zip to a folder — keep **the full publish folder** together (`WinWork.UI.exe`, `wwwroot\`, `MicrosoftEdgeWebview2Setup.exe`)
2. Run **WinWork.UI.exe** — the app is self-contained (no separate .NET install)
3. **WebView2** is installed automatically on first launch if missing (requires the bootstrapper beside the exe)
4. The SQLite database (`%AppData%\WinWork\workops.db`) is created automatically; schema updates run when needed
5. A startup/upgrade log is written to `%AppData%\WinWork\logs\startup\latest.log` (includes an install manifest on each launch)
6. Sample folders and links are pre-populated for quick exploration

No additional setup is needed — the app is ready to use immediately.

---

## Main Interface

### Layout

```
┌─────────────────────────────────────────────────────┐
│  [🔍 Search]  [+Add] [🏷️Tags] [📁Folder] [🔔] [🔄] │
├─────────────────┬───────────────────────────────────┤
│                 │                                   │
│   Tree View     │         Edit / Detail Panel       │
│   (Left)        │              (Right)              │
│                 │                                   │
│  📁 Bookmarks   │  ┌─ Edit Item ─────────────────┐  │
│    🔗 Google    │  │ Name: [____________]         │  │
│    🔗 GitHub    │  │ Type: [Dropdown ▼]           │  │
│  📁 Dev Tools   │  │ URL:  [____________] [📂]    │  │
│    ⚙️ VS Code   │  │ Tags: [____________]         │  │
│  📝 My Notes    │  │        [Save] [Cancel]       │  │
│                 │  └─────────────────────────────┘  │
└─────────────────┴───────────────────────────────────┘
```

### Toolbar

| Button | Function |
|--------|----------|
| **[+] Add** | Create a new item (link, folder, note, etc.) |
| **[🏷️] Tags** | Open Tag Manager |
| **[📁] Folder** | Quick-create a folder |
| **[🔔] Notifications** | View notification history (badge = unread count) |
| **[🔄] Refresh** | Reload data from database |

### Tree View (Left Panel)
- Hierarchical display of all items with type-specific icons
- **Single-click** → select item for editing in right panel
- **Double-click** → open/launch the item
- **Right-click** → context menu (Edit, Rename, Open, Cut, Copy, Paste, Add, Delete, Refresh, etc.)
- **Arrow keys** → navigate; **Space** → expand/collapse

#### Right-click actions
- **🔤 Rename** — edit the item's name inline in the tree. Press **Enter** to save or **Esc** to cancel.
- **✂️ Cut** then **📋 Paste** — move an item or folder. Paste onto a folder to drop it inside, or onto another item to place it as a sibling.
- **📑 Copy** then **📋 Paste** — duplicate an item, or a whole folder and its contents, anywhere in the tree. The copy's name gets a " (Copy)" suffix.
- **🔄 Refresh** — reload the tree from the database.

### Edit Panel (Right Panel)
- Shows the edit form for the selected item
- Fields adapt dynamically based on the item type
- Real-time validation on required fields
- **Save** / **Cancel** buttons at the bottom

---

## Link Types

WinWork supports 14 item types:

| Value | Type | Description | Example Input |
|-------|------|-------------|---------------|
| 0 | **Folder** | Container for organizing other items | — |
| 1 | **Web URL** | Opens in default browser | `https://github.com` |
| 2 | **File Path** | Opens file with default app | `C:\Docs\report.pdf` |
| 3 | **Application** | Launches an executable (with args) | `code --new-window` |
| 4 | **Folder Path** | Opens directory in Explorer and/or shells (PowerShell, Git Bash, CMD) | `C:\Users\Name\Documents` |
| 5 | **Windows Store App** | Launches UWP / Store app | `ms-windows-store://pdp/?productid=...` |
| 6 | **System Location** | Opens Settings / Control Panel | `ms-settings:display`, `shell:desktop` |
| 7 | **Notes** | Rich-text notes (no URL needed) | Free-form text |
| 8 | **Terminal** | Executes shell commands | PowerShell / Git Bash / CMD |
| 10 | **ToDo** | Task with status tracking, optional schedule, reminders and Outlook-style recurrence (absorbed the former *Time* type) | Status + date/time + recurrence options |
| 11 | **WebView** | Embedded browser panel (WebView2) | Any URL |
| 12 | **Slideshow** | Multi-panel URL rotator | Layout + panels with URLs |
| 13 | **Sticky Note** | Floating sticky note | Color, font, and content |
| 18 | **Whiteboard** | Infinite Excalidraw canvas | Drawing, templates, snips |
| 19 | **Spreadsheet** | Excel-like free-form grid with sheet tabs | Cells + sheets (JSON on the link) |

---

## Managing Links

### Adding Items

**Method 1 — Toolbar:**
1. Click **[+] Add** in the toolbar
2. Choose the **Type** from the dropdown
3. Fill in required fields (Name is always required; URL/Path depends on type)
4. Optionally set **Parent Item**, **Tags**, **Hotclick**, **Start with Windows**
5. Click **Save**

**Method 2 — Context Menu:**
1. Right-click a folder or empty space in the tree
2. Select **"Add Link Here"** or **"Add Folder Here"**
3. Complete the form and **Save**

### Editing Items
1. Single-click any item in the tree
2. Modify fields in the right panel
3. Click **Save** (or **Cancel** to discard)

### Deleting Items
- Right-click → **Delete** from context menu
- Deleting a folder removes it and all nested children recursively

### Browse Buttons
For file-based types, the edit form includes **Browse** buttons:
- **Application** → file dialog filtered for `.exe`, `.bat`, `.cmd`
- **File Path** → general file picker
- **Folder Path** → folder picker dialog; optional **Open with** checkboxes (Explorer, PowerShell, Git Bash, CMD) — click opens every checked target at that folder (default: Explorer only)

You can still type or paste paths manually.

### Application Launch Arguments
Application links support command-line arguments:
```
"C:\Program Files\Git\git-bash.exe" --cd-to-home
notepad.exe C:\temp\notes.txt
code --new-window --goto package.json:25
```

---

## Folders & Organization

### Creating Folders
- Click **[📁]** in the toolbar, or right-click → **"Add Folder Here"**
- Set a name and optional parent

### Features
- **Unlimited nesting** — folders within folders to any depth
- **Drag & drop** — reorder items within the tree
- **Parent Item dropdown** — move items between folders via the edit panel
- **Sort order** — items are sorted within their parent

### Best Practices
- Categorize by purpose: Work, Personal, Projects
- Use descriptive names
- Keep nesting to 2–3 levels for usability

---

## Tags

### Creating Tags
1. Click **[🏷️] Manage Tags** in the toolbar
2. Enter a **name** and pick a **color**
3. Click **Add Tag**

### Assigning Tags
- When editing any item, select tags from the tag list
- Items can have multiple tags
- Tags appear as colored badges in the UI

### Managing Tags
- Edit tag name or color from the Tag Manager
- Delete unused tags
- Tags are stored in a separate `Tags` table with a many-to-many relationship (`LinkTags`)

---

## Search

- **Search bar** at the top of the main window
- Filters in **real-time** as you type
- Searches across **Name**, **URL**, **Description**, and **Notes**
- **Case-insensitive**, partial matching
- Clear the search box to show all items
- **Global Search** hotkey opens a search overlay from anywhere
- **From the browser**: the WorkOps browser extension searches your web links from Chrome/Edge (`Alt+Shift+F`) and saves the current page (`Alt+Shift+W`). See [Browser Extension](BROWSER_EXTENSION.md)
- **Result width** — desktop search, Control Bar quick search, edge-dock results, and Global Search use a **400px**-wide results surface so names are easier to read
- **Background** — when **Settings → Interface → Use common style for all windows** is on, search popups use the same **Application background color** and opacity as other WinWork windows

---

## System Tray

WinWork runs a **system tray icon** in the Windows notification area.

### Tray Menu
- **📁 Hotnavs** — hierarchical tree-style menu mirroring your folder structure
- **🔗 Hotclicks** — flat favorites list for quick access
- **Hotnavs Manager** — opens the HotNav management window
- **Hotclicks Manager** — opens the Hotclicks manager
- **Exit WinWork** — cleanly shuts down

### Behavior
- **Closing the main window** hides to tray (does not exit the app)
- **Double-click tray icon** to restore the main window
- Clicking a link from the tray menu opens it the same way as double-clicking in the main UI

### Start with Windows
- Enable in **Settings → Start with Windows**
- Adds a Run registry entry (`HKCU`) that launches WinWork with `--startup`
- When started via `--startup`, WinWork opens silently in the tray (no main window)
- A balloon notification confirms successful startup

### Per-Item Tray Placement
Each item has a **TrayMenuPlacement** property:
- **MainMenu** — appears in the main tray menu
- **QuickLaunch** — appears in the quick-launch submenu

---

## Hotclicks & Hot Navigation

### Hotclicks
- Mark any item as a **Hotclick** (toggle in the edit form)
- Hotclicked items appear in the **Hotclicks** panel and tray menu
- Provides one-click access to your most-used items

### Hot Navigation (HotNav)
- Create custom navigation groups with selected items
- Manage via **Hotnavs Manager** (accessible from tray or toolbar)
- HotNav groups appear as expandable folders in the tray menu

---

## Notes

1. Create an item with **Type = Notes**
2. No URL is required — the **Notes** field is the primary content
3. The quick add/edit dialog's Notes field has a small formatting toolbar (Bold, Italic, Heading, Bullet/Numbered list, Link, Code) for Markdown-style notes
4. Double-click a Notes item to open the full **Notes editor** for rich-text formatting (fonts, colors, richer layout)
5. A note last edited in the full Notes editor shows a "open full editor" placeholder in the quick dialog instead of raw formatting codes, so switching between the two never garbles or loses formatting
6. Notes content is searchable, including notes created in the full rich-text editor

---

## Terminal

1. Create an item with **Type = Terminal**
2. Enter commands in the **Command** field
3. Select **Terminal Type**: PowerShell, Git Bash, or CMD
4. Double-click to execute the command

### Cron Scheduling
- Enable **Cron Schedule** on a Terminal item
- Enter a cron expression (e.g., `*/5 * * * *` = every 5 minutes)
- The command runs automatically on schedule while WinWork is running

---

## Time & Reminders

> **Note:** The former separate *Time* type has been merged into **ToDo**. A single ToDo item can
> now be both a task (with status) and a scheduled reminder. Reminders and tasks are managed in one
> **Tasks & Reminders** window.

1. Create an item with **Type = ToDo**
2. Set the **Start At** date and time
3. Choose **Recurrence** (Outlook-style):
   - **One-time** (no recurrence), Hourly, Daily, Weekly, Monthly, Yearly
   - **Repeat every N** units (e.g. every 2 weeks)
   - **Weekly**: pick the weekdays (e.g. Mon/Wed/Fri)
   - **Monthly/Yearly**: by day-of-month, or by "Nth weekday" (e.g. 2nd Tuesday)
   - **End**: no end date, after N occurrences, or by a specific date
4. Set **Notify Before** (minutes before the event)
5. Choose **Notification Type**:
   - **Balloon** — system tray balloon tip
   - **Toast** — toast notification
   - **Custom** — custom notification handler
   - **Text-to-Speech** — reads the reminder aloud
6. When a reminder fires, you can **Snooze** or **Dismiss** it. Recurring reminders automatically
   advance to their next occurrence; one-time reminders are marked complete.

---

## ToDo Items

1. Create an item with **Type = ToDo**
2. Set **Status**: Not Started, In Progress, Completed, On Hold
3. Optionally add a **Start At** date/time and recurrence to turn the task into a reminder
4. Optionally enable interval reminders with notification type
5. Track task progress and due dates from the **Tasks & Reminders** window

### ToDo List (bulk grid)

Open the **ToDo List** window for an Excel-style grid of your tasks (Name, Parent, Tags, Status, Due):

- Full cell borders (horizontal and vertical grid lines)
- **Single-click** a cell to start editing
- Extra **blank rows** at the bottom stay ready to type into; typing creates a new ToDo, and another empty row appears so you can keep entering
- Use **Save All** to persist changes; filters and group-by still apply
- **Parent picker**: click a Parent cell and just start typing to filter the list like a search box — it narrows to matching parents (case-insensitive, matches anywhere) as you type
- **Sheet tabs (Excel-style)**: right-click a Parent cell → **🗂 View as Tab** to open that parent as a tab along the bottom. Selecting a parent tab filters the grid to that parent's **direct children**; the **All** tab shows everything. New rows added while a parent tab is active automatically get that parent. Open tabs are remembered next time you open the window.
- **Bulk actions**: check the box in the leftmost column on one or more rows (or check the header box to select all visible rows) to reveal a toolbar for **Delete**, **Set Status**, **Set Parent**, **Set Priority**, **Set Due Date**, and **Add Tags** (adds to each item's existing tags). **✕ Clear Selection** deselects everything.

This is a view of existing **ToDo** items — separate from the **Spreadsheet** link type.

---

## WebView

1. Create an item with **Type = WebView**
2. Enter any URL
3. Double-click to open an **embedded browser window** (WebView2)
4. The page renders inside WinWork — no external browser needed
5. Supports transparency for overlay use cases

---

## Slideshow

1. Create an item with **Type = Slideshow**
2. Configure via the **Slideshow Configuration**:
   - **Layout**: Full Screen, Two Columns, Two Rows, Four Squares
   - **Panels**: Each panel has a URL, refresh interval (seconds), and transition effect
   - **Transitions**: None, Fade, Slide Left, Slide Right, Slide Up, Slide Down
3. Double-click to open the slideshow window
4. Press **F11** to toggle full-screen mode
5. Each panel auto-refreshes independently at its configured interval

---

## Sticky Notes

1. Create an item with **Type = Sticky Note**
2. Enter content in the **Notes** field
3. Double-click to open a floating sticky note window
4. Customize the appearance:
   - **Background Color** — choose from preset color swatches (Yellow, Pink, Green, Blue, Purple, Orange, White) or open a custom color picker
   - **Font Color** — choose from preset swatches (Dark, Black, White, Dark Red, Dark Blue, Dark Green) or pick a custom color
   - **Font Family** — select any installed system font
   - **Font Size** — adjust text size
5. Content and style changes are **auto-saved** automatically
6. The sticky note window:
   - Stays on top of other windows
   - **Auto-hides** the title/name bar and toolbar when the mouse leaves the window
   - Shows name, color swatches, font options, and size controls on **mouse hover**
   - Appears with its own taskbar icon
   - Can be resized and repositioned
7. Use **Show in Dock** in the edit form to pin the sticky note to the edge dock panel

---

## Whiteboard

WinWork whiteboards are infinite canvases powered by **Excalidraw** (WebView2 + React). See [WHITEBOARD.md](WHITEBOARD.md) for full technical detail.

1. Create an item with **Type = Whiteboard**, or click **🎨 Whiteboard** on the widget control bar.
2. On first open, choose a template (blank, mindmap, retrospective, kanban, meeting) or start blank.
3. Draw with Excalidraw tools; use the WinWork toolbar (top-right of canvas):
   - **🎨** — Background: grid, dots, solid color, or transparent
   - **✂** / `Ctrl+Shift+S` — Screen snip (capture region from anywhere on screen)
   - **📷** — Save or copy full board or **selection only** as PNG
   - **🔗 Insert Link** (title bar) — Place WinWork item cards on the canvas
4. Changes auto-save to the link; force save with **💾 Save** or `Ctrl+S`.
5. **Version history** (🕐) stores named snapshots; **AI** (✨ / 📋) needs AI Chat configured in Settings.

Window title shows `{name}: Whiteboard` in the taskbar when minimized.

---

## Spreadsheet

WinWork spreadsheets are **Excel-like free-form grids** (column letters A–Z, numbered rows) with multiple sheet tabs. Data is stored as JSON on the link (`SpreadsheetConfigJson`); only non-empty cells are persisted.

### Desktop
The window uses the same WinWork transparent chrome and **Settings → Interface** background color/opacity as other windows (not opaque Excel chrome). Layout follows Excel structure: **File** menu + **Home / Insert / Data** ribbon tabs, sheet tabs with **＋** after the last tab, and a status bar with selection stats. Cell and sheet-tab right-click menus use the same semi-transparent **Dropdown/popup background** color as ComboBox dropdowns.

1. Create an item with **Type = Spreadsheet**, or use the Spreadsheet quick-create on the widget control bar / main window (same pattern as Whiteboard).
2. Double-click to open the spreadsheet window.
3. Click any cell to type; use the sheet tabs at the bottom (or the **＋** button right after the last tab) to switch or add sheets.
4. Use **File** and the ribbon tabs as needed. Default grid is about 26 columns × 50 rows.
5. Changes save to the link (Save All / autosave); empty cells are not stored.

### Web
1. On **Links**, create or select a **Spreadsheet** link, then click **Open spreadsheet** (or open `/spreadsheets/<linkId>` while signed in).
2. Edit cells in the grid; use sheet tabs to switch, add, rename (double-click), or delete sheets.
3. Changes autosave to `spreadsheet_config_json` / `spreadsheet_search_text` (same JSON as desktop, so hybrid sync works). Use **CSV** in the toolbar to export the active sheet.
4. Hotclicks of type Spreadsheet also open the web editor.

Web v1 covers grid editing, multi-sheet tabs, keyboard navigation, copy/paste, and CSV export. Desktop-only for now: full ribbon, formulas, ClosedXML/PDF export, rich undo, Find/Replace, column filters.

### File menu
- **Save** — persist the workbook (**Ctrl+S**).
- **Import CSV…** — paste a CSV file into the sheet starting at the current cell (grid expands as needed).
- **Export** — CSV (active or all), Excel (.xlsx, all sheets), PDF (active or all).
- **Close** — close the window.

### Ribbon tabs
- **Home** — Undo/Redo (**Ctrl+Z** / **Ctrl+Y**), Clipboard, Fill Down / Fill Right (**Ctrl+D** / **Ctrl+R**), Clear, Find (**Ctrl+F**) + Replace (**Ctrl+H**), Save.
- **Insert** — Insert/delete/move rows and columns; Add / Rename / Delete sheet.
- **Data** — Sort A→Z / Z→A (blanks last), Clear Filters, Import CSV, Export.

### Multi-line cells
Cell text wraps. While editing, **Shift+Enter** inserts a newline; **Enter** commits the cell and moves down (Excel-like). Newlines are stored in the sparse cell value JSON.

### Find, filters, paste, and menus
- **Find / Replace** — Find on the Home ribbon; **Ctrl+H** opens Find and Replace (Replace All on the active sheet).
- **Paste TSV** — pasting tab-separated text (e.g. from Excel) fills a block starting at the current cell.
- **Column filters** — click the ▽ on a column header; pick distinct values and **(Blanks)**; **Clear Filters** on the Data ribbon removes all filters. Filtered-out rows stay in the workbook and are still saved.
- **Cell right-click** — Cut, Copy, Paste, Clear Contents; insert/delete/move/clear/duplicate row; insert/delete/move/clear column; Fill Down / Fill Right; Sort A→Z / Z→A.
- **Column header right-click** — Move, Insert, Clear, Delete, Sort.
- **Sheet tab right-click** — Rename, Insert, Duplicate, Delete, Move left/right. The **＋** control immediately after the last tab also adds a sheet.

### Shortcuts and status bar
- **Shift+Space** — select entire row; **Ctrl+Space** — select entire column; **Ctrl+Home** — go to A1.
- Status bar shows **Count / Sum / Avg** for numeric cells in a multi-cell selection, or for the active column when a single cell is selected.

### Global search
Cell text is indexed on save (`SpreadsheetSearchText`). Searching from the taskbar, control bar, dock, or Global Search finds spreadsheet content; opening a hit jumps to the matching sheet and cell (subtitle shows e.g. `Sheet1!B12: …`). Control Bar and taskbar search show a spinner while loading and **No results** when a query returns nothing.

**Not included (yet):** formulas, charts, pivot, merge, freeze panes, full font formatting.

---

## Import & Export

### Importing
- **Chrome Bookmarks** — imports from Chrome's bookmark format
- **Firefox Bookmarks** — imports from Firefox HTML export
- **Edge Bookmarks** — imports from Edge bookmark format
- **JSON** — imports WinWork's own JSON export format
- **Spreadsheet CSV** — File → Import CSV… (or Data ribbon) into the open spreadsheet; paste TSV from the clipboard

### Exporting
- **JSON** — complete data with all metadata, tags, and relationships
- **HTML** — browser-compatible bookmarks format
- **CSV** — spreadsheet format (also from Spreadsheet File / Data ribbon)
- **Excel / PDF** — from Spreadsheet File menu / Data ribbon

Import/Export is accessible from the toolbar menu (and Spreadsheet File / Data ribbon for sheet data).

---

## Notifications

### Viewing Notifications
- Click the **🔔** bell icon in the toolbar
- Unread count badge shows on the icon
- The notification window displays cards with title, message, timestamp, and read status

### Actions
- **Mark Read** — mark individual notifications as read
- **Mark All Read** — clear the unread badge
- **Clear All** — permanently delete all notifications
- **Refresh** — reload from database

### Activity Logging
- Import/export operations are logged automatically
- System events and errors generate notifications
- Notifications persist across sessions

---

## Global Hotkeys

- Register custom **global keyboard shortcuts** in Settings
- Configurable modifier keys: Ctrl, Alt, Shift, Win
- Use hotkeys to show/hide WinWork or trigger specific actions
- Apps can also bind **hotkey triggers** for workflow execution
- **Rebindable built-ins** — **Settings → Interface → Global Hotkeys** lets you change:
  - **Global search** (default `Ctrl+Shift+W`)
  - **Toggle control bar** (default `Ctrl+Shift+B`)
  - Format: modifiers + key (e.g. `Ctrl+Alt+F5`); changes apply immediately, no restart needed

---

## Event Automation

Event Automation lets any link monitor external data sources and trigger actions when conditions are met — like a lightweight IFTTT built into each link.

### Opening the Editor
1. Right-click any link → **Edit** → scroll to **Event Automation**
2. Click **Configure** to open the Event Automation Editor

### Sources

Define one or more data sources to monitor:

| Source Type | Description |
|-------------|-------------|
| 🌐 Web Event | Fetch data from an HTTP/HTTPS URL (GET, POST, PUT, DELETE) |
| 📁 File System Event | Watch a file or folder for changes |
| ⏰ Time Event | Fire on a cron schedule |
| 💻 OS Event | Monitor battery, CPU, memory, disk, or run a custom command |
| 🌍 Network Event | Ping a host or check an HTTP status code |
| 🎤 Audio Event | Detect ambient sound levels |

Each source has an **alias** (e.g., `site1`) used to reference it in conditions.

**Test Source:** For Web sources, click **🧪 Test Source** to fetch data and preview the response in a WebView2 results window.

### Conditions

Conditions are organized into **groups**. Within a group, conditions combine with AND or OR logic. Groups themselves combine with a top-level AND/OR.

Each condition row has:
- **Source** — which source alias to evaluate
- **Element** — a JSON path (`data.temperature`), XPath (`/root/value`), or HTML tag (`<span class="price">`)
- **Load & Select** — opens a visual picker that auto-detects the content type (JSON, XML, or HTML) and lets you select the element interactively
- **Operator** — Contains, Equals, NotEquals, GreaterThan, LessThan, Changed, Matches, StartsWith, EndsWith, Exists, NotExists
- **Value** — the value to compare against

### Actions

When all conditions are met, one or more actions fire:

| Action | Description |
|--------|-------------|
| 🔔 Toast Notification | Windows toast with customizable title and message |
| 📧 Email Alert | Send email via SMTP |
| 🗣️ Text to Speech | Speak a message aloud |
| 📋 Popup Window | Display a popup dialog |
| 🔗 Webhook Call | POST to a URL |
| 🔊 Audio Alarm | Play a sound file |

### Testing

- **Test Rules** (top toolbar) — Fetches all sources, evaluates all conditions, and displays a styled HTML report in a WebView2 window showing pass/fail per condition and all fetched data.
- **Test Source** (per web source) — Tests a single source and shows its response data.

### Configuration Storage

Event Automation config is stored as JSON in the link's `EventAutomationConfigJson` column and syncs to the remote server automatically.

---

## Settings

### Storage Mode
| Mode | Description |
|------|-------------|
| **Local Only** | All data in local SQLite (`linker.db`) |
| **Remote Only** | All data on the remote Flask/MySQL server |
| **Local with Sync** | Local SQLite with bidirectional sync to remote |

### LAN sync
**Settings > Data & Storage > LAN sync** (Pro) keeps your own Windows and Mac computers the same over the local network: test the connection, pair by comparing a 6-digit code, press **Sync now**. It is separate from Remote API. See [LAN sync](LAN_SYNC.md).

### Computer chat
**Computer chat** (Pro) in the sidebar or the tray menu shows your paired computers as people you can write to. Send a text, a command or files to one of them, to a group you pick, or to all. Reply to a message, pin the commands you reuse, search everything that was said, see the icons move until you open a new message, mute a chat or turn its sounds off, and block a computer you don't want to hear from. See [Computer chat](COMPUTER_CHAT.md).

### Share files
**Share files** (Pro) in the sidebar or the tray menu sends files and folders to your paired computers, holds a shelf they can take files from, and can keep one shared folder the same everywhere. See [Share files](SHARE_FILES.md).

### Sync Configuration (Remote API, Local with Sync mode)
- **API URL** — remote server address
- **Credentials** — username/password for JWT authentication
- **Auto-sync interval** — how often to sync automatically
- **Several PCs** can change items. See the [remote server guide](SYNC_USER_GUIDE.md)
- **Conflict resolution** (Settings > Sync & Conflicts): Accept Server, Accept Local, or Save Server as Copy, which keeps both

### Interface — Animated Lighting Effect
- **Settings > Interface > Animated lighting effect** — an optional animated glow around window borders. Off by default. Choose a style:
  - **Breathing Glow** — a subtle single-color pulse of the border and a soft shadow bloom, in the color you choose.
  - **Rotating Rainbow** — a rainbow gradient border whose colors continuously sweep around the window.
  - **Rainbow Glow** — the rotating rainbow border plus a soft outer halo whose color cycles through the spectrum in sync.
- **Lighting effect color** — applies to the **Breathing Glow** style; the rainbow styles use the full color spectrum. Pick any color via the color dialog; applies live to every open window.
- **Dim glow on unfocused windows** (on by default) — only the active window animates at full strength; other open windows settle into a quiet, calmer glow. Turn off to have every open window keep animating at full strength regardless of focus.
- **Apply lighting effect to these windows** — a checklist of windows (Dock / Control Bar, Main Window, To Do List, Spreadsheet, Whiteboard, Notes, Settings, Edge Dock, Global Search, AI Chat, Computer Chat, Share Files, Terminal Workspace). Only the checked windows get the effect. **Defaults to the Dock / Control Bar** — check more windows to extend it.
- The style, color, focus, and window selection all apply live to every open window and are remembered between sessions.

### AI Chat
- **Settings > Advanced > AI Chat** — configure in-app natural language assistant
- **Enable AI Chat** — master toggle
- **Integration mode**:
  - **DirectTools** — tool calls run in-process (fastest)
  - **McpBridge** — tool calls route through the local MCP server (same path as Cursor/Claude Desktop)
- **LLM provider** — OpenAI, Anthropic, or Ollama (local)
- **Model** — provider-specific model id (e.g. `gpt-4o-mini`, `claude-3-5-sonnet-latest`, `llama3.2`)
- **Base URL** — optional override (Ollama default: `http://127.0.0.1:11434`)
- **API key** — stored in Windows Credential Manager (not the database)
- **Confirm destructive actions** — require confirmation before delete
- **Auto-start MCP server** — when using MCP bridge mode, start the MCP server automatically if stopped
- Open chat from the sidebar **AI Chat** button or **Open AI Chat** in settings
- The chat window uses the same **Application background color** and **transparency** from **Settings > Interface** (when "Use common style for all windows" is enabled)
- When common style is **off**, set a dedicated **AI Chat background color** and **transparency** under **Settings > Interface > AI Chat Window**, or **Settings > Advanced > AI Chat > Window appearance**
- Supports all link types (folders, todos, terminals, server profiles, etc.) and tags via tool calling

### MCP Server
- Enable/disable the built-in MCP (Model Context Protocol) server
- Configure host, port, and API key
- Optional HTTPS/TLS setup (see [HTTPS_SETUP.md](../deployment/HTTPS_SETUP.md))

### General
- **Theme**: Dark / Light mode
- **Start with Windows**: auto-launch on login

### Interface & desktop widgets
- **Settings → Interface** — theme colors, widget display modes (Topmost / Normal / Desktop)
  - **Application background color** and opacity apply to all windows when **Use common style for all windows** is on — including search popups (desktop search, Control Bar, edge dock) and Spreadsheet
  - **Dropdown/popup background color** styles ComboBox dropdowns and in-app context menus (tree, Spreadsheet cells/tabs, etc.); changes apply immediately via the shared brush
- **Widget control bar** — horizontal toolbar with search, Home, Add, To Do, Whiteboard, Spreadsheet, Terminal Workspace, Settings, and **?** Help (no WinWork or Dock buttons on the bar; use Settings / tray for Dock)
  - Hide with **✕** on the bar; restore via **Main window → 📊 Show/Hide Control Bar**, the global hotkey `Ctrl+Shift+B`, or re-enable in Interface settings
  - **Dock bar** (horizontal emoji toolbar): hide with **✕**; restore via **Main window → 📎 Show/Hide Dock Bar** or Interface settings
  - **System tray menu** includes **Show/Hide Control Bar** and **Show/Hide Dock Bar** when the main window is minimized
- **Dock bar** — draggable emoji toolbar; hide with **✕**; restore in Interface settings
- **Edge dock**, desktop search widget, desktop terminal widget — independent toggles

### Help & Troubleshooting
- **In-app Documentation** — click **?** on the main window, control bar, Spreadsheet, To Do List, Settings, Global Search, or Whiteboard to open the Help window (embedded topics with search and links that open Spreadsheet, Settings, logs, etc.)
- **Settings → Help & Troubleshooting → System Info & Logs** — version, database, migrations, integrity check, log file shortcuts, diagnostics export
  - **Data & Log Locations** subsection lists every folder/file WinWork reads or writes (database, backups, startup/debug logs, WebView2 data, sync config) with a live found/missing status and an **Open in Explorer** button per row — useful for confirming where your data actually lives, especially since not everything is under the same AppData root
  - Missing folders are recreated automatically the next time WinWork starts, so a fresh or moved profile self-heals instead of failing silently
- **Settings → Help & Troubleshooting → About** — app info, including the edition (**Basic** or **Pro**), with links to System Info. The edition also shows in the title bar of the main and Settings windows
- **Settings → Advanced → Developer Tools** — credentials viewer, background services (moved from old Development page)
- Startup / install failures show a **WW-####** error code with **Open debug logs** and **Learn more** (see [TROUBLESHOOTING.md](../support/TROUBLESHOOTING.md#ww-error-codes))

### Database & upgrades
- **Settings → Database** — backup folder, auto-backup before upgrades
- **Settings → Backup** — manual backup/restore
- Startup/upgrade log: `%AppData%\WinWork\logs\startup\latest.log`
- After a version upgrade, a one-time notification may show the backup path and link to System Info

---

## Apps (Workflow Automation)

Apps Management is WinWork's visual workflow engine — similar to Power Automate. Build workflows by dragging components onto a canvas, connecting them with data flow lines, and setting triggers.

### Accessing Apps
Click **"Apps"** in the main toolbar or menu to open the Apps Management window.

### Creating an App
1. Click **[+ New App]**
2. Enter **Name**, **Description**, and optionally check **ShowInMenu**
3. Click **Save**
4. Click **[🎨 Design]** to open the workflow designer

### Workflow Designer

**Three sections:**
- **Left Panel** — component palette (categorized)
- **Center Canvas** — drag-and-drop design area
- **Component Blocks** — visual elements with icons and connections

**Adding components:**
1. Click a component in the palette → it appears on the canvas
2. Drag to reposition

**Connecting components:**
1. Right-click source component → **"Create Connection From Here"**
2. Click the target component
3. Set **FromOutput** (variable name from source) and **ToInput** (variable name for target)
4. Optionally add a **Condition** expression

**Configuring components:**
1. Double-click any component on the canvas
2. Edit the JSON configuration
3. Save

### Available Components (48 total)

Components are organized into 7 categories:

| Category | Components |
|----------|-----------|
| **Logic** | VariableSet, Condition, Wait, InvokeApp, Loop, ForEach, Switch, TryCatch, Parallel, ReturnValue, Comment |
| **DataSource** | HttpRequest, Database, WebSearch, FileRead, FileWrite, JsonParse, XmlParse, CsvParse, RegexMatch |
| **Action** | DisplayModal, Notification, TextToSpeech, SendEmail, RunProcess, OpenUrl, CopyToClipboard, WriteLog, PlaySound, Screenshot |
| **Input** | Form, FileDialog, ConfirmDialog, InputBox, DatePicker, ColorPicker |
| **String** | StringConcat, StringReplace, StringSplit, StringFormat, StringTrim, StringSubstring, StringContains, StringLength, Base64Encode, Base64Decode |
| **Array** | ArrayAdd, ArrayRemove, ArrayFilter, ArraySort, ArrayMap, ArrayJoin, ArrayCount, ArrayDistinct |
| **Variable** | SetVariable, GetVariable, IncrementVariable, DecrementVariable |

### Triggers

Apps can be triggered automatically:

**Cron Triggers (schedule):**
- Set a cron expression: `*/5 * * * *` (every 5 min), `0 9 * * *` (9 AM daily)
- WinWork must be running for cron triggers to fire

**Startup Triggers:**
- Execute the workflow when WinWork starts

**Hotkey Triggers:**
- Bind a keyboard shortcut (e.g., `Ctrl+Alt+A`)
- Workflow executes when the hotkey is pressed

**Adding a trigger:**
1. Select the app → click **[⏰ Triggers]**
2. Click **[Add]**
3. Choose type (Cron / Startup / Hotkey)
4. Configure and **Enable**
5. Save

### GoToApp Dropdown
Apps with **ShowInMenu** checked appear in the **GoToApp** dropdown in the main navigation. Selecting one executes it immediately.

### Execution History
1. Select an app → click **[📊 History]**
2. Filter by status: All, Success, Failed, Running
3. View duration, trigger source, and error messages

### App Versioning
- **Publish** a snapshot of an app as a version
- **Restore** to any previous version
- View version history

### Component Configuration Examples

**HttpRequest:**
```json
{
  "Url": "https://api.example.com/data",
  "Method": "GET",
  "Headers": { "Authorization": "Bearer TOKEN" }
}
```

**Database:**
```json
{
  "DatabaseType": "sqlite",
  "ConnectionString": "Data Source=myapp.db",
  "Query": "INSERT INTO Users (Name) VALUES ('{{Username}}')"
}
```

**Notification (Email):**
```json
{
  "Type": "email",
  "Title": "Daily Report",
  "Message": "Data: {{ResponseBody}}",
  "EmailTo": "user@example.com",
  "SmtpHost": "smtp.gmail.com",
  "SmtpPort": 587
}
```

**Form:**
```json
{
  "Title": "User Registration",
  "Fields": [
    { "Name": "Username", "Label": "Name:", "Type": "text", "Required": true },
    { "Name": "Email", "Label": "Email:", "Type": "text", "Required": true }
  ]
}
```

### Best Practices
- Name steps descriptively for easier debugging
- Test workflows manually before enabling triggers
- Verify variable names match between connected components
- Use conditions to control data flow
- Check execution history for errors
- Avoid circular dependencies (apps calling themselves)

For full component documentation, see [APPS_MANAGEMENT.md](APPS_MANAGEMENT.md).

---

## Keyboard Shortcuts

| Shortcut | Action |
|----------|--------|
| Single-click | Select item for editing |
| Double-click | Open / launch item |
| Arrow keys | Navigate tree |
| Space | Expand / collapse folder |
| Enter | Save (when editing in text fields) |
| Escape | Cancel current edit / close dialog |
| Tab | Navigate between form fields |
| F11 | Toggle slideshow full-screen |
| `Ctrl+S` | Force save (whiteboard window) |
| `Ctrl+Shift+S` | Screen snip (whiteboard window) |
| `Ctrl+Shift+W` | Open global search (system-wide, rebindable in Settings → Interface) |
| `Ctrl+Shift+B` | Show / hide the widget control bar (system-wide, rebindable in Settings → Interface) |
| Global hotkeys | Configurable in Settings |

---

## Deployment & Publishing

### Self-Contained Build
- Run `run_and_publish.ps1` to build, publish, and brand the app
- Output: single-file self-contained `.exe` (no .NET install required on target)
- Default output: `C:\bin\WinWork\` (includes WebView2 bootstrapper and `publish.log`)
- Custom icon is embedded in the executable

### Portable Usage
- Copy the published folder to any Windows 10/11 machine
- User data lives in `%AppData%\WinWork\` (database, settings, logs) — survives exe upgrades
- To transfer data: copy `workops.db` or use **Settings → Backup**

### Upgrades
- Replace the **entire publish folder** (or at minimum `WinWork.UI.exe` and `wwwroot\`) — user data in `%AppData%\WinWork\` is preserved
- On startup, WinWork auto-backs up before migrating (default) or prompts you (when **Auto-backup before database upgrades** is off in Settings → Database)
- If backup fails, WinWork asks before continuing without a backup
- Automatic backups go to `Documents\WinWork\Backups` by default (`winwork_bk_YYYYMMDD_HHmmss.db`)
- Failed schema updates block startup and show the backup path when available
- View the upgrade log: **Settings → Help → System Info & Logs → View Startup / Upgrade Log**

---

## Troubleshooting

### Application Won't Start
- Verify Windows 10/11
- Try running as Administrator
- Check that no other instance is running with a lock on the database
- Note the **WW-####** code on the error dialog; use **Open debug logs** or see [TROUBLESHOOTING.md](../support/TROUBLESHOOTING.md#ww-error-codes)

### Database Errors
- Ensure write permissions to `%AppData%\WinWork\`
- Check disk space
- Restore from `Documents\WinWork\Backups` if needed
- Manual backup: **Settings → Backup → Create Backup Now**
- Integrity failures block migration (**WW-2001**) — see **Settings → Help → System Info & Logs**

### Links Won't Open
- Verify the file/URL still exists at the specified path
- Check that the associated application is installed
- Some system locations require admin rights

### Icon Not Showing
- Clear the Windows icon cache
- Rename the executable to force icon refresh
- Re-run `run_and_publish.ps1` to re-embed the icon

### Performance
- Large numbers of items may slow the tree view — use search
- Restart the app occasionally to refresh database connections
- Organize with folders to keep the tree manageable

### Getting Help
- Check other documentation in the `docs/` folder
- See [TROUBLESHOOTING.md](../support/TROUBLESHOOTING.md) for detailed solutions
- See [DEBUG.md](../support/DEBUG.md) for developer debugging info

---

*For developer documentation, see [DEVELOPMENT.md](../dev/DEVELOPMENT.md). For architecture details, see [ARCHITECTURE.md](../dev/ARCHITECTURE.md).*
