# WorkOps browser extension (Chrome / Edge, Manifest V3)

User guide: [docs/user/BROWSER_EXTENSION.md](../../docs/user/BROWSER_EXTENSION.md).
Local API reference: [docs/dev/BROWSER_BRIDGE.md](../../docs/dev/BROWSER_BRIDGE.md).

```
extension/            ← shipped as-is (copied beside WorkOps.exe as BrowserExtension\)
  manifest.json
  background.js       service worker: opens the overlay, the only caller of the local API
  content.js          injected on demand (activeTab); draws the frosted overlay iframe
  panel.html/.css/.js the Save / Search UI (overlay iframe or popup-window fallback)
  options.html/.js    pairing key, port, appearance (theme, opacity, blur, dim + preview), CSV export, shortcuts
  lib/page-meta.js    pure helpers (metadata extraction, highlighting); shared with tests
  lib/prefs.js        appearance prefs: defaults, clamping, theme resolution ("Match WorkOps")
  lib/export.js       CSV export download (GET /api/v1/links/export → Blob with UTF-8 BOM)
  icons/
tests/                ← node:test, not shipped
```

## Develop

1. Run WorkOps (Debug is fine). The Browser Bridge starts on `127.0.0.1:5838`.
2. In `chrome://extensions`, turn on Developer mode, click **Load unpacked**, and pick
   `apps/browser-extension/extension`.
3. After editing, click ↻ on the extension card. Content-script changes also need a page reload.

```powershell
node --test apps/browser-extension/tests/*.test.js   # helpers + manifest/file-reference checks
```

## New in 1.1.0

- Match WorkOps now follows the app's opacity as well as background color. In Options,
  **Match WorkOps opacity** defaults on; moving the opacity slider opts out until re-enabled.
  Older bridges fall back to the local slider value.
- Search with no query shows Frequently used, then Recently added WorkOps web links in
  smaller text. This does not read Chrome bookmarks or browser history.

## Design notes

- **Transparency**: Chrome's toolbar popup is always opaque, so the action button injects an
  overlay instead. The overlay is an extension-page iframe with `backdrop-filter` set on the
  iframe *element* (in the host page) and a translucent tint inside it. `panel.html` must not
  declare `color-scheme`: if it differs from the host page's, Chrome paints the iframe opaque. A
  test enforces this.
- **Key isolation**: only `background.js` reads the pairing key and calls the API. The panel asks
  it via `chrome.runtime.sendMessage`, and `api` and `open` messages are accepted only from
  extension pages, never from content scripts.
- **Fallback**: if the page can't be scripted, or the frame doesn't report ready within 3 seconds
  (strict CSP), the same `panel.html` opens in a popup window (`mode=window`).
