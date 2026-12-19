# Browser Bridge (local API for the browser extension)

`WinWork.Core/BrowserBridge/` contains a small Kestrel API that the WorkOps browser extension
(`apps/browser-extension/`) uses to save and search links.

| File | Role |
|---|---|
| `BrowserBridgeRules.cs` | Pure rules: host, origin and key guards; URL normalisation; ranking; folder paths |
| `BrowserBridgeApi.cs` | Request logic over `ILinkService`, transport-agnostic and unit-tested with Moq |
| `BrowserBridgeService.cs` | Kestrel host (`IBrowserBridgeService`, singleton) mapping routes to `BrowserBridgeApi` |
| `BrowserBridgeSettings.cs` | Setting keys, port parsing, key generation, `ApplyAsync` (start/stop from settings), `GetAppearanceAsync` |
| `BrowserBridgeCsv.cs` | Pure CSV builder for the export (RFC 4180 quoting, CRLF, formula-injection guard, ISO UTC dates) |
| `BrowserBridgeAppearance.cs` | Pure mapping of WorkOps `Theme` / `BackgroundColor` / `BackgroundOpacity` to the extension's tint and text palette |

It is started in `App.xaml.cs` after the MCP server, stopped in `OnExit`, and configured in
**Settings → Advanced → Browser Extension** (`Views/SettingsWindow.BrowserExtension.cs`).

## Settings

| Key | Default |
|---|---|
| `BrowserBridge.Enabled` | `true` |
| `BrowserBridge.Port` | `5838` (valid range 1024–65535; anything else falls back to the default) |
| `BrowserBridge.ApiKey` | generated on first start (32 chars) |
| `BrowserBridge.DefaultFolder` | `Browser` (root-level folder, created on demand) |

## Request guards (in order)

1. `Host` must be `127.0.0.1`, `localhost` or `[::1]` (any port), otherwise **403**. This blocks
   DNS rebinding.
2. `Origin` must be absent or `chrome-extension://…`, otherwise **403**. This blocks web pages.
3. `OPTIONS` returns a CORS preflight response (**204**) echoing the extension origin, plus
   `Access-Control-Allow-Private-Network: true`.
4. Every `/api/*` route requires `Authorization: Bearer <key>` (compared in constant time),
   otherwise **401**.

The listener binds `IPAddress.Loopback` only, and request bodies are capped at 64 KB.

## Endpoints

All responses are camelCase JSON. Errors are `{ "error": "…" }` with status 400, 404 or 500;
500 responses never include exception details.

| Method & path | Auth | Response |
|---|---|---|
| `GET /health` | – | `{ service, version }` |
| `GET /api/v1/ping` | ✓ | `{ ok, service, version }` |
| `GET /api/v1/folders` | ✓ | `{ folders: [{ id, path }], defaultFolder }` (path like `Work / Dev`) |
| `GET /api/v1/links/search?q=&limit=` | ✓ | `{ results: [BridgeLink] }`, web links only; limit defaults to 12, max 50 |
| `GET /api/v1/links/recent?limit=` | ✓ | `{ results: [BridgeLink] }`, newest `CreatedAt` first (ties by id descending); http(s) WebUrl links only; limit defaults to 12 (also for non-positive values), max 50 |
| `GET /api/v1/links/lookup?url=` | ✓ | `{ link: BridgeLink \| null }`, matched on the normalised URL |
| `POST /api/v1/links` | ✓ | body `BridgeSaveRequest` → `{ link }` |
| `PUT /api/v1/links/{id}` | ✓ | body `BridgeSaveRequest` → `{ link }`; 404 if the id isn't a WebUrl link |
| `POST /api/v1/links/{id}/opened` | ✓ | `{ ok }`; calls `ILinkService.UpdateAccessInfoAsync` |
| `GET /api/v1/links/export` | ✓ | `{ fileName, count, csv }`; all http(s) WebUrl links. Columns: Name, URL, Description, Folder, Favorite, CreatedAt, UpdatedAt, LastOpenedAt, OpenCount |
| `GET /api/v1/appearance` | ✓ | `{ theme, background, palette, opacity }`: `theme` = WorkOps theme (`dark`/`light`/`auto`); `background` = `#RRGGBB` from `BackgroundColor` (alpha dropped) or `null`; `palette` = text palette with the better WCAG contrast on it; `opacity` = `BackgroundOpacity`, clamped to 10–100 percent (independent of color alpha) |

```jsonc
// BridgeLink
{ "id": 12, "name": "GitHub", "url": "https://github.com", "description": "",
  "folderId": 3, "folderPath": "Work / Dev", "isFavorite": true }

// BridgeSaveRequest
{ "name": "GitHub", "url": "https://github.com", "description": "…",
  "folderId": null,            // null → default "Browser" folder
  "isFavorite": false }
```

Validation: the URL must be absolute `http(s)`. Whitespace in the name and description is
collapsed, and they are clipped to 300 and 2000 characters. A blank name falls back to the host.
`folderId` must refer to an existing folder.

**Duplicate detection** (`NormalizeUrl`) ignores the scheme (http and https match), `www.`, the
default port, the fragment and a trailing slash. The query string is kept.

**Search ranking** (`RankWebLinks`): every whitespace-separated token must match. Each token takes
its best score: name prefix 40, name word-start 25, name substring 15, host 10, URL 6,
description 3, notes 1. Then +5 for a favourite and +2·ln(1+AccessCount). An empty query
returns favourites, then most-used, then most recently accessed.

Links are created and updated through `ILinkService`, so `IDataChangeNotifier` fires and open
windows refresh live.

## Gotcha: minimal-API routes with only `HttpContext`

`app.MapGet(path, (HttpContext ctx) => SomethingReturningTask<IResult>())` binds to the
`RequestDelegate` overload, so the `IResult` is silently discarded and the client gets an empty
200. `BrowserBridgeService.Handle` therefore calls `result.ExecuteAsync(ctx)` itself. The HTTP
tests (`BrowserBridgeServiceHttpTests`) cover this.

## Tests

- `tests/WinWork.Core.Tests/BrowserBridge/`: rules, API (Moq), settings, and real-socket HTTP
  tests on a free loopback port.
- `node --test apps/browser-extension/tests/*.test.js`: extension helpers and manifest/file-reference checks.
