# Mac: menu bar, login item, global search, saved passwords, sharing and sticky notes

For installation and platform limits see the [Mac README](../apps/mac/README.md).

## Start at login and the menu bar

Settings → General → **Start WorkOps when you log in** writes a per-user LaunchAgent
(`~/Library/LaunchAgents/com.codelogn.workops.login.plist`). At login it opens WorkOps with
`--background`: no main window, just the menu bar icon, so shortcuts and a shared library stay available.
macOS 13+ lists it under System Settings → General → Login Items, where you can also switch
it off. The setting is that file, so it stays on this Mac and never syncs. If the menu bar
icon is turned off, a background start still shows the main window. It also does when WorkOps
can't start properly, so the window can say why.

It is off until you turn it on. Turn it on from the copy in Applications: a copy running from the
disk image is gone after a restart, so WorkOps refuses there. If you move WorkOps later, open it
once from its new place and the login item follows it.

The top of the menu bar menu shows LAN sync at a glance:

| Light | Meaning |
|---|---|
| 🟢 | The last sync went well, or this Mac is the sharing device |
| 🟡 | Waiting for the first sync, or conflicts to review |
| 🔴 | The last sync failed |
| ⚪ | LAN sync is off |

The line also says when this Mac last synced ("just now", "3 hours ago", "2 days ago").
**Sync now** appears under it while paired. The icon's tooltip repeats the status.

## Global search

Settings → Shortcuts → **Search WorkOps** (default **Cmd+Shift+Space**) opens a search box over
any app. Type, use Up/Down, press Return to open, Esc or click elsewhere to close. Name
matches rank first, then URL, tags and note text; ties go to what you opened most recently.
With an empty box it lists recently opened items. Windows uses Ctrl+Shift+W, but Cmd+Shift+W
closes windows in most Mac apps, so the Mac has its own key. Like Quick Notes, it uses Carbon
hotkeys and needs no Accessibility permission. The menu bar's **Search WorkOps** opens it too.

## Server passwords and the Keychain

Passwords saved on Server items (and SSH profiles in Terminal Workspaces) live in the Mac
Keychain under the service name `WorkOps`.

- **SSH**: the `.command` script sets `SSH_ASKPASS` to a small helper
  (`~/Library/Caches/WorkOps/Launch/workops-askpass`, `SSH_ASKPASS_REQUIRE=force`). ssh asks it
  for the password; the helper reads the Keychain item with `/usr/bin/security`, so the
  password never appears in a command line, script or the terminal. It answers once; a wrong
  saved password, a new host key or any other prompt is asked in the terminal.
- **RDP**: `rdp://` links can't carry a password, so WorkOps puts it on the clipboard for 60
  seconds (cleared only if it is still there) and says so in the status line.

### Copying passwords from Windows (opt-in)

Passwords never sync with your items. To copy them once, on the **sharing device**
(usually the Windows PC) turn on **Let paired devices copy saved server passwords** in its
LAN sync settings, under More options. It is off by default. Then on the Mac, Settings → LAN sync → More options → **Copy server
passwords**.

How it is protected:

- Only over the pinned HTTPS LAN connection, with the pairing API key.
- The payload is additionally sealed with AES-256-GCM under a key derived (HKDF-SHA256) from
  that API key, so a device without the key can't read it.
- The host sends only passwords its own Server and Terminal items reference. The Mac stores
  only keys its own synced items reference, and never the LAN pairing key.

## Saving from other apps

- **Finder**: drop files or folders on the WorkOps Dock icon, or choose Open With → WorkOps.
- **Safari Share menu**: make a shortcut in Shortcuts: *Receive URLs from Share Sheet* →
  *URL Encode* (Shortcut Input) → *Open URLs* `workops://add?url=` + the encoded text. Turn on
  *Show in Share Sheet*. Settings → Share menu has an **Open Shortcuts** button.
- **Bookmarklet**: Settings → Share menu → Copy bookmarklet, then paste it as the address of a
  Favorites bar bookmark. One click saves the page you're on.

Each one opens **Save to WorkOps** with the name, address and folder (it remembers the last
folder). Nothing is saved until you press Save or Return, so a web page that opens a
`workops://` link can't add items by itself. Supported links:
`workops://add?url=…&title=…`, `workops://add?file=/path`, `workops://add?text=…`.

A native Share extension (an `.appex` inside the bundle) would need a separately signed
Swift target, so this version uses the URL scheme and Shortcuts instead.

## Sticky notes

Sticky notes now have the Windows note's own toolbar: rename in place, keep on top (pin),
paper and text colour swatches (the same seven and five as Windows), font (saved under the
Windows font name; Segoe UI shows as Helvetica Neue and Consolas as Menlo) and size, and
checklist items. A checklist item is the same `☐ ` / `☑ ` glyph line as on Windows, so it
toggles on either device. Enter on an item starts the next one; Enter on an empty item ends
the list. Open notes follow changes made elsewhere (the editor or LAN sync) and close when
the note is deleted; text you are still typing is never replaced.

Not yet: bold, italic, underline, strikethrough, highlight and lists. Windows saves those as
a WPF rich-text package, so a note formatted on Windows stays read-only on the Mac to keep
its formatting.

## Transparency

Matches Windows. Ordinary windows show the background colour as saved and fade as a whole
at the chosen opacity, text included (WPF `Window.Opacity`). Widgets (Quick Notes, Weather,
Recent items) keep text solid and fade only their background. Windows are plainly
transparent, not blurred. Sticky notes keep their paper colour, as on Windows.
