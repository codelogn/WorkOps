# Set up LAN sync (Windows and Mac)

LAN sync keeps WorkOps the same on your Windows PCs and Macs over your own network. It needs no server, account or internet connection.

**Do I need a key?** Yes, one. WorkOps creates it on the device that shares, and you paste it once on each other device. There is no username or password.

## Before you start

- **Pick one device to share.** It holds the main copy, and every other device pairs with it. Choose one that is on most of the day. Windows or Mac both work.
- **Use one network.** Both devices must be on the same home or office network. Guest Wi-Fi often keeps devices apart, and Tailscale addresses (100.x) aren't accepted.
- **Back up both libraries.** The first sync combines them, so an item that you added on both devices shows up twice.
- **Windows needs WorkOps Pro.** The Free edition has no Sync Setup page.

## On the device that shares: Windows

1. Open **Settings → Data & Storage → Sync Setup**. If **Share on local network** is greyed out, set **Active storage mode** to **Local Only (Offline)** and restart WorkOps.
2. Tick **Share on local network** and confirm. The status changes to **Running** and shows this PC's address, such as `192.168.1.20:47820`.
3. Press **Allow WorkOps through Windows Firewall (Private networks)** and approve the Windows prompt. In Windows Settings → Network & internet, your network must be set to **Private**.
4. Press **Generate / regenerate API key**, then **Copy new API key**. Save it in a password manager. WorkOps can't show it again after you leave the page.
5. Leave this page open, because you'll compare the fingerprint on it in a moment.

## On the device that shares: Mac

1. Open **Settings → LAN sync** and tick **Share on local network**. If macOS asks about the local network or incoming connections, choose **Allow**.
2. The API key appears for 60 seconds. Press **Copy key** and save it in a password manager. If you miss it, press **Regenerate API key** for a new one.
3. Leave this page open. It shows this Mac's address and fingerprint, which you need on the other device.

## On each other device: Windows

1. Open **Settings → Data & Storage → Sync Setup** and leave **Share on local network** off.
2. Press **Find WorkOps on my network** and select the sharing device. If it isn't listed, type its address and press **Check address**.
3. Compare the fingerprint with the one shown on the sharing device. They must match exactly.
4. Paste the key into **Selected host's API key** and press **Test & pair selected host**.
5. Tick **Enable automatic sync** further down the page. Without it, this PC syncs only when WorkOps starts and when you press **Sync Now**.
6. Choose **Exit WorkOps** on its tray icon, then open it again. The first sync starts by itself a few seconds later.

## On each other device: Mac

1. Open **Settings → LAN sync** and leave **Share on local network** off.
2. Press **Find devices** and select the sharing device. If it isn't listed, type its address and press **Check address**. If macOS asks about the local network, choose **Allow**.
3. Compare the fingerprint with the one shown on the sharing device. They must match exactly.
4. Paste the key and press **Pair with key**. No restart is needed, and the Mac then syncs every 30 seconds while WorkOps is open.

## How to tell that it works

- **Windows:** **Sync Now** says **Sync complete** with how many items went each way.
- **Mac:** the page says **Up to date** and shows the last sync time. The menu bar light is green.
- **Quick test:** add a link on one device, sync, and look for it on the other. On Windows, press the 🔄 Refresh button above the list, because the list doesn't refresh by itself. A Mac that shares can take 30 seconds to show it.

## What the words mean

- **API key:** the password between your devices. The sharing device creates it. A new key stops the old one, so every other device must pair again.
- **Fingerprint:** a code that proves you're connecting to your own device and not another one. It isn't secret, and you only compare it.
- **Address and port:** where the sharing device is on your network. The port is 47820 unless you change it on Windows. If you do, use the same port on the other devices: in **Discovery port** on Windows, or after the address on a Mac, such as `192.168.1.20:47900`.
- **Certificate:** WorkOps makes it for you. There is nothing to buy, install or copy.

## If it doesn't work

- **The other device isn't found:** check that sharing says **Running** (Windows) or **on** (Mac). On a Windows PC, do the firewall step again and make sure that the network is Private. On a Mac, allow WorkOps in System Settings → Privacy & Security → Local Network. Then try **Check address**, which says what is blocking it.
- **Test & pair is greyed out:** the line under the button says what is missing. The usual cause is that this PC is sharing too. Only one device shares.
- **The key isn't accepted:** copy it again without spaces. If it's lost, create a new one on the sharing device and pair every other device again.
- **It worked, then stopped:** the sharing device may be asleep or have a new address. Find it again and pair with the same key. Reserving its address in your router prevents this.
- **A Mac that shares was switched off and on again:** turning **Share on local network** off and on creates a new key on a Mac. Quitting WorkOps doesn't.
- **Conflicts:** the same item changed on both devices. Choose which version to keep under **Sync & Conflicts** on Windows or **Review conflicts** on a Mac.
- **Still stuck:** turn on **Troubleshooting mode** on both devices, try again and press **Copy log**. Keys and passwords are left out.

## Good to know

- Items, tags, notes, to-dos, Hot Navs and most settings sync both ways, and so do deletions. Files behind your links aren't copied.
- Saved server passwords don't sync. A paired Mac can copy them once if you tick **Let paired devices copy saved server passwords** on the sharing device. Windows can't copy them yet.
- You can keep working away from home. Changes wait until both devices are on the same network again.
- To stop, press **Unpair** on a Mac, or set the storage mode to **Local Only (Offline)** on Windows and restart. Your items stay.
- A library stays tied to the first device it paired with, or to its remote server. It can't be paired with a different one later.

## Related

- [Set up a remote server](winwork:topic/sync-remote)
- [Settings](winwork:topic/settings)
