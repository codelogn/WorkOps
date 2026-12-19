# Privacy Policy

**Last updated:** July 2026

This policy covers WinWork, the Windows desktop application published by Code Logn. It explains
what data WinWork accesses, stores, or transmits, and under what circumstances.

## Summary

WinWork is local-first by default. It does not include any bundled analytics, telemetry, or crash
reporting, and it does not run or operate any server that collects your data. Every feature that
does send data somewhere is opt-in and uses details you provide yourself.

## Data stored on your device

- Links, tasks, notes, whiteboards, spreadsheets, settings, and automation definitions are stored
  in a local SQLite database at `%APPDATA%\WinWork\workops.db`.
- Application logs are written to `%APPDATA%\WinWork\logs`.
- Local backups you create are saved to your own Documents folder and are never uploaded by the
  app itself.
- SSH and RDP credentials you save for Server/Terminal connections are stored using the **Windows
  Credential Manager** (a Windows-managed, per-user, encrypted store) — never in the database and
  never transmitted anywhere except to the host you're connecting to.
- **Browser extension bridge**: WinWork runs a small API on `127.0.0.1` (this computer only) so the
  optional WorkOps browser extension can save and search your links. It accepts requests only from
  this PC, never from ordinary websites, and only with a pairing key stored in your local settings.
  Page titles, URLs and descriptions you save go straight from your browser into your local
  database and nowhere else. You can turn it off in Settings → Advanced → Browser Extension.

## Data sent elsewhere — only if you turn a feature on

WinWork's default configuration ("Local Only" storage mode) never sends your data anywhere. The
following features are all opt-in, and each only transmits data when you've configured and enabled
it yourself:

- **Self-hosted sync** ("Remote Only" or "Local + Sync" mode): if you point WinWork at your own
  sync server and supply credentials, your data is sent to that server. WinWork's developer does
  not operate, and has no access to, any such server — it's entirely a server you choose and run.
  Sync credentials are stored in a local configuration file, not Credential Manager.
- **AI chat**: if you enable AI chat and supply your own OpenAI or Anthropic API key, your prompts
  and conversation content (and, when you use tool-calling, data drawn from your own links/tasks
  that you've allowed it to access) are sent directly to that provider using your key. WinWork's
  developer never sees this traffic. API keys are stored via Windows Credential Manager.
- **Automation actions**: if you build and enable a Webhook, Telegram, or Web Search automation
  step, that step makes an outbound request — to a webhook URL you specify, to `api.telegram.org`
  with a bot token you supply, or to a search engine with your query text — only when that specific
  automation runs.

## What WinWork does not do

- No advertising, and no sale or sharing of your data with third parties for their own purposes.
- No bundled analytics, telemetry, or crash-reporting SDKs.
- No account or sign-in is required to use WinWork's local-only functionality.
- Not directed at children under 13, and WinWork does not knowingly collect data from children.

## Your controls

- Storage mode (Local Only / Remote Only / Local + Sync), AI chat, and every automation action are
  all off or local-only by default and require explicit setup in Settings to enable.
- You can delete WinWork's local database, logs, and Credential Manager entries at any time by
  uninstalling the app or clearing them manually — see [Settings → Database](../user/USER_MANUAL.md) for
  the database location and backup/restore tools.

## Changes to this policy

This policy will be updated if WinWork's data handling changes in a future release. Check the
"Last updated" date above, or WinWork's [release history](../../README.md) for context.

## Contact

Questions about this policy or how WinWork handles data can be raised via
[GitHub Issues](https://github.com/codelogn/WinWork/issues) on this repository.

---

See also: [Security Policy](../../SECURITY.md) for how to report a vulnerability.
