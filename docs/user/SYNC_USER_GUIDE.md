# WorkOps sync manual

How to keep WorkOps the same on several computers. The same steps are in the apps: on Windows under **Settings → Data & Storage → Sync Setup**, on a Mac under **Settings → LAN sync → How to set up LAN sync**.

## Which sync should I use?

| | LAN sync | Remote server sync |
|---|---|---|
| Works on | Windows and Mac | Windows only |
| Use it when | Your devices share a home or office network | Your PCs are in different places, or you want the web app |
| Server needed | No | Yes, you host it |
| You sign in with | An **API key** that the sharing device creates | A **username and password** on the server |
| Internet needed | No | Only if the server is outside your network |
| Data is copied | Between your devices, encrypted | Through the server, encrypted only if you set up HTTPS |

Both need WorkOps Pro on Windows. Use one of them, not both, for the same library.

- [LAN sync](#lan-sync)
- [Remote server sync](#remote-server-sync)
- [Every field and button](#every-field-and-button)
- [Conflicts](#conflicts)
- [What syncs](#what-syncs)
- [Known limits](#known-limits)

---

## LAN sync

One device shares and holds the main copy. Every other device pairs with it, using the API key that the sharing device created. Devices don't sync with each other directly.

**Do I need a key?** Yes, one. WorkOps creates it on the device that shares, and you paste it once on each other device. There is no username or password.

### Before you start

- **Pick one device to share.** It holds the main copy, and every other device pairs with it. Choose one that is on most of the day. Windows or Mac both work.
- **Use one network.** Both devices must be on the same home or office network. Guest Wi-Fi often keeps devices apart, and Tailscale addresses (100.x) aren't accepted.
- **Back up both libraries.** The first sync combines them, so an item that you added on both devices shows up twice.
- **Windows needs WorkOps Pro.** The Free edition has no Sync Setup page.

### On the device that shares: Windows

1. Open **Settings → Data & Storage → Sync Setup**. If **Share on local network** is greyed out, set **Active storage mode** to **Local Only (Offline)** and restart WorkOps.
2. Tick **Share on local network** and confirm. The status changes to **Running** and shows this PC's address, such as `192.168.1.20:47820`.
3. Press **Allow WorkOps through Windows Firewall (Private networks)** and approve the Windows prompt. In Windows Settings → Network & internet, your network must be set to **Private**.
4. Press **Generate / regenerate API key**, then **Copy new API key**. Save it in a password manager. WorkOps can't show it again after you leave the page.
5. Leave this page open, because you'll compare the fingerprint on it in a moment.

### On the device that shares: Mac

1. Open **Settings → LAN sync** and tick **Share on local network**. If macOS asks about the local network or incoming connections, choose **Allow**.
2. The API key appears for 60 seconds. Press **Copy key** and save it in a password manager. If you miss it, press **Regenerate API key** for a new one.
3. Leave this page open. It shows this Mac's address and fingerprint, which you need on the other device.

### On each other device: Windows

1. Open **Settings → Data & Storage → Sync Setup** and leave **Share on local network** off.
2. Press **Find WorkOps on my network** and select the sharing device. If it isn't listed, type its address and press **Check address**.
3. Compare the fingerprint with the one shown on the sharing device. They must match exactly.
4. Paste the key into **Selected host's API key** and press **Test & pair selected host**.
5. Tick **Enable automatic sync** further down the page. Without it, this PC syncs only when WorkOps starts and when you press **Sync Now**.
6. Choose **Exit WorkOps** on its tray icon, then open it again. The first sync starts by itself a few seconds later.

### On each other device: Mac

1. Open **Settings → LAN sync** and leave **Share on local network** off.
2. Press **Find devices** and select the sharing device. If it isn't listed, type its address and press **Check address**. If macOS asks about the local network, choose **Allow**.
3. Compare the fingerprint with the one shown on the sharing device. They must match exactly.
4. Paste the key and press **Pair with key**. No restart is needed, and the Mac then syncs every 30 seconds while WorkOps is open.

### How to tell that it works

- **Windows:** **Sync Now** says **Sync complete** with how many items went each way.
- **Mac:** the page says **Up to date** and shows the last sync time. The menu bar light is green.
- **Quick test:** add a link on one device, sync, and look for it on the other. On Windows, press the 🔄 Refresh button above the list, because the list doesn't refresh by itself. A Mac that shares can take 30 seconds to show it.

### If it doesn't work

- **The other device isn't found:** check that sharing says **Running** (Windows) or **on** (Mac). On a Windows PC, do the firewall step again and make sure that the network is Private. On a Mac, allow WorkOps in System Settings → Privacy & Security → Local Network. Then try **Check address**, which says what is blocking it.
- **Test & pair is greyed out:** the line under the button says what is missing. The usual cause is that this PC is sharing too. Only one device shares.
- **The key isn't accepted:** copy it again without spaces. If it's lost, create a new one on the sharing device and pair every other device again.
- **It worked, then stopped:** the sharing device may be asleep or have a new address. Find it again and pair with the same key. Reserving its address in your router prevents this.
- **A Mac that shares was switched off and on again:** turning **Share on local network** off and on creates a new key on a Mac. Quitting WorkOps doesn't.
- **Conflicts:** the same item changed on both devices. Choose which version to keep under **Sync & Conflicts** on Windows or **Review conflicts** on a Mac.
- **Still stuck:** turn on **Troubleshooting mode** on both devices, try again and press **Copy log**. Keys and passwords are left out.

### Good to know about LAN sync

- Items, tags, notes, to-dos, Hot Navs and most settings sync both ways, and so do deletions. Files behind your links aren't copied.
- Saved server passwords don't sync. A paired Mac can copy them once if you tick **Let paired devices copy saved server passwords** on the sharing device. Windows can't copy them yet.
- You can keep working away from home. Changes wait until both devices are on the same network again.
- To stop, press **Unpair** on a Mac, or set the storage mode to **Local Only (Offline)** on Windows and restart. Your items stay.
- A library stays tied to the first device it paired with, or to its remote server. It can't be paired with a different one later.

---

## Remote server sync

A remote server keeps WorkOps the same on Windows PCs that aren't on the same network. The Mac app doesn't have it.

**Do I need a key?** No. You sign in with a username and password for the server. The API key is only for LAN sync.

### What you need first

- **A running server.** The setup is in `apps/web/README.md` in the WorkOps repository. It runs with Docker and listens on port 5000.
- **Its address**, such as `http://192.168.1.50:5000`. Leave out `/api`. To check it, open the address with `/api/health` at the end in a browser. It should say **healthy**.
- **A username and password.** The server creates one admin account from `ADMIN_USERNAME` and `ADMIN_PASSWORD` in its `.env` file, and an admin can add more users. Use the same account on all your PCs.
- **WorkOps Pro** on Windows.
- **A backup** of each PC's library.

Use a plain `http` address only on a network that you trust, because the password isn't encrypted on the way. Over the internet, put the server behind HTTPS with a trusted certificate, or reach it through a VPN.

Use a plain `http` address only on a network that you trust, because the password isn't encrypted on the way. Over the internet, put the server behind HTTPS with a trusted certificate, or reach it through a VPN. Server setup is described in [apps/web/README.md](../../apps/web/README.md).

### On each Windows PC

1. Open **Settings → Data & Storage → Sync Setup** and go to **Remote server sync**.
2. Enter **API Server URL**, **Username** and **Password**.
3. Press **Test Connection**. It should say **Authentication successful**.
4. Press **Save Connection**.
5. Set **Active storage mode** to **Local + Sync (Hybrid)**.
6. Tick **Enable automatic sync**. Without it, the PC syncs only when WorkOps starts and when you press **Sync Now**.
7. Choose **Exit WorkOps** on its tray icon, then open it again. The first sync starts by itself a few seconds later.

### The first sync

- **On the PC that has your data:** after the restart, press **Upload All Local Data** once. It replaces everything in your account on the server, so never press it on a second PC.
- **On every other PC:** press **Sync Now**. Start with a PC that has no items of its own yet, because items on both sides can show up as conflicts.

### Storage modes

- **Local Only (Offline):** everything stays on this PC. This is the default, and the mode that a PC needs to share over LAN.
- **Local + Sync (Hybrid):** saves on this PC first, then syncs. It works offline. Use this one for sync.
- **Remote Only (API Server):** keeps everything on the server and needs a connection all the time. If the server can't be reached when WorkOps starts, WorkOps goes back to Local Only and tells you.

A mode change takes effect after a restart.

### If it doesn't work

- **Connection failed:** the address is wrong, the server is stopped or a firewall blocks port 5000. Try the `/api/health` address in a browser on the same PC.
- **Auth failed:** the server was found, but the username or password is wrong.
- **Sync service not available:** the storage mode is still Local Only, or WorkOps wasn't restarted after the change.
- **Sync locked by another device:** another PC is syncing. Wait a minute and try again.
- **Certificate errors with HTTPS:** the server needs a certificate that Windows trusts. A self-signed one is refused.
- **Conflicts:** choose which version to keep under **Sync & Conflicts**.

### Good to know about the remote server

- **Sync interval (seconds)** isn't saved in this version. Automatic sync runs every 5 minutes.
- **Download All Remote Data** doesn't add anything to this PC in this version. Use **Sync Now**.
- The password is kept unencrypted in a settings file in your Windows profile, so use one that you don't use anywhere else.
- Don't press **Save Connection** on a PC that is paired over LAN, because it replaces the pairing.

---

## Every field and button

### LAN sync

| Name on Windows | Name on a Mac | What it is | Where it comes from |
|---|---|---|---|
| Share on local network | Share on local network | Makes this device the one that the others pair with | You tick it on one device only |
| Instance name | Not shown, the Mac's own name is used | The name that other devices see | Filled in with the computer's name |
| LAN port / Discovery port | Not shown, 47820 | The network port. Both sides must use the same one | 47820 unless you change it |
| This PC's address | This Mac's address | Where to find the sharing device | Shown while sharing. Type it on the other device if it isn't found |
| Generate / regenerate API key | Regenerate API key | Creates a new key and stops the old one | The sharing device creates it. A Mac also creates one when you turn sharing on |
| Selected host's API key | API key from the other device | The key that proves this device may sync | Paste the key that you saved |
| This device's certificate fingerprint | This device fingerprint | Identifies the sharing device | Created by WorkOps |
| Selected host's advertised fingerprint | The code under the device list | What the found device says it is | Compare it with the one on the sharing device |
| Test & pair selected host | Pair with key | Tests the key and saves the connection | |
| Allow WorkOps through Windows Firewall | Not needed | Lets other devices reach this PC on Private networks | One Windows administrator prompt |

There is no certificate to buy, install or copy. WorkOps creates one for LAN sync, and pairing remembers its fingerprint. If a paired device later shows a different fingerprint, WorkOps refuses to connect.

### Remote server sync (Windows)

| Name | What it is | Where it comes from |
|---|---|---|
| API Server URL | The server's address and port, without `/api` | Whoever runs the server, such as `http://192.168.1.50:5000` |
| Username and Password | Your account on the server | `ADMIN_USERNAME` and `ADMIN_PASSWORD` in the server's `.env` file, or a user that an admin added |
| Test Connection | Checks the address and the sign-in | |
| Save Connection | Stores the address and sign-in on this PC | Needed before the restart |
| Active storage mode | Where your data is kept | Choose **Local + Sync (Hybrid)**, then restart |

---

## Conflicts

A conflict means that the same item changed on two devices before they synced. WorkOps keeps both versions until you choose.

| Choice | Windows | Mac | What happens |
|---|---|---|---|
| The sharing device's or server's version | Accept Server, or **Accept All Server** for all of them | Accept host | Your local change is replaced |
| This device's version | Accept Local | Keep local | Your version is sent with the next sync |
| Both as separate items | Save Server as Copy, remote server only | Not available | You end up with both versions |

If the sharing device deleted an item that you changed, you can't bring it back with your version. Copy what you need first, then accept the deletion.

---

## What syncs

Links, folders, tags, notes, sticky notes, to-dos, servers, terminals, whiteboards, spreadsheets, Hot Navs, notifications, workflow apps and most settings. Deletions sync too.

What doesn't: files behind your links, saved server passwords, and each device's own LAN sync settings and keys. A paired Mac can copy server passwords once. See [Mac menu bar, search, passwords and sharing](../mac-menu-bar-and-sharing.md).

---

## Known limits

These are how the current version behaves:

- **Sync interval (seconds)** on Windows isn't saved. Automatic sync runs every 5 minutes, and a paired Mac syncs every 30 seconds.
- **Download All Remote Data** on Windows doesn't add anything to the PC. Use **Sync Now**.
- The main list on Windows doesn't refresh by itself after a sync. Press the 🔄 Refresh button above it.
- Turning **Share on local network** off and on creates a new key on a Mac, so paired devices must pair again. On Windows, the key stays.
- Windows has no **Unpair** button. Set the storage mode to **Local Only (Offline)** and restart to stop syncing.
- The remote server password is stored unencrypted in `%LOCALAPPDATA%\WinWork\storage-config.json`. LAN keys are kept in Windows Credential Manager or the Mac Keychain.

Developers: see [LAN transport and security](../lan-peer-transport.md) and [Sync technical notes](../dev/SYNC_TECHNICAL.md).
