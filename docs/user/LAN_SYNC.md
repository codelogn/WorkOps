# LAN sync

Keeps WorkOps the same on your own computers (Windows and Mac) on one local network. No account and no
server: the computers talk to each other directly. The Windows app needs the Pro edition.

LAN sync is not **Remote API**. Remote API connects WorkOps to a remote backend you sign in to and has its
own guide: [Remote API sync](SYNC_USER_GUIDE.md). A device uses one or the other.

## Set it up

One device shares its library and the others pair with it. Pick the one that is on most often.

1. **On the sharing device:** Settings → **LAN sync** (Windows: under Data & Storage). Turn on
   **Share on local network**. The page shows this device's address, for example `192.168.1.20:47820`.
2. **On every other device:** open Settings → LAN sync and leave sharing off.
   - **Test the connection:** press **Find devices** and pick the sharing device, or type its address and
     press **Test connection**. The page says whether it works, and if not, why.
   - **Pair:** press **Pair with …**. Both screens show the same 6-digit code. If the codes match, press
     **Allow** on the sharing device and **The codes match** on this one.
   - **Sync:** press **Sync now**.

No restart is needed. If both devices were sharing, the one you pair from stops sharing by itself.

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
| A Mac can't reach anything ("No route to host" in the log) | Allow WorkOps in System Settings → Privacy & Security → **Local Network**, then quit and reopen WorkOps. If WorkOps isn't in that list, macOS has mixed it up with another app: install a build made with `scripts/mac/build-app.sh` from December 2026 or later, open it, and choose **Allow** when asked. |
| Nothing found, but the address works | Your router blocks device search. Typing the address is enough. |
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
