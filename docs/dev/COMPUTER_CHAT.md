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
| `ComputerChatWindow` | One per app, only draws |

## Decisions

- **A file in the chat is an ordinary transfer.** The message only holds its key (`FileJob.Batch`, or the job's id) and
  follows `FileEngine.Ended`. More than ten loose files at once share one batch, so they are one message.
- **"All computers" is one copy per computer**, each with its own delivery. The sharing device doesn't know about groups.
- **Once and in order.** Posts leave one at a time per device, oldest first. The receiver stores a post, remembers its id
  (`seen`) and only then confirms it. Unconfirmed posts come again.
- **Passing on.** A post between two paired devices waits in `passing` on the sharing device, in plain text, until it is
  fetched, then it is deleted (`secure_delete`). The sender gets a receipt, so "Delivered" always means the other computer has it.
  Receipts for files count up per transfer; the sender confirms a receipt once it is complete.
- **Blocking** is a table on the blocking device, checked where posts and files come in. The refusal goes back as an error.
- **History doesn't sync** and isn't in library backups: only computers in a conversation have it.

## Protocol

All additions are optional fields and new routes, so versions can mix. A device that chats sends `chat: 1` in its poll;
the answer then holds `chat: {posts, receipts}`. If either is missing, the other side is older: texts stay in the outbox, files go as before.

| Route (`/api/files`) | |
|---|---|
| `chat/send` | One post `{id, toId, kind, sentUtc, toAll, text \| key, name, size, count, isFolder}` → `{delivered}`; false means kept for another device |
| `chat/taken` | `{posts, receipts, refused}`: stored, read, and refused because the sender is blocked |

Kinds are `text`, `file` (that transfer belongs to the chat) and `stopped` (it won't come). An unknown kind shows as "needs a
newer WorkOps". Who a post is from comes from the key, never from the post.

Tests: `FileSharing/ChatTests.cs` (engines over real HTTPS, restarts, lost answers, older versions, blocking) and
`WorkOps.Mac.Tests/ComputerChatTests.cs` (whole workspaces and the Mac window). Not covered: the Windows window, real
computers, sleep and wake, the clipboard and drag and drop of either system.
