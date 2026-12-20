# WinWork Sync — User Guide

## Local network sync (desktop peers)

LAN sync connects a WorkOps client to another WorkOps desktop host on a trusted
local network. It uses a host API key and a verified certificate fingerprint,
**not** the Flask server username/password. Pairing selects **Local + Sync
(Hybrid)**; restart the client before using sync. No Flask deployment is needed
for this path. The host must use **Local Only**; a device already paired to an
upstream peer/server cannot also host.

### 1. Share the host

1. On the device holding the local data, use **Local Only (Offline)** mode
   (restart after a mode change), then open **Settings → Data & Storage →
   Remote API** and find **Local Network Sync**. This page is available in
   editions that include Remote API & Sync.
2. Choose an **Instance name** and **LAN port** (default **47820**).
3. Check **Share on local network**. Read and accept the private-network warning.
   The checkbox applies immediately; use **Apply sharing settings** after editing
   the port/name. **Refresh status** shows whether sharing is enabled, actually
   running, or has an error. Enabled does not by itself mean running.
4. If Windows Firewall asks, allow WorkOps on a **trusted private network only**.
   On macOS, allow WorkOps under **System Settings → Privacy & Security → Local
   Network**. Both devices need to be reachable on the same LAN; guest Wi-Fi or
   access-point isolation can prevent discovery.
5. Select **Generate / regenerate API key**, confirm replacement, and securely
   save the displayed key. Use **Copy new API key** to transfer it privately.
   Also use **Copy fingerprint** for the host certificate fingerprint.

**The host stores only the API-key hash.** The plaintext is shown only immediately
after generation/regeneration and disappears when you leave the page or close
Settings. You cannot reveal an old key. If it is lost, regenerate it and pair
clients again. Regeneration invalidates the old key. Do not put keys in chat,
screenshots, logs or bug reports; clear the clipboard after transferring one.

Keep the host running while clients sync. Unchecking **Share on local network**
stops sharing; it does not delete your local data. Do not forward the port on
your router or expose it to the internet.

### 2. Find, verify and pair a client

1. On the other device, open the same settings page and find **Find WorkOps on my
   network**.
2. Set **Discovery port** to the host's LAN port and click **Find WorkOps on my
   network**. **Cancel** stops an active search; navigating away also cancels it.
3. Select the intended result. Results show the instance name, platform/version,
   address and instance ID. Paste its API key into **Selected host's API key**.
4. Click **Test & pair selected host**. Compare the **entire fingerprint** in the
   confirmation with the fingerprint shown directly in the host's Settings
   (or obtained from the host over another trusted channel). Choose **No** if it
   differs or cannot be verified.
5. On success, credentials are saved through the operating-system secret store
   and the client is set to **Local + Sync**. **Restart WorkOps**. Use the existing
   **Sync Now** and **Sync & Conflicts** controls for subsequent sync operations.

Discovery's hello information is unauthenticated: matching names, addresses or
advertised fingerprints alone do not establish identity. The confirmation is a
trust-on-first-use step, and pairing checks the actual TLS certificate against
the confirmed fingerprint before saving the connection. Do not bypass a mismatch.
A changed saved certificate is refused even if the host IP changes. Verify it
on the host; do not bypass the pin warning. This version requires an explicitly
separate/backed-up database configuration for a different host/certificate
rather than silently resetting an existing database's sync identity.

Pairing tests the connection; it is not a report that every item has synced.
The legacy Flask **Upload All Local Data** / **Download All Remote Data** actions
are not the LAN initial-sync flow. Do not save a Flask connection over a peer
pairing unless you intend to switch back to the Flask server.

### LAN data and conflicts

LAN connections use **encrypted HTTPS only**, with no HTTP fallback. The peer
sync scope is the existing 16 entity types: links, tags, apps, app steps, app
triggers, app versions, app execution logs, app setting/app settings records,
notifications, hot navs, hot nav roots, component types, component instances,
instance versions and step connections. Machine-local `PeerSync.*` settings are
excluded.

Use **Sync & Conflicts** after restarting into Local + Sync. LAN conflicts
support **Keep Server**, **Keep Client**, and **Merge**; **Save As Copy** is not
supported. If the host deleted an item, **Keep Client** cannot resurrect it:
make a local copy first if you need its contents, then accept the deletion.
A database already synced to another source of truth cannot simply reuse those
integer ID mappings for a LAN host; use a separate/backed-up local database.
Keep a backup before the first sync and review the sync result; pairing success
alone does not establish data convergence.

### LAN troubleshooting

| Problem | Check |
|---|---|
| No hosts found | Host sharing is running; discovery port matches the host; both devices are reachable; private-network firewall access / macOS Local Network permission is allowed; guest-network isolation is off. |
| Enabled but not running | Read the lifecycle status/error, check for a port already in use, then apply sharing settings or refresh status. |
| Pairing fails | Verify the full host fingerprint and API key. A regenerated key requires pairing again. Never include the key in a support report. |
| Mode change has not taken effect | Restart WorkOps after pairing. |
| Host is offline or sharing is disabled | Work locally, then retry sync when the host is reachable. |

Disable sharing on a device before pairing it as a client.

The sections below describe the **existing Flask/JWT server workflow**. They
must not be read as a claim that every legacy migration/conflict action has been
verified against a LAN peer.

---


## Overview

WinWork supports three storage modes that let you choose how and where your data lives. Whether you want a fully offline experience, a cloud-only setup, or a hybrid that works offline and syncs when connected — WinWork has you covered.

---

## Storage Modes

### Local Only (Offline)
- All data is stored in a local SQLite database on your machine.
- No internet connection required — ever.
- Best for single-device, privacy-first use.
- This is the **default mode** when you first install WinWork.

### Remote Only (API Server)
- All data reads and writes go directly to the remote WinWork API server.
- Nothing is stored locally — your device acts as a thin client.
- Requires a constant internet connection to work.
- Best when you have reliable connectivity and want centralized data management.

### Local + Sync (Hybrid)
- Data is saved to your local SQLite database **first**, then synced bidirectionally with the remote server.
- You can work **offline** — changes are queued and pushed when you reconnect.
- Remote changes from other devices are pulled down and merged.
- Conflicts are detected automatically and you're prompted to resolve them.
- Best for multi-device usage with offline capability.

---

## Setting Up Sync

### Step 1: Configure the Remote Server

1. Open **Settings** (gear icon or menu).
2. Scroll to **Remote API Settings**.
3. Enter your **Server URL** (e.g., `http://your-server:5000`).
4. Enter your **Username** and **Password** (provided by your admin).
5. Click **Test Connection** to verify.

### Step 2: Choose Your Storage Mode

1. In the same settings section, find **Storage Mode**.
2. Select one of:
   - **Local Only (Offline)** — no sync, everything local.
   - **Remote Only (API Server)** — everything on the server.
   - **Local + Sync (Hybrid)** — local-first with bidirectional sync.
3. **Restart the application** for the mode change to take effect.

### Step 3: Initial Data Migration

If you're switching from Local Only to a synced mode and want to keep your existing data:

- Use **Upload All Local Data** to push your current SQLite data to the remote server.
- Or use **Download All Server Data** to overwrite your local database with what's on the server.

---

## How Sync Works (Hybrid Mode)

When you're in **Local + Sync** mode, here's what happens:

### Saving Data
1. You create or edit an item (link, tag, app, etc.).
2. The change is saved to **local SQLite immediately** — it's safe even if you're offline.
3. The item is marked as **Pending Push** in the sync tracker.

### Pushing Changes
1. WinWork acquires a **server lock** to prevent conflicts with other clients.
2. All pending local changes are bundled and sent to the server.
3. The server processes each change and reports back: applied, conflict, or error.
4. Successfully pushed items are marked **Synced**.
5. The server lock is released.

### Pulling Changes
1. WinWork asks the server for any changes since the last sync.
2. New or updated items from other devices are downloaded.
3. If a pulled item conflicts with a local unsaved change, it's flagged as a **Conflict**.
4. Non-conflicting changes are applied and marked **Synced**.

### Auto-Sync
- When enabled, WinWork automatically syncs at a configurable interval (default: every 5 minutes).
- You can set the interval in Settings (minimum 30 seconds).
- Auto-sync runs in the background — it won't interrupt your work.

---

## Conflict Resolution

Conflicts happen when both you and another user (or device) modify the same item between syncs.

### When a Conflict Is Detected
- The item is flagged as **Conflicted** in the sync tracker.
- You'll be notified that conflicts need your attention.

### Resolving Conflicts
You have three options for each conflict:

| Resolution | What Happens |
|---|---|
| **Keep Server** | Discard your local change and accept the server's version. |
| **Keep Client** | Keep your local version and push it to the server, overwriting the server's version. |
| **Merge** | Combine both changes into a merged version (when applicable). |

After resolving, the item returns to **Synced** status and the next sync will finalize the change.

---

## Sync Status

Each tracked entity has one of these statuses:

| Status | Meaning |
|---|---|
| **Synced** | Local and server are in agreement. |
| **Pending Push** | Local changes exist that haven't been sent to the server yet. |
| **New Local** | A newly created item that has never been pushed. |
| **Pulled from Server** | Recently downloaded from server, not yet locally modified. |
| **Conflicted** | Server and local versions differ — needs resolution. |

---

## Server Locking

To prevent two devices from overwriting each other's changes simultaneously:

- When a client pushes changes, it acquires an **exclusive lock** on the server.
- Other clients that try to push while the lock is held will be told to **retry later**.
- Locks automatically **expire after 60 seconds** — so a crashed client won't block everyone forever.
- The client sends periodic **heartbeats** to keep the lock alive during long syncs.

This means you don't have to think about it — WinWork handles locking transparently, and if you see a "locked by another client" message, just wait a moment and try again.

---

## What Gets Synced

All core data entities participate in sync:

- Links, Tags
- Apps, App Steps, App Triggers, App Versions
- App Execution Logs, App Settings
- Notifications
- Hot Navs, Hot Nav Roots
- Component Types, Component Instances, Instance Versions
- Step Connections

---

## Tips & Best Practices

1. **First-time multi-device setup**: Set up on your primary device first, upload all data, then configure other devices in Hybrid mode and download.
2. **Before switching modes**: Make sure any pending pushes are complete. Check the sync status to ensure everything is synced.
3. **Offline work**: In Hybrid mode, you can work freely without internet. Changes queue up and sync automatically when connectivity returns.
4. **Regular syncing**: Enable auto-sync or manually sync frequently to minimize the chance of conflicts.
5. **Conflict prevention**: If multiple people edit the same items often, coordinate or sync more frequently to reduce overlap.

---

## Troubleshooting

| Problem | Solution |
|---|---|
| "Sync is locked by another client" | Another device is currently syncing. Wait 30-60 seconds and retry. Locks auto-expire. |
| Changes not appearing on other devices | Check that both devices are in Hybrid or Remote mode. Try a manual sync. |
| Persistent conflicts | Review conflict details, choose a resolution. If unsure, **Keep Server** is the safe default. |
| Connection failed | Verify the server URL in Settings. Check that the server is running and reachable. Test the connection. |
| Mode change didn't take effect | You must **restart** WinWork after changing the storage mode. |
