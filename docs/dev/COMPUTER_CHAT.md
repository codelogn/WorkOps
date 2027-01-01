# Computer chat

Part of `WinWork.Core.FileSharing`, used by both apps. User guide: [Computer chat](../user/COMPUTER_CHAT.md). It adds texts
and a history to [file sharing](FILE_SHARING.md) and has no transport of its own: same host, keys, poll and switch
(`PeerSync.Files.Enabled`). The AI chat on Windows (`ChatWindow`) is unrelated.

| Class | Role |
|---|---|
| `ChatEngine` | This device's conversations, outbox, blocking, deleting. No networking |
| `ChatStore` | `chat.db`, a SQLite file beside `files.json`; every change is on disk before it is confirmed |
| `ChatModel` | The window without its drawing: open conversation, drafts, staged files |
| `ChatText` | The words of both windows, and which files **Open** may open |
| `ChatAlerts` | Decides what gets a notification or a sound. `IChatAlertOutput` shows and plays: `WindowsChatAlerts`, `MacChatAlerts` |
| `ChatPicture` | Reads the size and turn of a picture from its head, before anything is decoded |
| `ComputerChatWindow`, `ChatGroupWindow`, `ChatPictures` | One of each per app; they only draw |

## Decisions

- **A file in the chat is an ordinary transfer.** The message only holds its key (`FileJob.Batch`, or the job's id) and
  follows `FileEngine.Ended`. More than ten loose files at once share one batch, so they are one message.
- **"All computers" and groups are one copy per computer**, each with its own delivery. The sharing device passes them on like any other.
- **A group has no owner.** Every post of a group carries all of it: name, members, version, stamp. The higher version wins, then
  the higher stamp, so all devices end up the same whatever the order. A change also goes out by itself, to those taken out too.
  Whoever hears an older state sends the newer one back. The member list is the sender's: the others, without itself.
- **Groups and older versions.** Unknown fields are ignored, and dropped when a version 1 device passes a post on, so there the message lands in
  the chat with its sender. A change without a message is a `stopped` for a transfer that never was, which version 1 ignores.
- **A quote holds its own text**, and the id its writer gave the message (`message`, kept as `Origin`), which is the same on every device.
- **Pins and search are local.** Search reads the messages with a function of our own (case and accents), so there is no index to keep or to wipe.
- **Previews** come from delivered or own files of five kinds, never from a link. Over 60 MB or 120 megapixels: none. Decoded small, in the background.
- **Once and in order.** Posts leave one at a time per device, oldest first. The receiver stores a post, remembers its id
  (`seen`) and only then confirms it. Unconfirmed posts come again.
- **Passing on.** A post between two paired devices waits in `passing` on the sharing device, in plain text, until it is
  fetched, then it is deleted (`secure_delete`). The sender gets a receipt, so "Delivered" always means the other computer has it.
  Receipts for files count up per transfer; the sender confirms a receipt once it is complete.
- **Blocking** is a table on the blocking device, checked where posts and files come in. The refusal goes back as an error.
- **History doesn't sync** and isn't in library backups: only computers in a conversation have it.

- **Notifications** are gathered: the first at once, the rest every 5 seconds, one sound for all. Files are told from `FileEngine.Arrived`, under
  their conversation when a message holds their key. `ChatAlerts.InSight` is the conversation in the active window.
- **Waiting** is the number of unread messages outside muted and blocked conversations. `ChatAlerts` counts again 0.3 s after a change and
  tells the app only a new number; 0 puts the icons back. Windows: `TrayChatSignal` and `TaskbarSignal` (`FlashWindowEx`, overlay). Mac:
  `MacChatSignal` and `MacDock`, which calls AppKit through the Objective-C runtime.
- **Opening by itself** shows the window with `ShowActivated = false` and raises it without activating (`SetWindowPos`, `orderFrontRegardless`).
  The window isn't active, so nothing is marked as read. Don't focus a control before its first activation on Windows: that activates it.
- **Quiet modes.** On Windows the toast is silent and the sound is ours, after asking `SHQueryUserNotificationState` and, for Do not disturb, an
  undocumented WNF state; without that state the sound plays. macOS gives no answer to an app without a permission of its own, so there the
  notification names the sound and macOS plays it, which needs the file in `~/Library/Sounds`.
- **Sounds** come from `scripts/make-chat-sounds.py`: sine waves, no samples, part of WorkOps like its code.

## Protocol

All additions are optional fields and new routes, so versions can mix. A device that chats sends `chat: 2` in its poll (1 before groups and replies);
the answer then holds `chat: {posts, receipts}`. If either is missing, the other side is older: texts stay in the outbox, files go as before.

| Route (`/api/files`) | |
|---|---|
| `chat/send` | One post `{id, toId, kind, sentUtc, toAll, text \| key, name, size, count, isFolder, group, message, quote}` → `{delivered}`; false means kept for another device |
| `chat/taken` | `{posts, receipts, refused}`: stored, read, and refused because the sender is blocked |

Kinds are `text`, `file` (that transfer belongs to the chat) and `stopped` (it won't come). An unknown kind shows as "needs a
newer WorkOps". Who a post is from comes from the key, never from the post.

`group` is `{id, name, members: [{id, name}], version, stamp, left}`, `quote` is `{message, mine, fromId, fromName, text}`. A device's
`chatVersion` stands beside it in the poll's answer, so the windows can say who can't show a group.

Tests: `FileSharing/ChatTests.cs` (engines over real HTTPS, restarts, lost answers, older versions, blocking),
`FileSharing/ChatAlertsTests.cs` (what is told, gathered, muted), `FileSharing/ChatGroupTests.cs` (groups, replies, pins, search, picture heads, a history of version 1) and
`WorkOps.Mac.Tests/ComputerChatTests.cs` (whole workspaces and the Mac window). Not covered: the Windows window, toasts, the flashing button and Do not disturb on Windows, the Dock and menu bar on a Mac, how the sounds play, real
computers, sleep and wake, the clipboard and drag and drop of either system.
