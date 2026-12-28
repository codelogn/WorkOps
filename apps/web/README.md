# WinWork Backend API

Flask REST API backend for WinWork, providing remote data storage and multi-user support via MySQL.

## Architecture

- **Flask 3.1** — REST API framework
- **MySQL 8.0** — Persistent database (Docker container)
- **Flask-JWT-Extended** — JWT authentication (24h access / 30d refresh tokens)
- **Docker Compose** — Orchestrates API + MySQL containers
- **Gunicorn** — Production WSGI server (4 workers)

## Quick Start

### 1. Configure Environment

```bash
cp .env.example .env
# Edit .env — set SECRET_KEY, JWT_SECRET_KEY, MYSQL_PASSWORD, ADMIN_PASSWORD
```

### 2. Start Services

```bash
docker-compose up -d --build
```

This starts:
- **MySQL** on port `3307` (mapped from container port `3306`)
- **Flask API** on port `5000`

The API automatically creates all database tables and seeds a default admin user on first startup.

### 3. Verify

```bash
curl http://localhost:5000/api/health
# {"status": "healthy", "version": "1.0.0"}
```

### 4. Login

```bash
curl -X POST http://localhost:5000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username": "admin", "password": "<your ADMIN_PASSWORD>"}'
```

Returns `access_token` and `refresh_token`.

## Environment Variables

| Variable | Description | Default |
|---|---|---|
| `SECRET_KEY` | Flask secret key | `change-me-in-production` |
| `JWT_SECRET_KEY` | JWT signing key | `change-jwt-secret-in-production` |
| `DATABASE_URL` | MySQL connection string | Auto-built from MySQL vars |
| `MYSQL_ROOT_PASSWORD` | MySQL root password | `winwork_root_pass` |
| `MYSQL_DATABASE` | Database name | `winwork` |
| `MYSQL_USER` | App database user | `winwork_user` |
| `MYSQL_PASSWORD` | App database password | `winwork_pass` |
| `ADMIN_USERNAME` | Default admin username | `admin` |
| `ADMIN_PASSWORD` | Default admin password | `admin123` |
| `FLASK_ENV` | Environment | `production` |

## API Endpoints

All data endpoints require JWT authentication via `Authorization: Bearer <token>` header.

### Authentication

| Method | Endpoint | Auth | Description |
|---|---|---|---|
| `POST` | `/api/auth/login` | No | Login, returns JWT tokens |
| `POST` | `/api/auth/refresh` | Refresh token | Refresh access token |
| `GET/POST` | `/api/auth/test-connection` | No | Connectivity check (POST validates credentials) |
| `POST` | `/api/auth/change-password` | Yes | Change password |

### Admin

| Method | Endpoint | Auth | Description |
|---|---|---|---|
| `GET` | `/api/admin/users` | Admin | List all users |
| `POST` | `/api/admin/users` | Admin | Create a new user |
| `PUT` | `/api/admin/users/<id>` | Admin | Update user |
| `DELETE` | `/api/admin/users/<id>` | Admin | Delete user |

### Health

| Method | Endpoint | Auth | Description |
|---|---|---|---|
| `GET` | `/api/health` | No | Health check with DB status |

### Links

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/links` | List all links (supports `?search=`, `?parent_id=`, `?link_type=`, `?is_hotclick=`, `?has_reminder=`) |
| `GET` | `/api/links/tree` | Hierarchical tree |
| `POST` | `/api/links` | Create link |
| `GET` | `/api/links/<id>` | Get link |
| `PUT` | `/api/links/<id>` | Update link (includes newer fields below) |
| `DELETE` | `/api/links/<id>` | Delete link |

Link payloads include parity fields used by desktop sync and the web UI:

`folder_open_targets`, `sticky_note_pinned`, `server_config_json`, `whiteboard_config_json`, `whiteboard_search_text`, `spreadsheet_config_json`, `spreadsheet_search_text`, `recurrence_rule_json`, plus existing sticky/slideshow/terminals/web-service JSON columns.

**Schema upgrade (existing MySQL):** run `init-db/add_link_type_parity_columns.sql`.

**Web whiteboard:** open `/whiteboards/<linkId>` in the React app (auth required). Rebuild embed assets with `.\scripts\build-web-whiteboard.ps1` after changing `whiteboard-app`.

**Web spreadsheet:** open `/spreadsheets/<linkId>` (auth required), or use **Open spreadsheet** on Links / Hotclicks. Saves the same `spreadsheet_config_json` shape as desktop via `PUT /api/links/:id`.

### Tags

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/tags` | List all tags |
| `POST` | `/api/tags` | Create tag |
| `PUT` | `/api/tags/<id>` | Update tag |
| `DELETE` | `/api/tags/<id>` | Delete tag |
| `GET` | `/api/tags/<id>/links` | Get links for a tag |

### Settings

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/settings` | Get all settings |
| `GET` | `/api/settings/<key>` | Get setting by key |
| `PUT` | `/api/settings/<key>` | Set/update setting |
| `DELETE` | `/api/settings/<key>` | Delete setting |

### Notifications

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/notifications` | List notifications (`?unread_only=true`) |
| `POST` | `/api/notifications` | Create notification |
| `PUT` | `/api/notifications/<id>/read` | Mark as read |
| `PUT` | `/api/notifications/read-all` | Mark all as read |
| `DELETE` | `/api/notifications/<id>` | Delete notification |

### Hot Navigation

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/hotnav` | Get all hot nav items |
| `POST` | `/api/hotnav` | Create hot nav item |
| `PUT` | `/api/hotnav/<id>` | Update hot nav item |
| `DELETE` | `/api/hotnav/<id>` | Delete hot nav item |

### Apps

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/apps` | List apps (`?menu_only=true`, `?service_only=true`) |
| `POST` | `/api/apps` | Create app |
| `GET` | `/api/apps/<id>` | Get app (includes steps & triggers) |
| `PUT` | `/api/apps/<id>` | Update app |
| `DELETE` | `/api/apps/<id>` | Delete app |
| `GET` | `/api/apps/<id>/versions` | Get app versions |
| `POST` | `/api/apps/<id>/publish` | Publish app version |
| `POST` | `/api/apps/<id>/restore/<ver>` | Restore to version |
| `GET` | `/api/apps/<id>/executions` | Get execution history |
| `POST` | `/api/apps/<id>/executions` | Create execution log |
| `GET` | `/api/apps/<id>/execution-bundle` | Get full execution data for local execution |

### App Steps

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/app-steps?app_id=N` | List steps for an app |
| `POST` | `/api/app-steps` | Create step |
| `GET` | `/api/app-steps/<id>` | Get step |
| `PUT` | `/api/app-steps/<id>` | Update step |
| `DELETE` | `/api/app-steps/<id>` | Delete step |
| `PUT` | `/api/app-steps/reorder` | Reorder steps |
| `GET` | `/api/app-steps/<id>/connections` | Get step connections |
| `POST` | `/api/app-steps/connections` | Create connection |
| `DELETE` | `/api/app-steps/connections/<id>` | Delete connection |

### App Triggers

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/app-triggers?app_id=N` | List triggers for an app |
| `POST` | `/api/app-triggers` | Create trigger |
| `GET` | `/api/app-triggers/<id>` | Get trigger |
| `PUT` | `/api/app-triggers/<id>` | Update trigger |
| `DELETE` | `/api/app-triggers/<id>` | Delete trigger |

### Component Types

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/component-types` | List all types (`?category=`, `?built_in_only=true`) |
| `POST` | `/api/component-types` | Create type |
| `GET` | `/api/component-types/<id>` | Get type |
| `PUT` | `/api/component-types/<id>` | Update type |
| `DELETE` | `/api/component-types/<id>` | Delete type |
| `GET` | `/api/component-types/<id>/instances` | List instances for type |

### Component Instances

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/component-instances` | List instances (`?component_type_id=N`) |
| `POST` | `/api/component-instances` | Create instance |
| `GET` | `/api/component-instances/<id>` | Get instance |
| `PUT` | `/api/component-instances/<id>` | Update instance |
| `DELETE` | `/api/component-instances/<id>` | Delete instance |
| `GET` | `/api/component-instances/<id>/versions` | Version history |

### Monitoring (Admin Only)

| Method | Endpoint | Description |
|---|---|---|
| `GET` | `/api/monitoring/access-logs` | Paginated access logs with filters |
| `GET` | `/api/monitoring/access-logs/summary` | Aggregated request stats and charts data |
| `GET` | `/api/monitoring/server-info` | Live CPU, memory, disk, DB metrics |
| `GET` | `/api/monitoring/dashboard` | Admin overview (users, content, activity) |
| `GET` | `/api/monitoring/user-activity/<id>` | Per-user access log and request count |

### Sync

| Method | Endpoint | Description |
|---|---|---|
| `POST` | `/api/sync/lock` | Start syncing. Names the library and the protocol (2) |
| `POST` | `/api/sync/push` | Push local changes to server |
| `POST` | `/api/sync/pull` | Pull server changes since version |
| `GET` | `/api/sync/status` | Get sync status (latest versions per entity) |

## Multi-User Design

- Every data table includes a `user_id` foreign key
- All queries are scoped to the authenticated user's ID
- Complete data isolation — users cannot see each other's data
- Admin users can manage other users via `/api/admin/` endpoints
- No self-registration — admin creates all accounts

## Sync Model

The server gives every item one identity (its id here) and a version from one counter per user. Any write moves the
version, from a PC or from the web page. It also remembers which of a PC's own numbers stands for which item, so two PCs
can use the same number. The tables are `sync_libraries`, `sync_items` and `sync_client_items`.

A PC syncs by:
1. **Lock**: one PC at a time. The answer names the library; when that changes, everything was replaced and the PC starts over.
2. **Push**: its changes, each with the version it was based on. An older version is a conflict, and nothing is written.
3. **Pull**: everything newer than what it has.

Details are in [the sync notes](../../docs/dev/SYNC_TECHNICAL.md).

## Updating the server

Back up the database first:

```bash
cd apps/web
docker-compose exec -T db sh -c 'mysqldump -uroot -p$MYSQL_ROOT_PASSWORD $MYSQL_DATABASE > /tmp/winwork-backup.sql'
docker cp winwork-mysql:/tmp/winwork-backup.sql .
git pull
docker-compose up -d --build
```

New tables are created at the start; existing ones aren't changed. **To protocol 2** (2026-12-29): apps from before it get
status 426 with a text for the person, and keep their changes until they are updated. When the first updated PC syncs, the
server tidies what the older version left: items of one PC that were stored twice become one, and folders that were
stored by a PC's own number are corrected. To go back to the older version, restore the backup.

## Desktop Client Configuration

In WorkOps on Windows, go to **Settings → Data & Storage → Remote API**:

1. Enter the **API Server URL** (e.g., `http://localhost:5000`), **Username** and **Password**
2. Click **Test Connection**, then **Save Connection**
3. Set **Active storage mode** to **Local + Sync (Hybrid)** and restart WorkOps

The full steps, including the first upload, are in the [remote server guide](../../docs/user/SYNC_USER_GUIDE.md).

## Development

### Run Without Docker

```bash
pip install -r requirements.txt
export FLASK_ENV=development
export DATABASE_URL=mysql+pymysql://user:pass@localhost/winwork
python -m flask run --port 5000
```

### Tests

```bash
pip install -r requirements.txt
python -m unittest discover -s tests

# Two real desktop libraries through this server (needs the .NET SDK), from the repository root:
WORKOPS_TEST_PYTHON=python dotnet test tests/WinWork.Portable.Tests/WinWork.Portable.Tests.csproj --filter "FullyQualifiedName~RemoteServerTests"
```

They use SQLite. Set `WORKOPS_TEST_DATABASE_URL` to an **empty** MySQL database for the second ones; everything in it is deleted.

### React Web App

See [docs/dev/WEB_APP.md](../../docs/dev/WEB_APP.md) for full web frontend documentation.

```bash
cd frontend
npm install
npm run dev     # Dev server on http://localhost:3000
npm run build   # Production build to dist/
```

### Dev Startup Scripts

Start all services (MySQL + Flask + React) with a single command:

```powershell
# PowerShell
.\dev-remote-app.ps1
```

```bash
# Bash
./dev-remote-app.sh
```

### Database Migrations

```bash
flask db init      # First time only
flask db migrate   # Generate migration
flask db upgrade   # Apply migration
```

### Logs

Container logs:
```bash
docker-compose logs -f api
docker-compose logs -f mysql
```

### Stop Services

```bash
docker-compose down          # Stop containers
docker-compose down -v       # Stop + delete data volumes
```
