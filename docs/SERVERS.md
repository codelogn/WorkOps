# WinWork Servers — SSH/RDP connections with auto-login

## Overview

**Server** (`LinkType.Server`, value `17`) is a vault item that stores everything needed to
connect to a server: host, OS, username, and either an SSH key/passphrase or password (Linux) or
a password (Windows). Opening a Server connects automatically — no typing a password at a prompt.

- **Linux** (the default OS) opens in WinWork's in-app terminal (see [TERMINALS.md](TERMINALS.md)
  for how that terminal renders/forwards keystrokes) and auto-types the stored password/passphrase
  the first time the SSH prompt for it appears.
- **Windows** opens Remote Desktop (`mstsc.exe`) and signs in automatically using the stored
  password.

A Server item can also be added to a [Terminal Workspace](TERMINALS.md) as a **Saved Server**
tab — see "Combining with Terminal Workspace" below.

---

## Adding a Server

1. Add a new item, choose type **🗄️ Server**.
2. Click **Configure Server...**.
3. Pick the OS — **Linux** (default) or **Windows**. Switching OS resets the port to the usual
   default for that OS (22 / 3389) unless you've already customized it.
4. Fill in Host, Port, Username.
5. **Linux:** choose Auth type:
   - **OpenSSH Key** (default) — browse to an existing private key file (defaults to `~/.ssh`).
     The key file itself is never copied; only the path is stored. If the key has a passphrase,
     click **Set / Change** to store it.
   - **Password** — click **Set / Change** to store the password.
6. **Windows:** click **Set / Change** to store the RDP password.
7. Save.

## Where credentials are stored

- The SSH private key (or RDP — there's no key for RDP) **stays on disk**; WinWork only stores
  the file path.
- The password / SSH key passphrase is stored via `ISecretStorage`
  (`WinWork.Core/Services/WindowsCredentialManagerStorage.cs`), which writes a generic credential
  into **Windows Credential Manager** under a key like `WinWork:server:{linkId}:password` (or
  `:passphrase`). Only that reference key is saved in the `Links.ServerConfigJson` column —
  **the actual secret never touches the SQLite database.**
- Duplicating a Server item clears the copy's credential reference (it doesn't share the original's
  stored secret), the same way duplicating a Terminal Workspace profile does.

## Opening a Server

**Linux** — WinWork builds a one-tab SSH session (same mechanism as a Terminal Workspace SSH tab)
and opens it in the in-app terminal. The terminal watches the decoded output for a
`password:`/`passphrase` prompt during the first ~15 seconds after connecting and types the stored
secret once, then leaves the session to normal interactive use (tab-completion, `vim`/`htop`/`less`,
Ctrl+C, etc. all work — see [TERMINALS.md](TERMINALS.md#conpty-integration)).

**Windows** — WinWork launches RDP with auto-login (`WinWork.Core/Services/RdpLauncher.cs`):
1. If a password is stored, runs `cmdkey /generic:TERMSRV/<host> /user:<username> /pass:<password>`
   to register a temporary Windows credential.
2. Launches `mstsc.exe /v:<host>:<port>` — it signs in immediately, no password prompt.
3. Once the RDP window is closed, runs `cmdkey /delete:TERMSRV/<host>` to remove that temporary
   credential — it isn't left sitting in Windows Credential Manager.

With no password stored, `mstsc.exe` just launches normally and Windows prompts for credentials.

## Combining with Terminal Workspace

A Terminal Workspace tab can be set to **Saved Server** mode instead of typing in its own SSH
details: pick any vault Server item with OS = Linux from the dropdown (Windows servers can't be a
terminal tab — they open RDP standalone instead).

This is a **live reference**, not a copy: at connect time, WinWork looks up the selected Server
item's current host/username/auth/credential and uses that. Editing the Server item later
(changing its host, username, or password) changes what every workspace tab referencing it
connects with on its *next* open — there's nothing to keep in sync manually.

Internally this resolution is `WinWork.Core/Services/ServerProfileResolver.cs`, called once per
tab right before connecting.

## Data model

```json
// Link.ServerConfigJson
{
  "os": "Linux",
  "host": "192.168.1.10",
  "port": 22,
  "username": "admin",
  "authType": "OpenSSHKey",
  "keyPath": "C:\\Users\\user\\.ssh\\id_rsa",
  "credentialKey": "WinWork:server:42:passphrase"
}
```

- `os`: `Linux` (default) or `Windows`.
- `authType` / `keyPath`: Linux only.
- `credentialKey`: an `ISecretStorage` key reference — the password or SSH key passphrase itself
  is never stored here.
