# WorkOps on Mac

The initial Mac version provides links/tags/search, a click-open menu-bar Hot Nav
menu, floating Quick Notes, seven-day weather, recent items and settings.
It shares the Windows app's Core, Data and Models libraries and SQLite schema.

See [Mac setup, unsigned first launch, builds and limitations](../../apps/mac/README.md).

## A quick start

1. Install the right DMG for your Mac (Apple Silicon or Intel); drag to Applications.
2. Right-click WorkOps → Open on first launch. It is ad-hoc signed, not notarized.
3. Add a link; use search to find names, tags or note text. Double-click opens it.
4. Press Cmd+Option+N, write a thought and choose **Save new note**. Every save
   creates a separate item under **Quick Notes**. Change the shortcut in Settings.
5. Set a [weather](WEATHER.md) city/unit and add a local Hot Nav folder in Settings.
6. Recent websites are off by default. Opt in under **Widgets & privacy** to include
   local Chrome/Edge history; Safari is not accessed.

Data lives under `~/Library/Application Support/WorkOps` (resolved through the
platform's ApplicationData folder, not a hard-coded home path). Make backups before
copying a database between machines. To keep a Mac and a Windows PC in step, use
**Settings → LAN sync**: the [sync manual](SYNC_USER_GUIDE.md) has the steps.

Windows-only features are hidden. Rich Windows notes are previewed read-only to
preserve formatting; new Mac notes are compatible plain text/Markdown.
