# Computer chat

A chat where every paired computer is a person: send a text, a command, a link or a file from one to the other. It uses
the pairing from [LAN sync](LAN_SYNC.md) and moves files the way [Share files](SHARE_FILES.md) does, over your own
network, encrypted, without a cloud or an account. The Windows app needs the Pro edition.

## Open it

1. Pair your computers in **Settings → LAN sync**, if you haven't yet.
2. Open **Computer chat**.
   - **Windows:** the 💬 button in the main window's sidebar, or **Computer chat** in the tray menu.
   - **Mac:** **Computer chat** in the sidebar, or in the menu bar menu.
3. If it says so, tick **Chat and share files with my paired computers**, on each computer. It is the same switch as in
   Share files.

Update WorkOps on all your computers. One with an older WorkOps still gets files, and texts wait until it is updated. One
that has the chat but not groups yet shows a group's messages in its chat with the computer that wrote them, without quotes.

## Write

Most buttons are symbols. Rest the mouse on one to see what it does.

| Symbol | Where | What it does |
|---|---|---|
| Person with a plus | Beside the search box | Makes a new group |
| Two people | Top of a group | Changes its name and who is in it, or leaves it |
| Pencil | Top | Renames the computer, on this computer only |
| Bell | Top | Mutes this chat, or unmutes it when the bell is struck through |
| Struck-through circle | Top | Blocks the computer. While it is blocked, the button reads **Unblock** |
| Red trash can | Top | Deletes the conversation here, after asking |
| Two sheets | On a text | Copies it |
| Arrow out of a box | On a file | Opens it |
| Folder | On a file | Shows it in Explorer or Finder |
| Arrow that turns back | On a message | Replies to it |
| Bookmark | On a message | Pins it at the top, or takes it off again |
| Cross in a circle | On what is still going | Stops it |
| Paperclip | Beside the message box | Picks files to send |
| Folder with a plus | Beside the message box | Picks a folder to send |
| Paper plane | Beside the message box | Sends |

- Pick a computer on the left. The dot is green while it is connected. **All computers** goes to every one of them.
- **Enter** sends, **Shift+Enter** starts a new line. A message can have 100,000 characters.
- **Files:** drop them on the conversation, paste them, or press the paperclip (files) or the folder with a plus. They
  wait beside your text until you press **Send**, and **✕** takes one off. A screenshot on the clipboard can be pasted too.
- **Copy** puts a whole text on the clipboard in one press.
- Under each message you see whether it is delivered, waiting, or failed and why. **Send again** tries once more, and
  **Stop** calls back what hasn't left yet.
- Files you send from an item's menu or from Share files show here as well. The shelf and the shared folder don't.

If a computer is off, what you wrote waits and goes when it is back, once and in order, also after a restart.

## Groups

**New group** (the person with a plus) makes a chat with the computers you pick, two or more besides this one. It shows up on
all of them at once.

- **Any computer in a group can change it:** press the two people at the top to give it another name, add computers or take
  them out. Everyone hears of it.
- **A computer added later** sees what is written from then on, not what was said before. One that was taken out keeps what
  it already has, and gets nothing new.
- **A computer that is off** gets everything when it is back. **One you blocked** is left out of what you write, and its
  messages are refused here; for the others in the group nothing changes.
- **Leave the group** is in the same window. Deleting the conversation only clears it here: this computer stays in the group.
- A computer you removed in LAN sync stays in the list as "no longer paired", and is back once you pair it again.

## Pictures

PNG, JPEG, GIF, WebP and BMP pictures show in the conversation. Press one to open it. Only files that are already on this
computer are shown, never anything from a link in a text. Pictures over 60 MB, and any that can't be drawn, show as a file.

## Reply, pin and search

- **Reply** puts the start of a message above your answer. Press that quote to go to the message.
- **Pin** keeps a message at the top of its conversation, for example a command you use often, with **Copy** beside it. Pins
  are only on this computer. Press one to go to its message.
- **Search** (Ctrl+F, or ⌘F on the Mac) looks through every conversation on this computer, in texts and in the names of
  files. With several words it finds the messages that have all of them. Press a result to go there, and Esc to clear it.

## Notifications and sounds

- **The chat isn't in front:** a message or a received file shows a notification with a sound. On Windows, press it to open
  the conversation. When many arrive close together, the first shows at once and the rest are gathered every 5 seconds.
- **The chat is in front:** no notification. A message in the open conversation makes a soft sound, and one in another
  conversation the usual one. Sending has a short sound of its own.
- **The icons move until you open the message.** The WorkOps icon near the clock, or in the Mac's menu bar, takes turns with a
  speech bubble. On Windows the chat's taskbar button flashes with the number of new messages, or the main window's while the
  chat is closed. On the Mac the Dock icon jumps with the number, and stops jumping while a WorkOps window is in front.
- **A closed chat opens by itself** with the new message, above your other windows. What you type still goes to the app you are
  in, and the message counts as unread until you press the chat. A chat that is minimized or behind other windows stays there.
- **Mute** (the bell at the top) silences one conversation. Its messages still arrive and count as unread.
- **Sounds on** and **Notifications on**, below the computers, turn either off for the whole chat. Without notifications the
  icons rest and nothing opens by itself. **Opens by itself** turns off only the opening. All of this is for this
  computer only, and a blocked computer never makes itself heard.
- **Do not disturb and Focus:** Windows and macOS hold back the notifications themselves. On Windows the sounds stop too and the
  chat doesn't open by itself, also while a game, film or presentation fills the screen; the icons still move. On the Mac the
  sound belongs to the notification, so it stops with it; the soft sounds of the open chat still play. macOS doesn't tell WorkOps about Focus, so there the chat still opens; turn off
  **Opens by itself** if that disturbs.
- **On the Mac**, macOS shows these notifications under **Script Editor**. Look there in **System Settings → Notifications** if
  none appear. WorkOps puts the sound, **WorkOps Message**, in your Library's Sounds folder, because macOS plays it from there.

## Received files

They are saved in **Downloads/WorkOps** and never opened by themselves. **Show in Explorer** or **Show in Finder** shows
where a file is. **Open** is only there for documents, pictures, sound and video, not for programs or scripts. Links in a
text are plain text: copy one if you want to open it.

## Block a computer

Press the struck-through circle (**Block**) at the top of its conversation. From then on this computer refuses its texts and files, and sends it nothing.
Anything still on its way between the two stops.

- The other computer sees "not delivered" with the reason. What it wrote meanwhile doesn't arrive after **Unblock** by
  itself; press **Send again** there.
- It is a choice of this computer only, and other computers can still write to the blocked one. Messages to
  **All computers** leave it out.
- LAN sync and the shared folder carry on. To cut a computer off completely, **Remove** it in LAN sync.

## Names and history

- **Rename** (the pencil) gives a computer a name on this computer only.
- History stays on the computers in a conversation until you delete it. It isn't part of LAN sync, cloud sync or backups,
  and it is kept unencrypted in your user folder, like your other WorkOps data. Delete passwords you sent this way.
- **Delete** (the red trash can) removes a conversation on this computer only. To delete one message, right-click it.

## Good to know

- One computer shares in LAN sync, and the others connect to it. Messages between two of the others go through it, so
  **they wait while it is off**. It keeps them only until they are fetched (files up to 7 days).
- Computers can only reach each other on the same network, with WorkOps running.
