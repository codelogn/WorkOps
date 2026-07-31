# Whiteboard

WinWork whiteboards are **Excalidraw-powered** infinite canvases stored as link items (`LinkType.Whiteboard`). Each board opens in its own window (desktop) or browser route (web) with drawing tools, templates, and the same `WhiteboardConfigJson` shape so hybrid sync stays compatible.

**Tech stack:**
- **Desktop:** WPF + WebView2 hosts a React app (`wwwroot/whiteboard-app`) built on `@excalidraw/excalidraw` 0.18.x. Scene data is persisted in SQLite on the link's `WhiteboardConfigJson` column.
- **Web:** The same React app is built with `base=/whiteboard/` into `apps/web/frontend/public/whiteboard/` and embedded by `WhiteboardPage` at `/whiteboards/:linkId`. Save uses JWT `PUT /api/links/:id` (`whiteboard_config_json` + `whiteboard_search_text`).

---

## Opening a whiteboard

### Desktop
- Create a link with type **Whiteboard**, or use **Add → Whiteboard** from the widget control bar / dock bar.
- Double-click the link in the tree, or use **🎨 Whiteboard** on the horizontal control bar.

### Web
- Create or select a **Whiteboard** link on **Links**, then click **Open board**.
- Or open `/whiteboards/<linkId>` directly (must be signed in).
- Hotclicks of type Whiteboard also navigate to the board editor.
- First open on a new board shows an optional **template picker** (blank, mindmap, retrospective, kanban, meeting).

---

## Toolbar (in-canvas, top-right)

| Button | Action |
|--------|--------|
| 🎨 | Canvas background picker (grid, dots, solid colors, transparent) |
| ✂ | Screen snip — capture a screen region and place on board (`Ctrl+Shift+S`) |
| 📷 | Screenshot menu — snip, save/copy full board or **selection only** as PNG |
| 📌 | Add sticky note |
| ▶ | Present named **Frame** elements as slides |
| ⬇ | Export PNG / JPEG / SVG / PDF |
| ☑ | Floating checklist widget |
| 🕐 | Named snapshot history |
| ✨ | AI diagram from text prompt |
| 📋 | AI summarize text on board |

The WPF title bar also has **✂ Snip**, **💾 Save**, and **🔗 Insert Link** for WinWork item cards.

---

## Canvas background

Background settings are stored on **`WhiteboardConfig`** (`backgroundPattern`, `backgroundColor`), not inside the heavy Excalidraw scene JSON.

| Pattern | Description |
|---------|-------------|
| **Grid** | Line grid (native Excalidraw `gridModeEnabled`) |
| **Dots** | Dot pattern via CSS overlay |
| **Solid** | Flat color (presets + custom hex) |
| **Clear** | Transparent canvas with checkerboard preview |

Legacy boards that stored `winworkBackground` inside scene JSON are migrated automatically on save.

---

## Screen capture & export

- **Screen snip** — Uses WPF `ScreenSnipWindow`; captured PNG is inserted as an image element.
- **Save board as PNG** — Full canvas export via Excalidraw `exportToBlob`.
- **Save selection as PNG** — Exports only selected elements (faster on large boards).
- **Copy to clipboard** — Full board or selection as PNG.
- Selection exports are cached for 5 seconds when the selection unchanged.

---

## Persistence & search

Data lives in `Links.WhiteboardConfigJson`:

```json
{
  "excalidrawData": "{ \"elements\": [...], \"appState\": {...}, \"files\": {...} }",
  "checklistItems": [{ "text": "...", "done": false }],
  "selectedTemplate": "blank",
  "backgroundPattern": "grid",
  "backgroundColor": "#f8f9fa"
}
```

- **Auto-save** — Debounced (~3s) after canvas changes; status shows ✓ Saved / ● Unsaved.
- **Force save** — WPF **💾 Save** button or `Ctrl+S`.
- **Snapshots** — Named point-in-time copies in `WhiteboardSnapshots` table.
- **Search** — `GetSearchText()` indexes text elements + checklist items into `Links.WhiteboardSearchText`.

---

## AI features

Requires AI configured under **Settings → Advanced → AI Chat** (API key in Credential Manager).

- **AI diagram** — Sends board context + prompt; inserts generated Excalidraw elements.
- **AI summarize** — Collects text elements; shows markdown summary panel.

---

## Building the whiteboard app

### Desktop (WebView2)

From repo root:

```powershell
cd apps/desktop/WinWork.UI/wwwroot/whiteboard-app
npm install
npm run build
```

Output goes to `dist/` and is copied with the desktop publish. The WPF bridge maps `https://whiteboard.local/` → `dist/` via WebView2 virtual host.

### Web embed

Rebuild the assets served by the Flask/React web app:

```powershell
.\scripts\build-web-whiteboard.ps1
```

This builds with `WW_WEB_BASE=/whiteboard/` and copies `dist/` to `apps/web/frontend/public/whiteboard/`. Re-run after whiteboard-app source changes.

**Note:** The Excalidraw bundle (~4 MB+) loads **only when a whiteboard window/route opens**, not at WinWork startup.

### Web vs desktop feature notes (v1)

| Feature | Desktop | Web |
|---------|---------|-----|
| Draw / edit / checklist / templates / background | Yes | Yes |
| Export image/SVG | Yes | Yes (download) |
| Auto-save to `WhiteboardConfigJson` | Yes | Yes (API PATCH) |
| Screen snip / AI / snapshot table | Yes | Stubbed (config JSON only) |

---

## Keyboard shortcuts (whiteboard window)

| Shortcut | Action |
|----------|--------|
| `Ctrl+S` | Force save |
| `Ctrl+Shift+S` | Screen snip |
| `Escape` | Exit presentation mode |
| `←` / `→` | Previous / next frame in presentation |

---

## Related docs

- [User Manual — Whiteboard](USER_MANUAL.md#whiteboard)
- [Desktop Widgets](HOW-TO-USE.md#desktop-widgets--docks)
- [Database — WhiteboardConfig](../dev/database.md)
- [Troubleshooting — upgrades & logs](../support/TROUBLESHOOTING.md)
