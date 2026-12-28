# LAN sync

Keeps WorkOps the same on your own computers (Windows and Mac) on one local network. No account and no
server: the computers talk to each other directly. The Windows app needs the Pro edition.

LAN sync is not **Remote API**. Remote API connects WorkOps to a remote backend you sign in to and has its
own guide: [Remote API sync](SYNC_USER_GUIDE.md). A device uses one or the other.

The same steps are in both apps: **Settings → LAN sync → How to set up LAN sync**.

**Do I need a key?** No. There is no key, password or certificate to type or copy. Both screens show the same 6-digit
code, and you confirm that the codes match.

## Set it up

One device shares its library and the others pair with it. Pick the one that is on most often, Windows or Mac.
All of them need the same WorkOps version and must be on the same network.

### On the device that shares

1. Open **Settings → LAN sync**. On Windows it is under Data & Storage.
2. Tick **Share on local network**. The page shows this device's address, such as `192.168.1.20:47820`.
3. On a Windows PC, open **More options and troubleshooting** and press **Allow WorkOps through Windows Firewall**. Windows asks for permission once. Your network must be set to Private in Windows Settings → Network & internet.
4. Keep WorkOps open. The question to allow the other device appears here.

### On each other device

1. Open **Settings → LAN sync** and leave **Share on local network** off.
2. Press **Find devices** and pick the sharing device. If it isn't listed, type its address and press **Test connection**. If a Mac asks about the local network, choose Allow.
3. When the page says **Connection works**, press **Pair with** and the device's name.
4. Compare the 6-digit code on both screens. If it is the same, press **Allow** on the sharing device and **The codes match** on this one. You have 2 minutes.
5. Press **Sync now**. No restart is needed.

If both devices were sharing, the one you pair from stops sharing by itself.

### How to tell that it works

The top of the page says **Paired with** and the other device's name, and after **Sync now** it says **Up to date**.
Add a link on one device, press **Sync now** on the paired device, and look for it on the other.

## What happens at the first sync

Both libraries are merged and nothing is deleted. WorkOps saves a copy of each library in a `Backups` folder
beside its database when you pair. Items that are the same on both sides (same folder, name and address)
are linked instead of doubled.

## After that

- **Nothing syncs by itself.** Press **Sync now** on a paired device (on a Mac also in the menu bar).
  It sends and receives in one go. The sharing device has no Sync now; changes appear there by themselves.
- Both pages show when the last sync was, for example "2 days ago"; the sharing device shows it for each paired device.
  After 3 days without a sync, the paired device reminds you, at most once a day.
- The sharing device must be on, with WorkOps running.
- To sync two paired devices with each other, press Sync now on one, then on the other.
- If the same item changed on both devices, **Review conflicts** appears. Nothing is overwritten until you
  choose a version.

**Copied:** links, folders, notes, to-dos, tag names, Hot Navs and apps, including deletions made after pairing.
**Not copied:** settings, saved passwords (see below), which tags are on which item, and the files behind your links.
To move files, use [Share files](SHARE_FILES.md), and to write from one computer to another, [Computer chat](COMPUTER_CHAT.md).

## Unpair or remove a device

- On the paired device: **Unpair**.
- On the sharing device: **Remove** next to the device's name. It can't sync any more from that moment.

Items stay on both devices either way.

## If the test fails

| Message or symptom | What to do |
|---|---|
| Nothing is listening | Turn on **Share on local network** on the other device. |
| No answer | On a Windows PC, open **More options** on its LAN sync page and press **Allow WorkOps through Windows Firewall**. Set the network to **Private** in Windows Settings → Network & internet. |
| A Mac can't reach anything | Allow WorkOps in System Settings → Privacy & Security → **Local Network**. |
| Nothing found, but the address works | Your router blocks device search. Typing the address is enough. |
| Pair is greyed out | Test the connection first. If this device uses a remote server, switch it to **Local Only (Offline)** under Remote API and restart WorkOps. |
| Pairing timed out or was refused | Wait 30 seconds, press Pair again and answer on both screens within 2 minutes. |
| Unreachable | Both devices must be on the same network; guest Wi-Fi often keeps devices apart. |
| It no longer knows this device | It was removed there. Press **Unpair**, then pair again. |
| The security certificate changed | WorkOps was reset on that device. If you did that, unpair and pair again. If not, don't. |

Still stuck? Turn on **Troubleshooting mode** under More options on both devices, try again and press **Copy log**.
The log never contains keys or passwords.

## Saved server passwords

Passwords never sync. To copy them to a Mac, turn on **Let paired devices copy saved server passwords** under
More options on the sharing device, then press **Copy server passwords** on the Mac.

## Safety

The connection is encrypted. The matching codes prove that you are pairing with the right device and nobody is
in between, so never press Allow when they differ. Each paired device has its own key, kept in Windows
Credential Manager or the Mac Keychain. Don't forward the LAN sync port on your router.
