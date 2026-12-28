# Set up LAN sync (Windows and Mac)

LAN sync keeps WorkOps the same on your Windows PCs and Macs over your own network. It needs no server and no account.

**Do I need a key?** No. There is no key, password or certificate to type or copy. Both screens show the same 6-digit code, and you confirm that the codes match.

## Before you start

- **Pick one device to share.** The others pair with it. Choose the one that is on most often. Windows or Mac both work.
- **Use one network.** All devices must be on the same home or office network. Guest Wi-Fi often keeps devices apart, and VPN addresses such as Tailscale's (100.x) aren't accepted.
- **Use the same WorkOps version** on all of them. An older one doesn't know pairing by code.
- **Windows needs WorkOps Pro.** Basic has no LAN sync page. The title bar shows which one you have.

## On the device that shares

1. Open **Settings → LAN sync**. On Windows it is under Data & Storage.
2. Tick **Share on local network**. The page shows this device's address, such as `192.168.1.20:47820`.
3. On a Windows PC, open **More options and troubleshooting** and press **Allow WorkOps through Windows Firewall**. Windows asks for permission once. Your network must be set to Private in Windows Settings → Network & internet.
4. Keep WorkOps open. The question to allow the other device appears here.

## On each other device

1. Open **Settings → LAN sync** and leave **Share on local network** off.
2. Press **Find devices** and pick the sharing device. If it isn't listed, type its address and press **Test connection**. If a Mac asks about the local network, choose Allow.
3. When the page says **Connection works**, press **Pair with** and the device's name.
4. Compare the 6-digit code on both screens. If it is the same, press **Allow** on the sharing device and **The codes match** on this one. You have 2 minutes.
5. Press **Sync now**. No restart is needed.

## How to tell that it works

- The top of the page says **Paired with** and the other device's name. The sharing device says **Sharing with 1 paired device**.
- After **Sync now**, the page says **Up to date** with how many items were sent and received.
- **Quick test:** add a link on one device, press **Sync now** on the paired device, and look for it on the other.

## After that

- **Nothing syncs by itself.** Press **Sync now** on a paired device whenever you want both to match. On a Mac it is in the menu bar menu too. WorkOps reminds you after 3 days without a sync.
- The sharing device has no **Sync now** button. Changes appear there by themselves when a paired device syncs.
- With three or more devices, press **Sync now** on one paired device and then on the next.
- **Share files** and **Computer chat** use the same pairing, so there is nothing more to pair. You turn them on once on each device.

## What the words mean

- **Address and port:** where the sharing device is on your network. The port is 47820 unless you change it under **More options and troubleshooting**.
- **6-digit code:** proves that you are pairing with your own device. It is new each time. Never press **Allow** when the codes differ.
- **Key and certificate:** WorkOps makes both for each paired device and keeps them for you. You never see or type them.

## If it doesn't work

- **Nothing is found:** check that **Share on local network** is ticked on the other device, then type its address and press **Test connection**. The message says what is wrong.
- **A Windows PC can't be reached:** do the firewall step on that PC, and check that its network is Private.
- **A Mac can't reach anything:** allow WorkOps in System Settings → Privacy & Security → Local Network.
- **Pair is greyed out:** test the connection first. If this device uses a remote server, switch it to **Local Only (Offline)** under Remote API and restart WorkOps.
- **Pairing timed out or was refused:** wait 30 seconds, press Pair again and answer on both screens.
- **It no longer knows this device:** it was removed on the sharing device. Press **Unpair**, then pair again.
- **Review conflicts appears:** the same item changed on both devices. Choose which version to keep, then press **Sync now**.
- **Still stuck:** tick **Troubleshooting mode** under **More options and troubleshooting** on both devices, try again and press **Copy log**. Keys and passwords are left out.

## Good to know

- The first sync merges both libraries and deletes nothing. WorkOps saves a copy of each library in a Backups folder beside its database when you pair.
- Copied: links, folders, notes, to-dos, tag names, Hot Navs and apps, also deletions made after pairing. Not copied: settings, saved passwords, which tags are on which item, and the files behind your links.
- Saved server passwords can be copied to a Mac. Tick **Let paired devices copy saved server passwords** on the sharing device, then press **Copy server passwords** on the Mac.
- To stop, press **Unpair** on the paired device or **Remove** on the sharing one. Your items stay on both.

## Related

- [Set up a remote server](winwork:topic/sync-remote)
- [Settings](winwork:topic/settings)
