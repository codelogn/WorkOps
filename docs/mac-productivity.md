# Mac to-dos, conflicts and notifications

The Mac app now has **To-dos** and **Notifications** in the main sidebar. For
installation and current platform limits see [Mac README](../apps/mac/README.md).

## Task workflow

Open To-dos → New task, enter a title and optionally a local due time (YYYY-MM-DD
HH:mm), status, description, priority and repeat reminder interval. Save, then
filter/search or sort the list. Complete / reopen changes only status, preserving
the rest of the item. Delete asks for confirmation. Bulk add accepts one title
per line, up to 200, saving all or none; detailed edits remain per task.

Advanced Windows recurrence/notes fields are retained, not edited in this form.
This is a focused Mac equivalent rather than an exact WPF screen clone: preset
date filters, resolve-all, full recurrence editing and spreadsheet bulk editing
are not included.

## Sync conflicts

Settings → LAN sync → Review conflicts shows full host/local JSON, including
delete conflicts. Review, then accept the host version or keep local and confirm.
Keep local needs a subsequent sync to send your version. The shared LAN service
checks stale versions; an error leaves the conflict visible. Sync and review
again rather than repeatedly accepting an outdated preview. Save as Copy is not
supported by the LAN protocol, so it is not offered.

## Notifications

Reminder history is stored locally by the shared NotificationService. The list
shows the latest 200 entries; unread count covers the whole history. Mark read,
delete and clear do not alter tasks. Refresh is automatic every ten seconds while
the history window is open.

The shared ReminderService checks enabled interval reminders every 30 seconds
while the app is running. It uses the same existing Windows interval semantics:
due dates/status do not gate delivery; turn the reminder off to stop it. Native
styles use osascript; custom style uses a dismissible overlay. Notifications
depend on macOS authorization/Focus settings. No background delivery while
WorkOps is closed, push service, or native macOS verification is claimed.
