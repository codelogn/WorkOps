# WinWork Web Application

## Overview

The WinWork Web App is a React single-page application that provides browser-based access to the same data available in the WinWork desktop client. It also includes admin-only tools for user management, access log auditing, and live server monitoring.

```
┌───────────────────────────────────────────────────────────────────────┐
│  Browser (React 19 + Vite 7)                                         │
│  http://localhost:3000                                                │
│                                                                       │
│  ┌─────────────┐  ┌──────────────┐  ┌──────────────────────────────┐│
│  │  Auth Layer  │  │  User Pages  │  │  Admin Pages                 ││
│  │  (JWT + ctx) │  │  (CRUD views)│  │  (users, logs, monitoring)  ││
│  └──────┬──────┘  └──────┬───────┘  └──────────┬───────────────────┘│
│         │                │                      │                    │
│         └────────────────┴──────────────────────┘                    │
│                          │  axios (/api proxy)                       │
└──────────────────────────┼───────────────────────────────────────────┘
                           ▼
                  ┌──────────────────┐
                  │  Flask API :5000 │
                  │  15 blueprints   │
                  │  MySQL 8.0       │
                  └──────────────────┘
```

---

## Tech Stack

| Layer | Technology | Version |
|-------|-----------|---------|
| UI Framework | React | 19.x |
| Build Tool | Vite | 7.x |
| Routing | react-router-dom | 6.x |
| HTTP Client | axios | 1.x |
| Charts | recharts | 3.x |
| Icons | lucide-react | 0.575+ |
| Font | Inter (Google Fonts) | — |
| Theme | Custom dark theme (CSS) | — |

---

## Directory Structure

```
apps/web/frontend/
├── index.html                  # HTML shell (loads Inter font, root div)
├── vite.config.js              # Dev server port 3000, /api proxy → :5000
├── package.json                # Dependencies and scripts
└── src/
    ├── main.jsx                # Entry point (BrowserRouter + AuthProvider)
    ├── App.jsx                 # Route definitions (13 routes + catch-all)
    ├── index.css               # Global dark theme styles (~200 lines)
    ├── api/
    │   └── client.js           # Axios instance + JWT interceptors + API modules
    ├── contexts/
    │   └── AuthContext.jsx      # React context: user state, login/logout/refresh
    ├── components/
    │   ├── Layout.jsx           # Sidebar nav + <Outlet /> content area
    │   └── ProtectedRoute.jsx   # Route guard (auth check + optional admin)
    └── pages/
        ├── LoginPage.jsx        # Username/password login form
        ├── ProfilePage.jsx      # Account info + password change
        ├── DashboardPage.jsx    # User welcome + stat cards + recent links
        ├── LinksPage.jsx        # Full CRUD + search + pagination
        ├── TagsPage.jsx         # Tag cards + color picker + CRUD
        ├── AppsPage.jsx         # Apps table + CRUD modals
        ├── NotificationsPage.jsx # Notification list + mark read/delete
        ├── HotNavsPage.jsx      # HotNav CRUD + sort order
        ├── SettingsPage.jsx     # Key-value settings editor
        └── admin/
            ├── AdminDashboardPage.jsx   # Stats + charts (recharts)
            ├── AdminUsersPage.jsx       # User CRUD table + modals
            ├── AdminLogsPage.jsx        # Filterable paginated access logs
            └── AdminMonitoringPage.jsx  # Live CPU/memory/disk/DB metrics
```

---

## Authentication

### JWT Flow

1. User submits credentials on `/login`
2. `POST /api/auth/login` returns `access_token` (24h) + `refresh_token` (30d)
3. Tokens are stored in `localStorage`
4. Every API call attaches `Authorization: Bearer <access_token>` via axios interceptor
5. On 401 response, interceptor automatically attempts refresh using `refresh_token`
6. If refresh fails, user is redirected to `/login`

### AuthContext

`AuthContext.jsx` provides:

| Export | Type | Description |
|--------|------|-------------|
| `user` | object/null | Current user object from `/api/auth/me` |
| `loading` | boolean | True during initial auth check |
| `login(username, password)` | async fn | Stores tokens + fetches user |
| `logout()` | fn | Clears tokens + user state |
| `fetchUser()` | async fn | Re-fetches current user from API |

### ProtectedRoute

Wraps routes to enforce authentication. Supports an optional `requireAdmin` prop for admin-only pages. Redirects unauthenticated users to `/login`.

---

## Routing

| Path | Component | Auth | Description |
|------|-----------|------|-------------|
| `/login` | LoginPage | No | Login form |
| `/dashboard` | DashboardPage | User | Welcome + stat cards + recent links |
| `/links` | LinksPage | User | Link tree + type editors (incl. Server / Whiteboard / Spreadsheet) |
| `/whiteboards/:linkId` | WhiteboardPage | User | Full-screen Excalidraw editor (type 18); JWT save via API |
| `/spreadsheets/:linkId` | SpreadsheetPage | User | Full-screen grid editor (type 19); JWT save via API |
| `/tags` | TagsPage | User | Tag management with color picker |
| `/apps` | AppsPage | User | App management |
| `/notifications` | NotificationsPage | User | Notification list + mark read |
| `/hotnavs` | HotNavsPage | User | Quick navigation management |
| `/settings` | SettingsPage | User | Key-value settings |
| `/profile` | ProfilePage | User | Account info + password change |
| `/admin/dashboard` | AdminDashboardPage | Admin | Analytics with charts |
| `/admin/users` | AdminUsersPage | Admin | User CRUD |
| `/admin/logs` | AdminLogsPage | Admin | Access log viewer |
| `/admin/monitoring` | AdminMonitoringPage | Admin | Live server metrics |
| `*` | — | — | Redirects to `/dashboard` |

---

## API Client

Located at `src/api/client.js`. Exports a configured axios instance and 9 API modules:

| Module | Base Path | Operations |
|--------|-----------|------------|
| `authAPI` | `/api/auth` | login, register, refresh, me, changePassword |
| `linksAPI` | `/api/links` | list, get, create, update, delete, search |
| `tagsAPI` | `/api/tags` | list, get, create, update, delete |
| `appsAPI` | `/api/apps` | list, get, create, update, delete |
| `notificationsAPI` | `/api/notifications` | list, get, create, markRead, markAllRead, delete, unreadCount |
| `hotnavsAPI` | `/api/hotnavs` | list, get, create, update, delete |
| `settingsAPI` | `/api/settings` | list, get, set |
| `adminAPI` | `/api/admin` | listUsers, getUser, createUser, updateUser, deleteUser |
| `monitoringAPI` | `/api/monitoring` | accessLogs, accessLogsSummary, serverInfo, dashboard, userActivity |

### Proxy Configuration

In development, Vite proxies `/api` requests to the Flask backend:

```js
// vite.config.js
server: {
  port: 3000,
  proxy: {
    '/api': {
      target: 'http://localhost:5000',
      changeOrigin: true,
    },
  },
}
```

---

## Page Features

### User Pages

**DashboardPage** — Welcome message, 4 stat cards (links, tags, apps, unread notifications), list of 5 most recent links.

**LinksPage** — Hierarchical tree editor with type-specific fields for all desktop link types (including Slideshow, Event Automation, Server, Whiteboard, Spreadsheet). Folder Path supports open-with targets; ToDo uses `recurrence_rule_json`; Whiteboard opens `/whiteboards/:id`; Spreadsheet opens `/spreadsheets/:id`. Time (type 9) is legacy-only in the picker. Reminders create ToDo (type 10).

**WhiteboardPage** — Auth-protected full-screen host for the shared Excalidraw app (`public/whiteboard/`). Loads/saves `whiteboard_config_json` + `whiteboard_search_text` via `PUT /api/links/:id`. Desktop-only features (screen snip, AI, snapshots table) are stubbed.

**SpreadsheetPage** — Auth-protected full-screen grid editor (React, no iframe). Loads/saves `spreadsheet_config_json` + `spreadsheet_search_text` via `PUT /api/links/:id` using the same sparse `SpreadsheetConfig` JSON as desktop. Debounced autosave (~800ms). Multi-sheet tabs, keyboard navigation, copy/paste, CSV export.

**TagsPage** — Card-based layout with color borders, color picker in create/edit modal, link count badges, CRUD operations.

**AppsPage** — Table view with name, category, icon, status (active/inactive) badges. Create/edit/delete modals.

**NotificationsPage** — List view with unread count badge, type badges, read/unread visual distinction (opacity), "Mark All Read" button, individual mark-read and delete.

**HotNavsPage** — Item list with sort order, icon support, CRUD modals.

**SettingsPage** — Key-value pairs editor. Each setting has its own save button for individual updates.

**ProfilePage** — Displays username, role, and user ID. Includes password change form with current/new password fields.

### Admin Pages

**AdminDashboardPage** — Fetches from `/api/monitoring/dashboard` and `/api/monitoring/access-logs/summary`. Displays:
- 4 stat cards: Total Users, Content Items, 24h Requests, Error Rate
- Bar chart: requests per hour (recharts `BarChart`)
- Pie chart: requests by HTTP method (recharts `PieChart`)
- Top endpoints table
- Users overview table with role badges

**AdminUsersPage** — Full user CRUD table with create/edit modal (username, email, password, is_admin, is_active checkboxes), delete confirmation, role and status badges.

**AdminLogsPage** — Paginated (50/page) access log viewer with filters for HTTP method, path, status code, and user ID. Color-coded method and status badges.

**AdminMonitoringPage** — Live server metrics from `/api/monitoring/server-info`:
- 4 gauges: CPU %, Memory %, Disk %, Database connections
- Progress bars with dynamic coloring (green → yellow → red)
- System info table (platform, hostname, Python version, uptime)
- Process info (PID, threads, memory)
- Auto-refresh toggle (5-second interval)

---

## Backend Additions

Three new backend files were added to support the web app's admin features:

### AccessLog Model (`app/models/access_log.py`)

SQLAlchemy model that stores every API request for auditing.

| Column | Type | Description |
|--------|------|-------------|
| id | int (PK) | Auto-increment |
| user_id | int (FK→users) | Authenticated user (nullable) |
| username | string(100) | Username at time of request |
| method | string(10) | HTTP method |
| path | string(500) | Request path |
| status_code | int | Response HTTP status |
| ip_address | string(50) | Client IP |
| user_agent | string(500) | Browser/client user agent |
| request_size | int | Request content length |
| response_size | int | Response content length |
| duration_ms | float | Request processing time (ms) |
| created_at | datetime | Timestamp (indexed) |

Indexes: `user_id`, `created_at`, composite `(user_id, created_at)`, `path`.

### Request Logging Middleware (`app/middleware.py`)

`init_access_logging(app)` registers `before_request` / `after_request` hooks on the Flask app:
- Captures request start time, extracts JWT identity (optional)
- After response, creates an `AccessLog` record with full request/response metadata
- Skips `/api/health` and `/static` paths to reduce noise

### Monitoring Endpoints (`app/routes/monitoring.py`)

All endpoints require admin JWT claims (`is_admin: true`).

| Method | Endpoint | Description |
|--------|----------|-------------|
| `GET` | `/api/monitoring/access-logs` | Paginated logs with filters (user_id, method, path, status, since) |
| `GET` | `/api/monitoring/access-logs/summary` | Aggregated stats: total requests, by method/status, top paths, top users, avg response time, error rate, hourly buckets |
| `GET` | `/api/monitoring/server-info` | System metrics via psutil: CPU, memory, disk, DB connections, DB size, process info |
| `GET` | `/api/monitoring/dashboard` | Admin overview: user stats, content counts, activity stats, sync stats, per-user breakdowns |
| `GET` | `/api/monitoring/user-activity/<user_id>` | Per-user access log (paginated) + 24h request count |

**Dependency**: `psutil==6.1.1` was added to `requirements.txt`.

---

## UI Theme

The app uses a custom dark theme defined in `index.css`:

- **Background**: `#0f0f23` (deep dark blue)
- **Sidebar**: `#1a1a2e` (240px fixed width)
- **Cards**: `#16213e` with `#0f3460` border
- **Accent**: `#e94560` (coral red for active states, buttons)
- **Text**: `#e0e0e0` primary, `#a0a0b0` secondary
- **Font**: Inter (Google Fonts), system-ui fallback
- **Responsive**: Sidebar collapses on screens < 768px

---

## Development

### Prerequisites

- **Node.js** 18+ and npm
- **Python** 3.12+
- **Docker** (for MySQL)

### Quick Start

```bash
# 1. Start MySQL
cd apps/web
docker-compose up -d db

# 2. Start Flask API
pip install -r requirements.txt
python wsgi.py
# → API running on http://localhost:5000

# 3. Start React dev server
cd frontend
npm install
npm run dev
# → App running on http://localhost:3000
```

Or use the convenience scripts:

```powershell
# PowerShell
.\dev-remote-app.ps1
```

```bash
# Bash / macOS / Linux
./dev-remote-app.sh
```

### Build for Production

```bash
cd apps/web/frontend
npm run build
```

Output goes to `apps/web/frontend/dist/` — can be served by Flask or nginx.

### Available npm Scripts

| Script | Command | Description |
|--------|---------|-------------|
| `dev` | `vite` | Start dev server on port 3000 |
| `build` | `vite build` | Production build to `dist/` |
| `preview` | `vite preview` | Preview production build locally |
| `lint` | `eslint .` | Run ESLint |

---

## Feature Parity with Desktop

The web app mirrors the WinWork desktop client's data views:

| Feature | Desktop (WPF) | Web (React) |
|---------|--------------|-------------|
| Links management | ✅ | ✅ |
| Tags with colors | ✅ | ✅ |
| Apps management | ✅ | ✅ |
| Notifications | ✅ | ✅ |
| HotNav shortcuts | ✅ | ✅ |
| Settings | ✅ | ✅ |
| User profile | ✅ | ✅ |
| Dashboard | ✅ | ✅ |
| Admin: Users | — | ✅ |
| Admin: Access Logs | — | ✅ |
| Admin: Monitoring | — | ✅ |
| Admin: Dashboard | — | ✅ |
| Sync (local ↔ remote) | ✅ | — (web uses API directly) |
| Offline mode | ✅ | — |
| Taskbar integration | ✅ | — |
