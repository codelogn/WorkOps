# File sharing

`WinWork.Core.FileSharing`, used by both apps. User guide: [Share files](../user/SHARE_FILES.md). It runs over the
LAN peer transport ([contracts](../lan-peer-transport.md)): same host, pinned certificate and per-device keys.

| Class | Role |
|---|---|
| `FileShareService` | One per app. Follows the pairing (hub, paired device or neither), settings, what the windows call |
| `FileEngine` | This device's transfers, shelf and receive folder. No networking. State in `files.json` |
| `FileHub`, `FileRoutes` | The sharing device: answers paired devices under `/api/files` |
| `FileLink` | A paired device: polls, uploads, downloads, runs the folder sync |
| `PartialFiles` | Files still arriving; resumes, checks size and SHA-256 before a file gets its real name |
| `SharedNames` | The only place where a received name becomes a path |
| `SharedFolder`, `FolderPlanner`, `FolderSync` | Folder on disk, the three-way decision, one run |
| `FileShareText` | The words of both windows |
| `Chat…` | [Computer chat](COMPUTER_CHAT.md) |

Paired devices only ever connect to the sharing device, so it can't push. Each holds one `POST /poll` open (25 s) and
gets an answer as soon as there is news: offers for it, shelves, requests for its own shelf, the shared folder's revision.

| Route (`/api/files`) | |
|---|---|
| `poll` | `{since, waitSeconds, shelf}` → snapshot |
| `begin`, `data?id&offset`, `finish`, `stop` | Upload in 8 MB pieces. `data` answers the length it has, so the sender continues there |
| `content?id&offset`, `received?id` | Download from an offset, then say whether it was saved |
| `take`, `answered` | Ask for a shelf entry; its owner answers with an ordinary transfer |
| `folder`, `folder/content`, `folder/begin`, `folder/data`, `folder/finish`, `folder/delete` | Shared folder. Every change names the SHA-256 it replaces, and does nothing when that isn't there any more |

Rules that must hold:

- The caller is the device its key belongs to. Ids and names in a request never decide who is asking or where a file goes.
- A key from before pairing by code belongs to no device, so it gets `403 pair-again`.
- Off by default (`PeerSync.Files.Enabled`), and each device decides for itself. `PeerSync.*` settings never sync.
- A file that can't be read is "unknown", never "deleted" (`FolderListing.Blind`). A folder without its marker
  (`.workops/folder.json`) is missing, never empty.
- Deletions go out together. `FolderSync` waits `QuietTime` after the last file vanished and counts everything that went
  within `OneDeletion`, also what an earlier run already passed on, against the limit for asking. A question that nobody
  answered yet stays, even if the files left are fewer. The paired device decides, so that is the one that needs this version.

Tests: `tests/WinWork.Core.Tests/FileSharing` (engine over real HTTPS) and `tests/WorkOps.Mac.Tests/FileShareTests.cs` (whole
workspaces and the Mac window). Not covered: the Windows window, two real computers, sleep and wake.
