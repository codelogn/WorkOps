# Item timestamps

The Windows main links tree and Recent items popup, and the Mac library/search list,
show **Created** and **Updated** as separate, small muted fields. Both fields are
also read-only in the Windows popup and inline item editors (the shared edit form)
and in the Mac item editor. Existing last-access information remains unchanged.

Times are stored in UTC and displayed in the current computer's local timezone,
using `MMM d, yyyy h:mm tt` (for example, `Dec 19, 2026 3:04 PM`). SQLite dates
without timezone metadata are treated as UTC. Missing/minimum dates display empty.

Saving an edit, moving an item, and saving notes refresh Updated; Created stays
unchanged. Sync uses the originating item's Updated timestamp rather than the
time of downloading it, so the same edit has the same time on every device.
Existing local items retain Created when a sync update is applied.

Other Windows quick-access surfaces (favorites, Hotclick menus and independent
widgets) retain their compact layouts in this change; they do not yet show these
two fields. Mac OS-recent-items are not Link-backed and are unchanged.
