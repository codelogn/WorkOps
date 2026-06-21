# WinWork Terminals — Feature Requirements

## Overview

Implement a new **Terminals** item type inside WinWork that groups multiple terminal sessions (local and/or SSH remote) into a named workspace. Opening the item launches an in-app tabbed terminal window with all configured sessions. The feature integrates with Windows Explorer via a right-click context menu entry, uses Windows Credential Manager for secure secret storage, and is fully license-safe for corporate redistribution.

A profile can also point at a saved **Server** vault item instead of repeating its own host/username/credentials — see [SERVERS.md](SERVERS.md) for the Server item type, RDP auto-login, and how that "Saved Server" mode keeps one source of truth between a vault Server and any workspace tabs that reference it.

---

## Goals

1. Allow users to define a named set of terminal sessions (local shells + SSH servers) as one WinWork item.
2. Launch all sessions as tabs in a single in-app terminal window.
3. Secure password and SSH key passphrase storage with zero plaintext in the database.
4. Surface terminal workspaces from Windows Explorer folder right-click without admin rights.
5. Non-blocking save-time warnings for missing dependencies.
6. No third-party runtime libraries — native Windows and .NET only.

---

## Non-Goals / Out of Scope

- Bundling or redistributing Git Bash.
- COM-based shell extensions (deferred to future phase).
- SFTP file browser (deferred to future phase).
- SSH port-forwarding UI (deferred to future phase).
- Modifying the existing **Terminal** link type (preserved unchanged).

---

## Architecture Decisions

| Decision | Choice | Reason |
|---|---|---|
| Terminal rendering engine | Native ConPTY via P/Invoke, parsed/rendered by `TerminalControl` | Full I/O ownership, extensible, no license issues |
| VT100/xterm escape-sequence parsing | `VtNetCore` (MIT-licensed, netstandard2.0) | Avoids hand-writing an ANSI parser; gives real `vim`/`htop`/`less` support |
| SSH execution | Windows OpenSSH ssh.exe (built into Win10/11) | No extra install, corporate-safe |
| Secret storage | Windows Credential Manager | OS-managed DPAPI encryption, per-user, no admin |
| Local shells | powershell.exe, cmd.exe, pwsh.exe (if installed), wsl.exe (if installed) | Native Windows only |
| Git Bash | Optional fallback only if already installed on machine, never bundled | GPL licensing risk for redistribution |
| Explorer context menu | HKCU registry entry, no COM, no admin | Works on locked-down corporate machines |
| Save validation | Warning-only, non-blocking | Productivity over strictness |
| Licensing | Zero third-party runtime dependencies | Safe redistribution on any corporate machine |

---

## Data Model

### LinkType

New enum value added to `WinWork.Models.LinkType`:

```
Terminals = 16
```

Existing `Terminal = 8` is preserved and unchanged.

### Link Model Extension

New column added to the `Links` table:

```
TerminalsConfigJson TEXT NULL   -- JSON-serialized TerminalsConfig object (max 20000 chars)
```

### TerminalsConfig Schema

```json
{
  "version": 1,
  "maxAutoOpenTabs": 10,
  "profiles": [
    {
      "id": "3f2504e0-4f89-11d3-9a0c-0305e82c3301",
      "name": "Dev Server",
      "mode": "SSH",
      "order": 0,
      "ssh": {
        "host": "192.168.1.10",
        "port": 22,
        "username": "admin",
        "authType": "OpenSSHKey",
        "keyPath": "C:\\Users\\user\\.ssh\\id_rsa",
        "credentialKey": "7c9e6679-7425-40de-944b-e07fc1f90ae7"
      },
      "startupCommand": "cd /opt/app && tmux attach"
    },
    {
      "id": "6ba7b810-9dad-11d1-80b4-00c04fd430c8",
      "name": "Local PowerShell",
      "mode": "Local",
      "order": 1,
      "local": {
        "shell": "powershell",
        "startupDirectory": "C:\\Projects",
        "startupCommand": ""
      },
      "credentialKey": null
    }
  ]
}
```

**Profile modes:** `Local`, `SSH`, `ServerRef` ("Saved Server" in the editor — connects using a saved
vault Server item's host/username/credentials instead of its own; see [SERVERS.md](SERVERS.md))

**Local shell values:** `powershell`, `cmd`, `pwsh`, `wsl`

**SSH auth types:** `OpenSSHKey`, `Password`

**credentialKey:** A GUID referencing a Windows Credential Manager entry. Never stores a plaintext secret. `null` when no auth is configured.

### Credential Manager Key Format

```
WinWork:terminal:<link-id>:<profile-id>:password
WinWork:terminal:<link-id>:<profile-id>:passphrase
```

Entries are created when user saves a credential via the editor. Entries are deleted when the Terminals item is deleted or when the profile is removed from the editor.

---

## UI: Link Dialog (Add/Edit)

### Terminals Panel

Shown only when `LinkType == Terminals`. Displays:

- Summary text: e.g. `3 profiles (2 SSH, 1 local)`
- **Configure Terminals...** button — opens `TerminalsEditorWindow`

### Save-Time Warnings (non-blocking yellow banner)

| Condition | Warning text |
|---|---|
| SSH profile exists, ssh.exe not found | ⚠ Windows OpenSSH (ssh.exe) not found. SSH profiles will fail to connect. Enable via Windows Optional Features. |
| Local profile uses pwsh, pwsh.exe not found | ⚠ PowerShell 7 (pwsh.exe) not found. That profile will fail to launch. |
| Local profile uses wsl, wsl.exe not found | ⚠ WSL not found on this machine. That profile will not launch. |
| SSH profile missing host or username | ⚠ One or more SSH profiles are missing a host or username. |
| Auth type set but no credential stored | ⚠ Auth configured but no credential stored yet. Open Configure to set it. |

**Save is always allowed — warnings never block.**

---

## UI: Terminals Editor Window (TerminalsEditorWindow)

Full-screen WPF dialog using the same dark window style as WebServiceEditorWindow (WindowStyle=None, AllowsTransparency=True, custom title bar, dark background).

### Layout

```
+----------------------------------------------------------+
| [x]  Configure Terminals: [workspace name]              |
+----------------------------------------------------------+
|                                                          |
| [ + Add Profile ]                                        |
|                                                          |
| +-- Profile 1 -----------------------------------+ [^][v][x] |
| | Display name: [ Dev Server                   ]          |
| | Mode:         [ SSH v ]                                 |
| |                                                         |
| | Host:     [ 192.168.1.10    ]  Port: [ 22 ]            |
| | Username: [ admin           ]                           |
| | Auth:     [ OpenSSH Key v   ]                           |
| | Key file: [ C:\...\id_rsa  ] [Browse]                  |
| | Passphrase: ● Stored ✓        [Change]                 |
| | Startup command: [ cd /opt/app && tmux attach ]         |
| +--------------------------------------------------------+  |
|                                                          |
| +-- Profile 2 -----------------------------------+ [^][v][x] |
| | Display name: [ Local PowerShell             ]          |
| | Mode:         [ Local v ]                               |
| |                                                         |
| | Shell:            [ powershell v ]                      |
| | Startup directory:[ C:\Projects  ] [Browse]            |
| | Startup command:  [                ]                    |
| +--------------------------------------------------------+  |
|                                                          |
| Max auto-open tabs: [ 10 ]                               |
|                                                          |
| ⚠ ssh.exe not found. SSH profiles may not connect.      |
|                                                          |
| [Cancel]                               [Save]            |
+----------------------------------------------------------+
```

### Dynamic Fields Per Mode

**When Local is selected, show:**
- Shell dropdown: `powershell`, `cmd`, `pwsh`, `wsl`
- Startup directory field + Browse button (folder picker)
- Startup command field (optional)

**When SSH is selected, show:**
- Host field
- Port field (default `22`)
- Username field
- Auth type dropdown: `OpenSSH Key`, `Password`
- If `OpenSSH Key`: key file path field + Browse button + passphrase status + Change button
- If `Password`: password status label + Set/Change button
- Startup command field (optional — e.g. run a remote command immediately after login)

**When Saved Server is selected, show:**
- A dropdown of vault Server items with OS = Linux (Windows servers open RDP, not a terminal tab)
- A short note that the tab connects using that Server's host/username/credentials, and that
  editing the Server later changes what the tab connects with on its next open

### Credential Sub-Dialog

Opens when user clicks "Set Credential" or "Change":
- For key passphrase: single masked password input box + Save button
- For password: username (pre-filled read-only) + masked password input box + Save button
- Writes directly to Windows Credential Manager
- No plaintext is stored anywhere else

### Profile Management

- Profiles can be reordered with up/down arrows
- Removing a profile also removes its Credential Manager entries
- Each profile has a generated GUID id assigned at creation

---

## UI: Terminal Workspace Window (TerminalWorkspaceWindow)

Opens when a Terminals item is activated (clicked/opened).

### Layout

```
+--[ WinWork Terminal: Dev Environment ]-------------------+
| [ Dev Server ● ] [ Local PS ● ] [ Build Box ○ ]  [ + ]  |
+----------------------------------------------------------+
|                                                          |
|  admin@dev-server:/opt/app$  tmux attach                |
|  [attached to session main]                             |
|                                                          |
|                                                          |
+----------------------------------------------------------+
```

### Tab Behaviour

- One tab per configured profile, in `order` sequence
- Green dot `●` = connected/running, grey dot `○` = disconnected or error
- Clicking a disconnected tab shows a **Reconnect** button in that tab's content area
- Closing a tab does not close the window — remaining tabs continue running
- Closing the window terminates all active sessions
- Tabs open concurrently up to `maxAutoOpenTabs`; additional profiles are queued

### Session Lifecycle

1. Window opens — sessions for all profiles (up to `maxAutoOpenTabs`) are started concurrently
2. Local profiles: shell process spawned directly via ConPTY
3. SSH profiles: `ssh.exe` spawned via ConPTY with arguments resolved from the config and credentials from Credential Manager
4. If a required credential is missing at launch: a per-tab inline prompt appears offering to enter and save to Credential Manager
5. Session exit: tab shows disconnected state with Reconnect option; does not close automatically

### SSH Execution Pattern

```
ssh.exe -i "C:\Users\user\.ssh\id_rsa" -p 22 admin@192.168.1.10
```

- Key path passed via `-i`
- Passphrase/password: `TerminalControl` watches the decoded ConPTY output for a `password:`/`passphrase` prompt during the first ~15 seconds after connecting and types the stored secret once, automatically
- ssh.exe resolved from: PATH, then `%ProgramFiles%\OpenSSH\ssh.exe`, then `%SystemRoot%\System32\OpenSSH\ssh.exe`

### ConPTY Integration

- Uses `CreatePseudoConsole` Win32 API via P/Invoke (available since Windows 10 1809)
- Each tab runs its own ConPTY instance (independent I/O streams), owned by one `TerminalControl`
- `TerminalControl` feeds the raw ConPTY output bytes into a `VtNetCore` `VirtualTerminalController`,
  which maintains the actual screen buffer (cursor position, colors, alternate-screen mode for
  `vim`/`htop`/`less`), and renders that buffer directly via `DrawingContext`
- Keystrokes are forwarded raw (not line-buffered): printable text via WPF `TextInput`, and
  arrows/Tab/Enter/Backspace/Delete/Home/End/PageUp/PageDown/F1-F12/Ctrl+letter via
  `WinWork.Core.Services.TerminalKeyEncoder`, so tab-completion, shell history, and Ctrl+C all work
  the same as a normal terminal
- Resize events forwarded to ConPTY via `ResizePseudoConsole` whenever the tab's pixel size changes

---

## Windows Explorer Context Menu

### Design

Current-user registry only. No admin required. No COM registration. No installer needed.

### Registry Keys

Written to:

```
HKCU\Software\Classes\Directory\shell\WinWorkTerminal
    (Default)  REG_SZ   "Open in WinWork Terminal"
    Icon       REG_SZ   "<full path to WinWork.UI.exe>,0"

HKCU\Software\Classes\Directory\shell\WinWorkTerminal\command
    (Default)  REG_SZ   "\"<full path to WinWork.UI.exe>\" --open-terminal-picker \"%V\""

HKCU\Software\Classes\Directory\Background\shell\WinWorkTerminal
    (Default)  REG_SZ   "Open in WinWork Terminal"
    Icon       REG_SZ   "<full path to WinWork.UI.exe>,0"

HKCU\Software\Classes\Directory\Background\shell\WinWorkTerminal\command
    (Default)  REG_SZ   "\"<full path to WinWork.UI.exe>\" --open-terminal-picker \"%V\""
```

`Directory\shell` — appears when right-clicking a folder.
`Directory\Background\shell` — appears when right-clicking empty space inside a folder.

### Activation Flow

1. User right-clicks a folder → sees "Open in WinWork Terminal"
2. Windows launches `WinWork.UI.exe --open-terminal-picker "C:\some\folder"`
3. **If WinWork is already running:** the new instance detects an existing instance via named mutex `WinWork.SingleInstance`, sends the folder path over named pipe `WinWork.TerminalPicker`, then exits immediately. The existing instance receives the message and opens the picker window.
4. **If WinWork is not running:** starts normally, detects the `--open-terminal-picker` argument, opens the picker window without showing the main window, then idles in the system tray.

### Terminal Picker Window

Small WinWork-styled dialog:

```
+------------------------------------------------+
| Open in WinWork Terminal                       |
|                                                |
| Folder:  C:\Projects\my-app                   |
|                                                |
| Select a terminal workspace:                   |
| +--------------------------------------------+|
| | ● Dev Environment  (2 SSH, 1 local)        ||
| | ● Local Dev        (1 local)               ||
| | ● Build Pipeline   (3 SSH)                 ||
| +--------------------------------------------+|
|                                                |
| [Cancel]                          [Open]       |
+------------------------------------------------+
```

- Lists all Terminals items from DB sorted by sort order
- Selected folder is pre-filled as startup directory override for **local** profiles in the chosen workspace
- SSH profiles always connect to their configured remote host; the folder has no effect on them
- Double-clicking a workspace opens it immediately

### Context Menu Lifecycle

| Event | Action |
|---|---|
| WinWork first launch (setting on) | Write registry keys |
| User disables setting | Remove registry keys |
| WinWork.UI.exe path changes | Rewrite registry keys on next launch |
| Terminals item deleted | No registry change needed |
| WinWork uninstalled | Remove registry keys |

Setting location: **Settings → Terminal → Show in Windows Explorer context menu** (toggle, default: enabled)

---

## Implementation Phases

### Phase 1 — Model and Persistence

**Files to create:**
- `apps/desktop/WinWork.Models/TerminalsConfig.cs`
  - `TerminalsConfig` class with `Version`, `MaxAutoOpenTabs`, `List<TerminalProfile> Profiles`
  - `TerminalProfile` class with `Id`, `Name`, `Mode` (enum), `Order`, `SshConfig`, `LocalConfig`, `StartupCommand`, `CredentialKey`
  - `SshProfileConfig` class with `Host`, `Port`, `Username`, `AuthType` (enum), `KeyPath`, `CredentialKey`
  - `LocalProfileConfig` class with `Shell` (enum), `StartupDirectory`, `StartupCommand`
  - `ToJson()` and `FromJson()` static helpers following existing WebServiceConfig pattern
  - Version field for future migration support

**Files to modify:**
- `apps/desktop/WinWork.Models/LinkType.cs` — add `Terminals = 16`
- `apps/desktop/WinWork.Models/Class1.cs` — add `public string? TerminalsConfigJson { get; set; }`
- `apps/desktop/WinWork.Data/WinWorkDbContext.cs` — add `entity.Property(e => e.TerminalsConfigJson).HasMaxLength(20000)`
- `apps/desktop/WinWork.Data/DatabaseConfiguration.cs` — add runtime ALTER TABLE migration for `TerminalsConfigJson` column (duplicate column catch pattern)
- `apps/desktop/WinWork.UI/ViewModels/LinkTypeProvider.cs` — add `new LinkTypeItem(LinkType.Terminals, "🖥️ Terminals", "Multi-session tabbed terminal workspace")`
- `apps/web/app/models/link.py` — add `terminals_config_json` column (Text, nullable)
- `apps/web/app/routes/links.py` — include `terminals_config_json` in create and update payloads
- `apps/web/frontend/src/pages/LinksPage.jsx` — add type 16 entry and map `terminals_config_json` field

### Phase 2 — Secure Credentials and Dependency Checks

**Files to create:**
- `apps/desktop/WinWork.Core/Interfaces/ISecretStorage.cs`
  - `Task StoreAsync(string key, string secret)`
  - `Task<string?> RetrieveAsync(string key)`
  - `Task DeleteAsync(string key)`
  - `Task<bool> ExistsAsync(string key)`
- `apps/desktop/WinWork.Core/Interfaces/ITerminalDependencyService.cs`
  - `Task<string?> FindSshExeAsync()` — returns path or null
  - `Task<string?> FindShellAsync(string shell)` — resolves powershell/cmd/pwsh/wsl
  - `Task<List<TerminalDependencyWarning>> CheckProfilesAsync(TerminalsConfig config)`
- `apps/desktop/WinWork.Core/Services/WindowsCredentialManagerStorage.cs`
  - P/Invoke to `CredWriteW`, `CredReadW`, `CredDeleteW`
  - Target prefix: `WinWork:terminal:`
- `apps/desktop/WinWork.Core/Services/TerminalDependencyService.cs`
  - Implements `ITerminalDependencyService`
  - Searches known paths for each tool

**Files to modify:**
- `apps/desktop/WinWork.Core/ServiceCollectionExtensions.cs` (or DI registration point) — register new services
- `apps/desktop/WinWork.UI/ViewModels/LinkDialogViewModel.cs` — inject `ITerminalDependencyService`, call `CheckProfilesAsync()` on `IsTerminalsType` change, set `ValidationMessage` from results

### Phase 3 — Link Dialog Editor

**Files to create:**
- `apps/desktop/WinWork.UI/Views/TerminalsEditorWindow.xaml` and `.xaml.cs`
  - Dynamic profile list (add, remove, reorder)
  - Local/SSH mode dropdown driving field visibility
  - Credential status display and Set/Change buttons
  - Dependency warnings panel (yellow, non-blocking)
  - Save writes `ResultConfig` and sets `DialogResult = true`

**Files to modify:**
- `apps/desktop/WinWork.UI/ViewModels/LinkDialogViewModel.cs`
  - Add `IsTerminalsType` computed property
  - Add `TerminalsConfig? TerminalsConfig` property
  - Add `string TerminalsSummary` property
  - Add `UpdateTerminalsSummary()` method
  - Load config in `SetEditMode()`
  - Save config in `BuildLink()` / save path
  - Clone config (new profile GUIDs, new credential keys) in `Duplicate()`
- `apps/desktop/WinWork.UI/Views/LinkDialog.xaml` — add Terminals panel after WebService section: summary TextBlock + Configure button
- `apps/desktop/WinWork.UI/Views/LinkDialog.xaml.cs` — add `ConfigureTerminals_Click` with try-catch and `MessageBox` on error

### Phase 4 — Embedded Terminal Runtime

**Files to create:**
- `apps/desktop/WinWork.Core/Services/ConPtySessionService.cs`
  - P/Invoke for `CreatePseudoConsole`, `ResizePseudoConsole`, `ClosePseudoConsole`
  - `CreateProcess` with inherited ConPTY handles
  - Exposes `InputStream` (write) and `OutputStream` (read) as `Stream`
  - `Resize(int cols, int rows)` method
  - `Dispose()` terminates process and closes ConPTY
- `apps/desktop/WinWork.Core/Services/SshSessionLauncher.cs`
  - Builds `ProcessStartInfo` for `ssh.exe`
  - Resolves key path and credential from `ISecretStorage`
  - Returns a `ConPtySessionService` instance with SSH process
- `apps/desktop/WinWork.UI/Views/TerminalWorkspaceWindow.xaml` and `.xaml.cs`
  - Tab strip with one tab per profile
  - Each tab hosts a terminal rendering control backed by `ConPtySessionService`
  - Per-tab status indicator and reconnect button
  - Concurrent session startup up to `maxAutoOpenTabs`

**Files to modify:**
- `apps/desktop/WinWork.Core/Services/LinkOpenerService.cs` — add `case LinkType.Terminals:` that opens `TerminalWorkspaceWindow`

### Phase 5 — Explorer Context Menu

**Files to create:**
- `apps/desktop/WinWork.Core/Services/ShellContextMenuService.cs`
  - `RegisterContextMenuAsync()` — writes HKCU registry keys
  - `UnregisterContextMenuAsync()` — removes HKCU registry keys
  - `UpdateIfPathChangedAsync()` — rewrites if exe path differs from stored value
- `apps/desktop/WinWork.UI/Views/TerminalPickerWindow.xaml` and `.xaml.cs`
  - Displays folder path
  - Lists all Terminals items from DB
  - On Open: launches `TerminalWorkspaceWindow` with folder override applied to local profiles

**Files to modify:**
- `apps/desktop/WinWork.UI/App.xaml.cs`
  - Detect `--open-terminal-picker "<folder>"` in startup args
  - If another instance running: send path via named pipe, then exit
  - If first instance: suppress main window, open picker
  - Named pipe server: `WinWork.TerminalPicker` (receive folder path, open picker)
- Settings UI — add toggle for Explorer context menu (calls `Register` / `Unregister`)

### Phase 6 — Hardening and Cleanup

- Delete Credential Manager entries for all profiles when a Terminals item is deleted
- Delete Credential Manager entry when a profile is removed in the editor
- When Terminals item is cloned/duplicated, create new credential keys (do not share secrets with the original)
- Resolve `ssh.exe` from `%ProgramFiles%\OpenSSH\ssh.exe` and `%SystemRoot%\System32\OpenSSH\ssh.exe` as fallback paths
- Rewrite registry keys on startup if WinWork.UI.exe path has changed since last registration
- Remove registry keys in uninstall flow

---

## Dependency Matrix

| Capability | Dependency | Availability |
|---|---|---|
| Local PowerShell 5 | `powershell.exe` | All Windows 10/11 versions |
| Local CMD | `cmd.exe` | All Windows 10/11 versions |
| Local PowerShell 7 | `pwsh.exe` | Optional — detected at runtime |
| Local WSL | `wsl.exe` | Optional — detected at runtime |
| SSH connections | `ssh.exe` (Windows OpenSSH) | Win10 1809+ optional feature |
| Key/password secrets | Windows Credential Manager | All Windows versions |
| Terminal rendering | ConPTY (`CreatePseudoConsole`) | Win10 1809+ |
| Explorer context menu | HKCU registry writes | All Windows versions, no admin |

**Minimum supported OS: Windows 10 version 1809 (October 2018 Update)**

---

## Files to Create

| File | Purpose |
|---|---|
| `apps/desktop/WinWork.Models/TerminalsConfig.cs` | Config model classes and JSON serialization |
| `apps/desktop/WinWork.Core/Interfaces/ISecretStorage.cs` | Secret storage interface |
| `apps/desktop/WinWork.Core/Interfaces/ITerminalDependencyService.cs` | Dependency check interface |
| `apps/desktop/WinWork.Core/Services/WindowsCredentialManagerStorage.cs` | Windows Credential Manager P/Invoke implementation |
| `apps/desktop/WinWork.Core/Services/TerminalDependencyService.cs` | Dependency check implementation |
| `apps/desktop/WinWork.Core/Services/ConPtySessionService.cs` | ConPTY process host |
| `apps/desktop/WinWork.Core/Services/SshSessionLauncher.cs` | SSH process argument builder |
| `apps/desktop/WinWork.Core/Services/ShellContextMenuService.cs` | Registry write and cleanup |
| `apps/desktop/WinWork.UI/Views/TerminalsEditorWindow.xaml` | Multi-profile config editor (XAML) |
| `apps/desktop/WinWork.UI/Views/TerminalsEditorWindow.xaml.cs` | Editor code-behind |
| `apps/desktop/WinWork.UI/Views/TerminalWorkspaceWindow.xaml` | In-app tabbed terminal host (XAML) |
| `apps/desktop/WinWork.UI/Views/TerminalWorkspaceWindow.xaml.cs` | Workspace window code-behind |
| `apps/desktop/WinWork.UI/Views/TerminalPickerWindow.xaml` | Explorer picker dialog (XAML) |
| `apps/desktop/WinWork.UI/Views/TerminalPickerWindow.xaml.cs` | Picker code-behind |

---

## Files to Modify

| File | Change |
|---|---|
| `apps/desktop/WinWork.Models/LinkType.cs` | Add `Terminals = 16` |
| `apps/desktop/WinWork.Models/Class1.cs` | Add `TerminalsConfigJson` property |
| `apps/desktop/WinWork.Data/WinWorkDbContext.cs` | Add EF property mapping (max 20000 chars) |
| `apps/desktop/WinWork.Data/DatabaseConfiguration.cs` | Add runtime ALTER TABLE migration |
| `apps/desktop/WinWork.UI/ViewModels/LinkTypeProvider.cs` | Register Terminals display metadata |
| `apps/desktop/WinWork.UI/ViewModels/LinkDialogViewModel.cs` | Properties, configure command, save/load/clone, dependency warnings |
| `apps/desktop/WinWork.UI/Views/LinkDialog.xaml` | Add Terminals panel with summary and Configure button |
| `apps/desktop/WinWork.UI/Views/LinkDialog.xaml.cs` | Add `ConfigureTerminals_Click` handler |
| `apps/desktop/WinWork.Core/Services/LinkOpenerService.cs` | Add `case LinkType.Terminals` open path |
| `apps/desktop/WinWork.UI/App.xaml.cs` | Handle `--open-terminal-picker`, named pipe activation |
| `apps/web/app/models/link.py` | Add `terminals_config_json` column |
| `apps/web/app/routes/links.py` | Include in create/update payload |
| `apps/web/frontend/src/pages/LinksPage.jsx` | Add type 16 and field mapping |

---

## Verification Checklist

- [ ] Create a Terminals item with 1 local and 2 SSH profiles; open and verify 3 tabs launch
- [ ] SSH profile with OpenSSH key authenticates without passphrase prompt (passphrase from Credential Manager)
- [ ] SSH profile with password authenticates without password prompt (from Credential Manager)
- [ ] Missing ssh.exe shows yellow warning on save but save succeeds
- [ ] Missing credential shows yellow warning on save but save succeeds
- [ ] Credential missing at runtime shows per-tab prompt; save-back to Credential Manager works
- [ ] Right-click a folder in Explorer: "Open in WinWork Terminal" appears
- [ ] Picker lists all Terminals items; selecting one opens workspace with folder pre-filled for local tabs
- [ ] SSH tabs in workspace ignore the picker folder (use configured host)
- [ ] Settings toggle enables and disables the Explorer menu entry (registry written/removed)
- [ ] Deleting a Terminals item removes its Credential Manager entries
- [ ] Cloning a Terminals item creates new credential keys (does not share secrets with original)
- [ ] Existing Terminal type 8 items open and behave identically as before
- [ ] TerminalsConfig JSON round-trip is stable (no data loss on save and reload)
- [ ] Full build and publish succeeds with 0 errors

---

## Future Upgrade Path

| Feature | Notes |
|---|---|
| Option B Explorer menu | COM shell extension with live dynamic submenu on hover |
| SFTP file browser tab | Tab type alongside terminal for remote file management |
| SSH.NET integration | MIT-licensed; adds programmatic SSH: port forwarding, file ops, agent forwarding |
| Session recording and replay | Buffer ConPTY I/O stream per session |
| Job completion notifications | Watch stdout patterns and fire WinWork notifications |
| Workspace profiles | Group terminal workspaces, web links, and app launchers into one launch action |
| Split panes | Multiple ConPTY instances within one tab |
| Command history search | Cross-tab searchable history backed by captured ConPTY output |
