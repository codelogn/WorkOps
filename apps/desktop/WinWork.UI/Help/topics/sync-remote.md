# Set up a remote server (Remote API, Windows only)

A remote server keeps a copy of your WorkOps items on a server that you or someone else runs, for Windows PCs that aren't on the same network.

**Do I need a key?** No. You sign in with a username and password for the server.

**Is it on the Mac?** No, the Mac app has LAN sync only.

## Read this first

- **Change your items on one PC only.** With Local + Sync in this version, that PC's changes reach the others. Items that you add or change on a second PC can stay there or be replaced, without a message.
- **To change items on several devices,** use [LAN sync](winwork:topic/sync-lan) if they share a network. Otherwise choose **Remote Only (API Server)** on every PC, so that there is only one copy, on the server.
- **A device uses one or the other.** If this PC is paired through LAN sync, press **Unpair** there first.

## What you need

- **A running server.** The setup is in `apps/web/README.md` in the WorkOps repository. It runs with Docker and listens on port 5000.
- **Its address**, such as `http://192.168.1.50:5000`. Leave out `/api`. To check it, open the address with `/api/health` at the end in a browser. The status should be ok.
- **A username and password.** The server creates one admin account from `ADMIN_USERNAME` and `ADMIN_PASSWORD` in its `.env` file, and an admin can add more users. Use the same account on all your PCs.
- **WorkOps Pro.** Basic has no Remote API page.
- **A backup** of each PC's library, from Settings → Backup.

Use a plain `http` address only on a network that you trust, because the password isn't encrypted on the way. Over the internet, put the server behind HTTPS with a trusted certificate, or reach it through a VPN.

## On each PC

1. Open **Settings → Data & Storage → Remote API**.
2. Enter **API Server URL**, **Username** and **Password**.
3. Press **Test Connection**. It should say **Authentication successful**.
4. Press **Save Connection**.
5. Set **Active storage mode** to **Local + Sync (Hybrid)**.
6. Tick **Enable automatic sync** if you want a sync every 5 minutes. Without it, the PC syncs when WorkOps starts and when you press **Sync Now**.
7. Choose **Exit WorkOps** on its tray icon, then open it again. The first sync starts by itself a few seconds later.

## The first sync

- **On the PC that has your data:** press **Upload All Local Data** once, after the restart. It replaces everything in your account on the server, so never press it on a second PC.
- **On every other PC:** press **Sync Now**. Start with a PC that has no items of its own, because its items can be replaced.
- WorkOps may then report conflicts in built-in component types. You can leave them. This version can't clear them, and your own items aren't affected.

## Storage modes

- **Local Only (Offline):** everything stays on this PC. This is the default, and LAN sync needs it.
- **Local + Sync (Hybrid):** saves on this PC first, then syncs. It works offline.
- **Remote Only (API Server):** keeps everything on the server and needs a connection all the time. If the server can't be reached when WorkOps starts, WorkOps goes back to Local Only and tells you. To start with your own items, do the first sync above and then switch.

A mode change takes effect after a restart.

## If it doesn't work

- **Connection failed:** the address is wrong, the server is stopped or a firewall blocks port 5000. Try the `/api/health` address in a browser on the same PC.
- **Auth failed:** the server was found, but the username or password is wrong.
- **This PC isn't set up to sync yet:** the storage mode is still Local Only, or WorkOps wasn't restarted after the change.
- **Sync is locked by another client:** another PC is syncing. Wait a minute and try again.
- **Certificate errors with HTTPS:** the server needs a certificate that Windows trusts. A self-signed one is refused.
- **New items don't show:** press the 🔄 Refresh button above the list, because the list doesn't refresh by itself after a sync.

## Good to know

- **Sync interval (seconds)** isn't saved in this version. Automatic sync runs every 5 minutes.
- **Download All Remote Data** doesn't add anything to this PC in this version. Use **Sync Now**.
- The password is kept unencrypted in a settings file in your Windows profile, so use one that you don't use anywhere else.

## Related

- [Set up LAN sync](winwork:topic/sync-lan)
- [Settings](winwork:topic/settings)
