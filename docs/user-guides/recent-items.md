# Recent Items desktop widget

Open **Main window → Control Bar**, then click **Recent Items** on the control bar.
Click it again to hide or show the widget. The widget's close button closes it;
the control bar can reopen it.

- **Files** and **Apps** show up to 50 entries each from Windows Recent Items.
  WorkOps resolves `.lnk` shortcuts, ignores missing targets, and treats resolved
  `.exe` targets as apps. Everything else, including folders, appears in Files.
  Click an entry once to open it with Windows.
- Windows decides what goes into Recent Items. This is not a complete app launch
  or file-access audit. If Windows recent-item tracking is disabled, or an app
  does not create recent shortcuts, those items will not appear.
- **Sites** is empty by default. Opt in using **Include Chrome / Edge history
  (local only)** in the widget. Turning it off immediately clears displayed sites.
  WorkOps reads standard local Chrome and Edge profiles only, not Firefox,
  incognito sessions, synced accounts, or custom profile locations.
- History is copied to a randomly named temporary file, read locally, and deleted
  after reading. WorkOps does not save that history in its database or send it
  anywhere. A locked, unavailable, or uncheckpointed history database may omit
  sites until a later refresh or until the browser closes. Unexpected process
  termination can leave the temporary copy in the Windows temp folder.
- Lists refresh when shown, every 30 seconds while visible, and when you click
  **Refresh**. Times reflect shortcut last-write time or browser last-visit time,
  not a continuously monitored access log.
- Drag the title to move the widget. Its position is saved and restored within
  the current work area. **Display** selects Normal, Topmost, or Desktop using the
  same display-mode system as other widgets. Background color and opacity follow
  WorkOps settings when opened or refreshed.

Settings keys: `RecentItems.IncludeWebsites` (default `false`),
`Widget.RecentItems.Mode` (default `Normal`), `RecentItems.Left`, and
`RecentItems.Top`. No additional permission, browser extension, or API key is needed.
