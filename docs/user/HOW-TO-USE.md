# WinWork — How to Use

Quick-start guide for everyday usage.

---

## Getting Started

1. **Launch WinWork** — the database is created automatically on first run
2. The main window shows a **tree view** (left) and **edit/detail panel** (right)
3. Use the **toolbar** for Add, Tags, Settings, and more
4. Use the **search bar** for instant filtering across all items

---

## Adding Items

1. Click **[+] Add** in the toolbar, or **right-click → Add** in the tree
2. Choose a **Type** — the form adapts to show type-specific fields
3. Fill in required fields (Name is always required; URL/Path depends on type)
4. Optionally assign **Tags**, set **Parent Item**, toggle **Hotclick** or **Windows Start**
5. Click **Save**

### Supported Link Types

| Type | What It Does | Example Input |
|------|-------------|---------------|
| **Folder** | Container for nesting other items | — |
| **Web URL** | Opens in default browser | `https://github.com` |
| **File Path** | Opens file with default app | `C:\Docs\report.pdf` |
| **Application** | Launches executable (with args) | `"C:\Program Files\VS Code\Code.exe" --new-window` |
| **Folder Path** | Opens directory in Explorer and/or shells | `C:\Users\Name\Documents` |
| **Windows Store App** | Launches UWP app | `ms-windows-store://pdp/?productid=...` |
| **System Location** | Opens Control Panel / Settings | `ms-settings:display`, `shell:desktop` |
| **Notes** | Rich-text notes (no URL needed) | Free-form text editor |
| **Terminal** | Runs shell commands | PowerShell / Git Bash / CMD commands |
| **Time** | Scheduled reminder | Set date, recurrence, notification style |
| **ToDo** | Task with status tracking | Status: Not Started → In Progress → Completed |
| **WebView** | Embedded browser window | Any URL rendered in WebView2 |
| **Slideshow** | Multi-panel URL rotator | Configure layout, URLs, refresh intervals, transitions |
| **Sticky Note** | Floating sticky note | Custom color, font, auto-save |

### Browse Buttons

For File Path, Folder Path, and Application types, use the **Browse** button to pick files/folders visually instead of typing paths.

---

## Organizing Content

- **Folders** — create folder items and set them as parent for other items
- **Unlimited nesting** — folders inside folders
- **Drag & drop** — reorder items within the tree
- **Parent Item dropdown** — change an item's parent when editing
- **Sort order** — items are sorted within their parent

### Right-click tree actions

Right-click any item or folder in the left navigation for these actions:

- **🔤 Rename** — edit the name inline in the tree. **Enter** saves, **Esc** cancels.
- **✂️ Cut** → **📋 Paste** — move an item/folder. Paste onto a folder to drop it inside, or onto another item to place it as a sibling.
- **📑 Copy** → **📋 Paste** — duplicate an item, or a whole folder and its contents; the copy's name gets a " (Copy)" suffix.
- **🔄 Refresh** — reload the tree from the database.

> Cut/Copy clipboard is per-session and resets when WinWork restarts.

---

## Tags

1. Open **Tag Manager** from the toolbar
2. Create tags with custom **name** and **color**
3. When editing any item, assign one or more tags
4. Tags are visual labels — they appear as colored badges

---

## Search

- **Search bar** at the top filters in real-time as you type
- Searches across **Name**, **URL**, **Description**, and **Notes**
- **Global Search** (hotkey) opens a search overlay from anywhere in the app
- Case-insensitive, partial matching

---

## Opening Items

- **Double-click** any item to open/launch it
- Web URLs → browser, files → default app, applications → launch, folders → Explorer
- Notes → opens Notes editor, Terminal → executes commands, WebView → embedded browser
- Slideshow → opens slideshow window with configured panels
- Sticky Note → opens floating sticky note window
- Time/ToDo items open their respective management views

---

## Hotclicks & Hot Navigation

- **Hotclicks** — mark any item as a hotclick for quick access in a dedicated panel
- **Hot Navigation** — create custom navigation panels with grouped links
- Both accessible from the main window sidebar

---

## System Tray

- WinWork places an icon in the **system tray**
- **Closing the main window** hides to tray (does not exit)
- **Tray menu** provides:
  - Show/Hide main window
  - Hotclicks quick-launch
  - HotNav folder menus
  - Exit WinWork
- **Per-item tray placement**: set items to appear in MainMenu or QuickLaunch submenu

---

## Windows Startup

- Enable **"Start with Windows"** in Settings
- Items with **IsWinStartEnabled** checked are auto-opened on login
- The app starts silently in the tray when launched at startup

---

## Terminal Items

1. Create a **Terminal** type item
2. Enter commands in the **Command** field
3. Choose **Terminal Type**: PowerShell, Git Bash, or CMD
4. Optionally set a **Cron Schedule** for automatic execution (e.g., `*/5 * * * *`)
5. Double-click to execute

---

## Time & Reminders

1. Create a **Time** type item
2. Set **Start At** date/time
3. Choose **Recurrence**: None, Hourly, Daily, Weekly, Monthly, Yearly
4. Set **Notify Before** minutes and **Notification Type** (Balloon, Toast, Custom, Text-to-Speech)
5. Snooze active reminders when notified

---

## ToDo Items

1. Create a **ToDo** type item
2. Set **Status**: Not Started, In Progress, Completed, On Hold
3. Optionally enable **Reminders** with interval and notification type
4. View and manage tasks in the ToDo panel

---

## Slideshow

1. Create a **Slideshow** type item
2. Configure the slideshow:
   - **Layout**: Full Screen, Two Columns, Two Rows, Four Squares
   - **Panels**: each with a URL, refresh interval, and transition effect
   - **Transitions**: None, Fade, Slide Left/Right/Up/Down
3. Double-click to open the slideshow window
4. Toggle **full-screen mode** with the button or `F11`

---

## Sticky Notes

1. Create a **Sticky Note** type item
2. Enter content in the **Notes** field
3. Double-click to open a floating sticky note window
4. Customize **background color**, **font color**, **font family**, and **font size** using color swatches or custom picker
5. The title bar, color swatches, and font controls auto-hide when the mouse leaves — hover to reveal
6. Content and style changes are auto-saved
7. Enable **Show in Dock** to pin the item to the edge dock panel

---

## Import & Export

- **Import from browsers**: Chrome, Firefox, Edge bookmarks
- **Import from JSON**: WinWork JSON export format
- **Export formats**: JSON, HTML (bookmarks), CSV
- Access via toolbar or menu

---

## Settings

- **Search bar**: type in the search box at the top of the left panel to find any setting by
  name or keyword. Click a result (or press **Enter** for the first match) to jump straight to
  that page — the matching control is scrolled into view and briefly highlighted. Press **Esc**
  or the **✕** to clear.
- **Storage Mode**: Local Only, Remote Only, or Local with Sync
- **LAN sync** (Data & Storage): pair your own Windows and Mac computers. See [LAN sync](LAN_SYNC.md)
- **Remote API** (Data & Storage): sign in to a WorkOps server. See the [remote server guide](SYNC_USER_GUIDE.md)
- **MCP Server**: Enable/disable, set host/port/API key, HTTPS
- **Theme**: Dark / Light mode
- **Startup**: Start with Windows option

### Window colours & transparency

- **Use common style for all windows** (Interface page): when on, one background colour and
  transparency apply to every window. Turn it off to set the main window and dropdown/popup
  colours independently.
- **Default transparency**: Free builds start at 80% window opacity by default; Pro builds start
  at 95%.
- Pick a colour with the colour button or type a hex value, then **Save Interface Settings** —
  the colour applies immediately and persists.

---

## Desktop Widgets & Docks

WinWork has several optional always-available surfaces. Enable each on **Settings → Interface →
Desktop Widgets**, and choose a **display mode** for each: *Topmost* (floats above windows),
*Normal* (regular window), or *Desktop* (pinned behind desktop icons).

- **Edge dock** — a thin strip on the left screen edge that expands on hover into a vertical
  menu (Home, Hotclicks, HotNavs, Times, To Do, Apps, Tools, Add New, Settings). Click the
  **📌 pin** button in its header to keep it open until you unpin it; the pinned state is
  remembered across restarts.
- **Dock bar** — a floating **horizontal toolbar** with the same menu actions as the edge dock.
  **Drag it anywhere** by its handle (☰) and WinWork remembers its position. Enable it with
  *Enable WinWork dock bar (horizontal, draggable)*.
- **Widget control bar** — a compact horizontal "soundbar" with Home, Add, To Do, **Whiteboard**, **Spreadsheet**, Terminal Workspace, Settings, **?** Help, and integrated search (Dock / WinWork buttons are not on the bar — use Settings or the tray for Dock). **Hide** it with the ✕ on the bar; **restore** it from **Main window → 📊 Show/Hide Control Bar** (label reflects current state), the **system tray menu**, or **Settings → Interface → Enable widget control bar**. Active sub-widgets are highlighted on the bar.
- **Dock bar** — alternate horizontal toolbar; hide with ✕, restore from **Main window → 📎 Show/Hide Dock Bar** or the **system tray menu**.
- **Desktop search widget** and **Desktop terminal workspace** — standalone floating widgets.

All of these can run independently — enable any combination you like.

### Hiding and restoring the control bar

1. Click **✕** on the right of the widget control bar to hide it (setting is saved).
2. To bring it back:
   - Press **`Ctrl+Shift+B`** (global hotkey, works from anywhere in Windows; rebindable under **Settings → Interface → Global Hotkeys**), or
   - **Main window** → **📊 Show/Hide Control Bar** in the top navigation bar (label updates with visibility), or
   - Hover the left edge for the sidebar → **Show/Hide Control Bar**, or
   - **System tray menu** → **Show/Hide Control Bar**, or
   - **Settings → Interface** → enable **Widget control bar (horizontal soundbar)**

The **Dock bar** (emoji toolbar) hides similarly via its ✕; re-enable under **Settings → Interface → Enable WinWork dock bar**.

---

## Whiteboard (quick start)

1. Add a **Whiteboard** link or click **🎨 Whiteboard** on the control bar.
2. Use **🎨** in the canvas toolbar for grid / dots / solid / transparent backgrounds.
3. Use **✂** or `Ctrl+Shift+S` for screen snips; **📷** for PNG export (full board or selection).
4. See [Whiteboard guide](WHITEBOARD.md) for templates, AI, snapshots, and build instructions.

---

## Spreadsheet (quick start)

1. Add a **Spreadsheet** link (desktop: control bar / main window; web: **Links** → type Spreadsheet → **Open spreadsheet**).
2. Click cells to type; use sheet tabs to switch, add, rename, or delete sheets. On desktop, **Ctrl+F** finds text; column-header ▽ filters rows.
3. Right-click cells or sheet tabs (desktop) for Cut/Copy/Paste, insert/delete row/column, or rename/duplicate/move sheets. Global search matches cell text and opens the hit cell.
4. See [User Manual → Spreadsheet](USER_MANUAL.md#spreadsheet) for details (no formulas yet; web v1 is grid + sheets + CSV export).

---

## Apps (Workflow Automation)

1. Open **Apps Management** from the menu
2. Create a new app (workflow)
3. Use the **Visual Designer** to drag components onto the canvas
4. Connect steps with data flow lines
5. Configure each step's inputs and settings
6. Set **Triggers**: manual, cron schedule, app startup, or webhook
7. **Run** to execute the workflow
8. View **Execution History** for past runs

48 components are available across categories: Logic, DataSource, Action, Input, String, Array, Variable.

---

## In-app Help

1. Click **?** on the main window, widget control bar, Spreadsheet, To Do List, Settings, Global Search, or Whiteboard.
2. Browse topics (Getting started, Spreadsheet, Search, Control bar, Settings, Troubleshooting) or use the Help search box.
3. Follow in-topic links to open Spreadsheet, Settings, the startup log, and other surfaces.
4. For install/startup failures, note the **WW-####** code and use **Open debug logs** / **Learn more** on the dialog — see [TROUBLESHOOTING.md](../support/TROUBLESHOOTING.md#ww-error-codes).

---

## Keyboard Shortcuts

| Shortcut | Action |
|----------|--------|
| Double-click | Open/launch item |
| Single-click | Select for editing |
| Arrow keys | Navigate tree |
| Space | Expand/collapse folder |
| Escape | Close dialog / cancel |
| F11 | Toggle slideshow full-screen |
| Ctrl+F | Find in Spreadsheet |
| Global hotkeys | Configurable in settings |

---

## Troubleshooting

- **Icon not showing?** Clear Windows icon cache or rename the exe
- **Links won't open?** Verify the path/URL still exists
- **Database errors?** Check file permissions; try running as Administrator; note any **WW-####** code
- **Publish fails?** Close running WinWork instances before publishing

See [TROUBLESHOOTING.md](../support/TROUBLESHOOTING.md) for detailed solutions.
