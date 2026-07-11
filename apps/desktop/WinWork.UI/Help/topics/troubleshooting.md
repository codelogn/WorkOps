# Troubleshooting & error codes

When something goes wrong during install or startup, WinWork shows a **WW-####** error code.

## Open logs

- From an error dialog: **Open debug logs**
- Or open the latest startup log: [Open startup log](winwork:action/open-startup-log)

Logs live under `%AppData%\\WinWork\\logs\\startup\\` (`latest.log` and per-session files).

## Error code catalog

| Code | Name | Meaning |
|------|------|---------|
| WW-1001 | INSTALL_INCOMPLETE | Bundled assets missing (e.g. wwwroot, WebView2 bootstrapper) |
| WW-1002 | WEBVIEW2_MISSING_INSTALLER | WebView2 installer not found next to the app |
| WW-1003 | WEBVIEW2_INSTALL_FAILED | Automatic WebView2 install failed |
| WW-2001 | DB_INTEGRITY | Database integrity check failed; upgrade blocked |
| WW-2002 | DB_SCHEMA | Schema upgrade step(s) failed |
| WW-2003 | DB_BACKUP | Pre-upgrade backup could not be created |
| WW-2004 | DB_INIT | Database initialization failed |
| WW-3001 | STARTUP_HOST | Host / DI services failed to start |
| WW-3002 | STARTUP_SERVICE_CONFIG | Service configuration failed |
| WW-3003 | STARTUP_FALLBACK | Local-Only fallback after remote failure also failed |
| WW-3004 | STARTUP_GENERIC | Unhandled startup failure |

## What to try

1. Re-extract the release zip or re-run `run_and_publish.ps1` for incomplete installs
2. Install [WebView2 Runtime](https://go.microsoft.com/fwlink/p/?LinkId=2124703) if App Designer / Whiteboard need it
3. Restore from `Documents\\WinWork\\Backups` for database problems
4. Copy the error dialog text (includes the WW code) when asking for help

## Related

- [Settings](winwork:topic/settings)
- [Getting started](winwork:topic/getting-started)
