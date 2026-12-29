# Share files

Moves files between your own computers (Windows and Mac) on one network. Files go straight from one computer to
the other, encrypted, without a cloud or an account. It uses the pairing from [LAN sync](LAN_SYNC.md), so the
Windows app needs the Pro edition.

## Turn it on

1. Pair your computers in **Settings → LAN sync**, if you haven't yet.
2. On **each** computer, open **Share files** and tick **Share files with my paired devices**.
   - **Windows:** the 📡 button in the main window's sidebar, or **Share files** in the tray menu.
   - **Mac:** **Share files** in the sidebar, or in the menu bar menu.

The line at the top says whether the other computer is connected and, if not, what to do.

Computers paired with an API key, before pairing by code existed, have to **unpair and pair again** once.

## Send to a device

Drop files or folders on **Send to a device**, or press **Choose files…**. You can also right-click a file, folder or
application item in WorkOps and send it from there.

- The file arrives in the other computer's **Downloads/WorkOps** folder, and that computer shows a notification.
  Press **Change…** to use another folder.
- If the other computer is off, the file waits and goes when it connects. Keep the original where it is until then.
- A broken connection continues where it stopped, also after a restart.
- Nothing is overwritten: a second `report.pdf` becomes `report (2).pdf`.
- Received files are never opened by WorkOps.
- What you send also shows in [Computer chat](COMPUTER_CHAT.md), where you can block a computer too.

## Shelf

Put files on the shelf and take them on another computer when you need them, with **Get it**. Only names and sizes are
shown until then; the file stays where it is, so its computer has to be on. **Take off** removes it from the shelf,
not from the disk.

## Shared folder

Tick **Keep a shared folder the same on my computers** on each computer. The folder is `WorkOps Shared` in your home
folder unless you change it, and a different place on each computer is fine. The first time, both folders are merged and
nothing is deleted.

- Changes appear on the other computer within a few seconds, or when it connects again.
- **Changed in both places:** both versions stay. The paired computer's version gets its name and the date, such as
  `plan (Robi's Mac 2026-12-26).docx`.
- **Deleted or replaced** files are kept for 30 days (at most 10 GB) in a hidden trash inside the folder. Press
  **Show deleted files**.
- **Many files gone at once** (ten or more, and over half of the folder): WorkOps asks on the paired computer before it
  deletes any of them on the other side. Files that disappear within 5 minutes of each other count together, and a
  deletion is passed on 3 seconds after the last file went, so that a sync in the middle of it can't pass on a part.
- **Folder missing**, for example on a drive that isn't connected: nothing is deleted anywhere.
- Files that are open in another app are copied once they are closed.

## Good to know

- Both computers must be on, on the same network, with WorkOps running. One of them shares in LAN sync; files between two
  paired computers pass through that one and wait there for up to 7 days.
- Names that Windows doesn't allow (`what?.txt`) are changed when you send a file. In the shared folder such a file
  stays where it is and the window names it, so you can rename it.
- Links (shortcuts to other places) inside folders aren't followed, and system files such as `.DS_Store` are left out.
- Up to 5,000 files can be sent at once, and the shared folder holds up to 50,000. Zip larger folders, and Mac apps.
- Empty folders aren't copied to the shared folder.
- **Remove** a device in LAN sync and it can't send or fetch anything from that moment.
