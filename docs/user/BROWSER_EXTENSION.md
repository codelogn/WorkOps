# WorkOps Browser Extension

Save the page you're looking at to WorkOps, or search your WorkOps web links and open one, without
leaving Chrome or Edge.

- **Save page** (`Alt+Shift+W` or click the toolbar icon): a frosted, see-through panel slides over
  the page with the **name**, **URL** and **meta description** already filled in. Pick a folder,
  optionally star it, and press **Save**.
- **Search** (`Alt+Shift+F`): type to search your WorkOps web links, then press **Enter** to open the
  selected link.

The extension talks to the WorkOps desktop app through a small local API (the **Browser Bridge**).
WorkOps must be running for the extension to work.

---

## Install

1. In WorkOps open **Settings → Advanced → Browser Extension** and check the status line says
   🟢 *Running*.
2. Click **📂 Open Extension Folder**. WorkOps copies the extension to
   `Documents\WorkOps\BrowserExtension` and opens it in Explorer.
3. In Chrome go to `chrome://extensions` (Edge: `edge://extensions`), turn on **Developer mode**,
   click **Load unpacked**, and choose that folder.
4. The extension's options page opens. Back in WorkOps, click **📋 Copy** next to the pairing key,
   paste it into **Pairing key**, and click **Save & test connection**. You should see
   ✓ *Connected to WorkOps*.

> Tip: pin the WorkOps icon from Chrome's puzzle-piece menu so it's one click away.

### Updating after a WorkOps update

Click **Open Extension Folder** again (it refreshes the files), then click the reload ↻ icon on
the WorkOps card in `chrome://extensions`.

---

## Saving a page

| Field | Pre-filled from |
|---|---|
| Name | The page title (unread counters like "(3)" are removed). Chips below the field offer the `og:title` and the site name, so you can switch with one click. |
| URL | The current address. |
| Description | `<meta name="description">`, falling back to `og:description` / `twitter:description`. |
| Folder | The folder you used last. The first time, it's **Browser**, a top-level folder created automatically on your first save. |

- **Already saved?** If the page is already in WorkOps, a blue banner says where it is, and the
  form shows your saved name, description and folder. **Update** changes that link; **Save as new
  instead** adds a second copy.
- `Ctrl+Enter` saves from anywhere in the form; `Esc` or clicking outside the panel closes it.
- New links show up in the WorkOps tree immediately.

## Searching

- Searches the **name, URL, description and notes** of your **web links** (other link types such
  as files or apps aren't included). Every word you type must match; matches in the name rank
  highest, then favourites and frequently used links.
- With an empty search box you see up to five favourites and most-used links under
  **Frequently used**, then up to eight **Recently added** links in slightly smaller text.
  Recently added means web links newly saved to WorkOps, from any folder or saving method,
  not Chrome bookmarks, browsing history, recently edited links or recently opened links.
  A link can appear in both sections. Arrow keys and opening gestures work across both.
  Start typing to search all your WorkOps web links instead.

| Key | Action |
|---|---|
| `↑` / `↓` | Move the selection |
| `Enter` / click | Open in a new tab |
| `Ctrl+Enter` | Open in the current tab |
| `Shift+Enter` / `Ctrl+click` / middle-click | Open in a background tab |
| `Esc` | Close |

Opening a link from the extension counts as a visit in WorkOps (it updates *Recent* and
most-used ordering).

## Exporting your bookmarks to CSV

Click **Export CSV** at the bottom of the **Search** tab, or **Export bookmarks to CSV** in the
extension's options. Chrome downloads `workops-bookmarks-YYYY-MM-DD.csv` with every **web link**
saved in WorkOps (from any folder, not just *Browser*):

| Column | Contents |
|---|---|
| Name, URL, Description | As saved in WorkOps |
| Folder | Full folder path, e.g. `Work / Dev tools` (empty for top-level links) |
| Favorite | `Yes` / `No` |
| CreatedAt, UpdatedAt, LastOpenedAt | ISO 8601 in UTC, e.g. `2026-12-17T08:30:00Z` (empty if never opened) |
| OpenCount | How many times the link was opened from WorkOps or the extension |

The file is UTF-8 and opens directly in Excel or Google Sheets. Text that a spreadsheet would treat
as a formula (starting with `=`, `+`, `-` or `@`) is saved with a leading `'` so it shows as text.
Files, apps, notes and other link types aren't included. WorkOps must be running and paired.

## Appearance and shortcuts

In the extension's options (gear icon in the panel, or right-click the toolbar icon → **Options**):

- **Theme**:
  - **Match WorkOps** (default) uses the background colour from WorkOps
    (*Settings → General Settings → Interface*) and picks light or dark text so it stays readable. The colour is
    fetched each time the panel connects and remembered for when WorkOps isn't running. After
    changing the WorkOps colour, reopen the panel or click **Refresh** in the options.
  - **Match system** / **Dark** / **Light** use the extension's built-in colours.
- **Match WorkOps opacity** (on by default): with the **Match WorkOps** theme, also follows
  the desktop app's background opacity. Reopen the panel or use **Refresh** after changing
  WorkOps appearance. The extension keeps its own blur and page dim settings, so browser glass
  is similar to, not an exact reproduction of, Windows acrylic.
- **Panel opacity** (10–100%): lower is more see-through; 100% is solid. Moving this slider
  turns off **Match WorkOps opacity**, keeping your custom value until you check it again.
  Other themes always use the slider. Before the first successful fetch, or with an older
  WorkOps version that doesn't report opacity, the extension uses its saved slider value
  (72% initially). Existing installations also default to matching; move the slider to opt out.
- **Background blur** (0–40 px): how much the page behind the panel is blurred; 0 keeps it sharp.
- **Dim page** (0–60%): darkens the rest of the page while the panel is open.
- A live preview next to the sliders shows the result; **Reset to defaults** returns to
  Match WorkOps with opacity matching on (72% fallback), 22 px blur and 18% dim.

Very low opacity with little blur makes text harder to read on busy pages; raise the blur first.
- **Change shortcuts…** opens `chrome://extensions/shortcuts`.

On pages Chrome doesn't let extensions draw on (such as `chrome://` pages, the Chrome Web Store and
some PDF viewers), the panel opens in a small window instead.

---

## Settings in WorkOps

**Settings → Advanced → Browser Extension**

| Setting | Default | Notes |
|---|---|---|
| Enable Browser Bridge | On | Turn off to stop the local API completely. |
| Port | `5838` | Change it if another program uses 5838, then click **Save & Restart Bridge** and enter the same port in the extension's options. |
| Pairing key | Generated on first run | **Generate New Pairing Key** disconnects the extension until you paste the new key. |

## Security

- The Browser Bridge listens on `127.0.0.1` only, so other computers can't connect to it.
- Every request needs the pairing key. Requests from ordinary web pages are rejected, even ones
  that know the key, as are requests addressed to any host name other than `127.0.0.1`/`localhost`
  (this blocks DNS-rebinding attacks).
- The pairing key is held by the extension's background worker and is never given to the web
  pages you visit. The panel runs inside an isolated extension frame that the page can't read.
- The extension only accesses a page when you press its button or shortcut (`activeTab`). It has
  no access to your browsing history and doesn't run in the background on websites.

## Troubleshooting

| Message | Fix |
|---|---|
| *WorkOps isn't reachable* | Start WorkOps. Check that the status line in **Settings → Browser Extension** is 🟢, and that the port matches the extension's options. |
| *Pairing key rejected* | Copy the key again from WorkOps and paste it into the extension's options. |
| *Connect to WorkOps* | No key has been entered yet; see [Install](#install), step 4. |
| Status shows *Port 5838 is already in use* | Choose another port in WorkOps, click **Save & Restart Bridge**, and enter it in the extension's options. |
| Shortcut does nothing | Another extension may own it. Reassign it at `chrome://extensions/shortcuts`. |
