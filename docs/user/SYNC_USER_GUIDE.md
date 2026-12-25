# Remote API sync — User Guide

This guide is for **Settings → Remote API**: connecting WorkOps to a remote backend you sign in to.
To sync your own computers on the same network, use [LAN sync](LAN_SYNC.md) instead. It needs no server.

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
