# Set up remote server sync (Windows only)

A remote server keeps WorkOps the same on Windows PCs that aren't on the same network. You need a WorkOps server that you or someone else runs.

**Do I need a key?** No. You sign in with a username and password for the server. The API key is only for LAN sync.

**Is it on the Mac?** No, the Mac app has LAN sync only. A Mac can still use the server's web app in a browser if you run it.

## Which one should I use?

- **LAN sync:** your devices share a home or office network, or one of them is a Mac. There is nothing to host.
- **Remote server:** your PCs are in different places, or you want the web app. You have to host a server.

## What you need first

- **A running server.** The setup is in `apps/web/README.md` in the WorkOps repository. It runs with Docker and listens on port 5000.
- **Its address**, such as `http://192.168.1.50:5000`. Leave out `/api`. To check it, open the address with `/api/health` at the end in a browser. It should say **healthy**.
- **A username and password.** The server creates one admin account from `ADMIN_USERNAME` and `ADMIN_PASSWORD` in its `.env` file, and an admin can add more users. Use the same account on all your PCs.
- **WorkOps Pro** on Windows.
- **A backup** of each PC's library.

Use a plain `http` address only on a network that you trust, because the password isn't encrypted on the way. Over the internet, put the server behind HTTPS with a trusted certificate, or reach it through a VPN.

## On each Windows PC

1. Open **Settings → Data & Storage → Sync Setup** and go to **Remote server sync**.
2. Enter **API Server URL**, **Username** and **Password**.
3. Press **Test Connection**. It should say **Authentication successful**.
4. Press **Save Connection**.
5. Set **Active storage mode** to **Local + Sync (Hybrid)**.
6. Tick **Enable automatic sync**. Without it, the PC syncs only when WorkOps starts and when you press **Sync Now**.
7. Choose **Exit WorkOps** on its tray icon, then open it again. The first sync starts by itself a few seconds later.

## The first sync

- **On the PC that has your data:** after the restart, press **Upload All Local Data** once. It replaces everything in your account on the server, so never press it on a second PC.
- **On every other PC:** press **Sync Now**. Start with a PC that has no items of its own yet, because items on both sides can show up as conflicts.

## Storage modes

- **Local Only (Offline):** everything stays on this PC. This is the default, and the mode that a PC needs to share over LAN.
- **Local + Sync (Hybrid):** saves on this PC first, then syncs. It works offline. Use this one for sync.
- **Remote Only (API Server):** keeps everything on the server and needs a connection all the time. If the server can't be reached when WorkOps starts, WorkOps goes back to Local Only and tells you.

A mode change takes effect after a restart.

## If it doesn't work

- **Connection failed:** the address is wrong, the server is stopped or a firewall blocks port 5000. Try the `/api/health` address in a browser on the same PC.
- **Auth failed:** the server was found, but the username or password is wrong.
- **Sync service not available:** the storage mode is still Local Only, or WorkOps wasn't restarted after the change.
- **Sync locked by another device:** another PC is syncing. Wait a minute and try again.
- **Certificate errors with HTTPS:** the server needs a certificate that Windows trusts. A self-signed one is refused.
- **Conflicts:** choose which version to keep under **Sync & Conflicts**.

## Good to know

- **Sync interval (seconds)** isn't saved in this version. Automatic sync runs every 5 minutes.
- **Download All Remote Data** doesn't add anything to this PC in this version. Use **Sync Now**.
- The password is kept unencrypted in a settings file in your Windows profile, so use one that you don't use anywhere else.
- Don't press **Save Connection** on a PC that is paired over LAN, because it replaces the pairing.

## Related

- [Set up LAN sync](winwork:topic/sync-lan)
- [Settings](winwork:topic/settings)
