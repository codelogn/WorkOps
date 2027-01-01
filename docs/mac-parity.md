# Mac ↔ Windows feature parity

The Mac app (`apps/mac`, Avalonia) shares the Windows database schema and Core services, so items made on
either side open on the other. This page lists every Windows feature and how the Mac app handles it.
See [Mac README](../apps/mac/README.md) for install, build and platform limits.

✅ same feature · ↪ native macOS equivalent · ⏳ not on Mac yet · — not applicable on macOS

## Item types

| Windows item type | Mac | How it works on Mac |
|---|---|---|
| Folder, Web URL, File, Folder Path, Application | ✅ | `open`. Folder Path targets: Explorer → Finder, any shell target → one terminal window at the folder |
| Notes | ✅ | Note window, saves as you type. Windows rich-text notes stay read-only (formatting kept) |
| Sticky note | ✅ | Floating note in its own colours; "keep on top" pins it; pinned notes reopen at launch |
| To Do | ✅ | To-dos window and item editor (status, due, priority, reminders). Recurrence rules are kept, edited on Windows |
| Terminal | ↪ | Runs the command in Terminal.app (or the app chosen in Settings). PowerShell → `pwsh`, Git Bash/WSL → `bash`, CMD → login shell |
| Terminal Workspace | ↪ | Each session opens as its own terminal window/tab: local shells, SSH profiles, saved Server items |
| Server (SSH) | ↪ | `ssh` in the terminal app with port and key; password kept in the Mac Keychain ("Copy password" in the menu) |
| Server (RDP) | ↪ | `rdp://` link opened by Microsoft's Windows App |
| Web Service | ✅ | Same request (shared `WebServiceRunner`); response window shows status, headers and body |
| Whiteboard | ✅ | The same Excalidraw app Windows embeds, served by WorkOps on 127.0.0.1 and opened in the default browser; saves the same JSON, snapshots included |
| Spreadsheet | ✅ | Native grid: sheets, row/column moves, sort, fill down, find & replace, CSV import/export (shared matrix ops) |
| Web View | ↪ | Opens in the default browser (Avalonia has no embedded browser) |
| Slideshow | ↪ | Opens every page in the default browser; the Windows layout and timing are kept for Windows |
| Event Automation | ⏳ | Shown in the library, opens on Windows |
| Windows Store App, System Location | — | Windows-only targets; shown, not opened |

## Library management

| Windows feature | Mac |
|---|---|
| Tree, search, drag & drop, move to top level | ✅ |
| Context menu: open, edit, rename, cut, copy, paste, duplicate (deep copy), favorite, copy URL, add here, delete | ✅ plus Show in Finder |
| Keyboard: Ctrl+C/X/V, Ctrl+D, Ctrl+N, Delete | ↪ Cmd+C/X/V, Cmd+D, Cmd+N (Cmd+Shift+N folder), Cmd+Delete, Cmd+Shift+R rename |
| Quick Access: Favorites, Recent | ✅ sidebar views |
| Tag management (add, rename, recolour, delete) | ✅ deleting a tag keeps its items |
| Hot Navs (multi-root, depth, files) | ✅ manager window; menu-bar menus open on click |
| Hotclicks | ✅ "Show in the menu bar" on any item |
| Times (live countdowns) | ✅ |
| Start with Windows (per item) | ↪ "Open when WorkOps starts" |

## Data and storage

| Windows feature | Mac |
|---|---|
| SQLite database, schema updates without migrations | ✅ `~/Library/Application Support/WorkOps/workops.db` |
| Export / Import (WorkOps JSON 2.0) | ✅ Same format; the Mac export also carries every per-type config, and leaves out secrets |
| Import Chrome / Edge / Firefox bookmarks | ✅ plus Safari bookmark HTML |
| Export bookmarks HTML / CSV | ✅ |
| Database backup | ✅ manual backup (online SQLite backup), and one before every import |
| Sample data on first run | ✅ asks once ("Add sample items?"), with Mac items: apple.com/macos, your Documents folder (opens in Finder) and Calculator.app. Default Hot Nav folders point to `~/Documents` and `/Applications`, unless the library is already paired with a LAN sync device |
| LAN peer sync and conflict review | ✅ (earlier PRs), plus a troubleshooting log (see `lan-peer-transport.md`) |
| Computer chat between paired computers, with groups, picture previews, search, replies, pins, blocking, notifications, sounds, moving icons and opening by itself | ✅ same engine and parts (see [Computer chat](user/COMPUTER_CHAT.md)) |
| Share files: send to a device, shelf, shared folder | ✅ same window and engine (see [Share files](user/SHARE_FILES.md)) |
| Credentials | ↪ Mac Keychain. Passwords saved on Windows stay in Windows Credential Manager and are not synced |

## Not on Mac yet

Apps workflow designer and its cron/hotkey/startup triggers, AI chat, per-item rules, Event Automation,
MCP server, browser-extension bridge, remote cloud sync, scheduled automatic backups,
the whiteboard's AI and screen-snip buttons, the spreadsheet-style bulk to-do editor and the
Windows shell widgets (edge dock, tool dock, taskbar search bar, control bar).
