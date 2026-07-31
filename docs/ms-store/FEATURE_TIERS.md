# WorkOps Free vs. Pro — Proposed Feature Split

**Status: draft for your review.** This is a starting proposal grounded in WorkOps's actual
current feature set, not a decision — adjust the placement of anything that doesn't match your
own read of what's "basic" vs. "power user." The [Feature Flags plan](FEATURE_FLAGS.md) is written
so that moving a feature between tiers later is a one-line config change, not a re-architecture, so
getting this exactly right on the first pass matters less than it might seem.

---

## Distribution approach

Two ways to sell a Pro tier through the Microsoft Store:

| Approach | How it works | Trade-offs |
|---|---|---|
| **Two separate listings** (recommended) | "WorkOps" (free) and "WorkOps Pro" (paid) as two distinct Partner Center app reservations, two distinct package identities, built from the same codebase with an edition flag baked in at publish time | Simpler Store mechanics (no in-app purchase API), matches what you described wanting; costs two listings to maintain (two sets of screenshots/descriptions to keep in sync, two update cadences) |
| **One listing + in-app purchase** | Single "WorkOps" listing; Pro features unlock via a Store-managed Add-on purchase, checked at runtime through the Store's licensing API | One listing to maintain long-term; more integration work up front (Store IAP APIs, entitlement checks, restore-purchase flow); harder to browse "what do I get for free" up front on the Store page |

The rest of this document (and the Feature Flags plan) assumes **two separate listings**, since
that's what you asked for — the mechanism underneath would work for either approach if you change
your mind later.

**Naming:** "WinWork" turned out to be taken in the Store, so the app is now branded **WorkOps**
for the Store-facing name — "WorkOps" (free) / "WorkOps Pro" (paid) is the pairing assumed
throughout this doc. The underlying code, solution, and package identities keep the WinWork name
internally (see the [Roadmap](ROADMAP.md)); only what users see changes. Still worth double-checking
"WorkOps" itself is available before reserving it in Partner Center.

---

## Tiering principle

The split below follows one rule: **anything a typical Windows user opens WorkOps for on day one
stays free and complete — no artificial caps on link counts, todo items, or notes.** What's gated
is the stuff that's clearly aimed at power users, developers, IT admins, or people who want
multi-device sync — plus a couple of purely cosmetic extras. Nothing "basic" is crippled to create
upgrade pressure; the Pro features are additive capability, not restored functionality.

This also happens to line up well with engineering reality: the gated features are exactly the
newer, more complex, more failure-prone parts of the app (Terminal Workspaces, the automation
engine, sync) — the same features most worth an [Experimental flag](FEATURE_FLAGS.md) while
they're still hardening. Pro-gating and maturity-gating end up using the same mechanism for a
reason.

---

## Free tier — "WorkOps"

The complete daily-driver: organize, launch, and track things, entirely on one device.

- **Links system**, unlimited: Web URL, File, Folder, Application, Notes, Sticky Note, basic
  single-profile Terminal, WebView, Slideshow.
- **ToDo lists**, including bulk edit (bulk status/priority/tag/due-date updates).
- **Whiteboard** (Excalidraw-style canvas) — drawing, shapes, snips, templates. AI diagram/summary
  generation is Pro (see below); the canvas itself is not.
- **Spreadsheet** — Excel-like grid, multiple sheet tabs, in-app editing and find/filter. XLSX/PDF
  export is Pro.
- **Search** — tree search, global search (desktop/Control Bar/dock), spreadsheet cell search.
- **Desktop widgets** — search widget, edge dock, dock bar, widget control bar.
- **System tray, launch at startup, Explorer right-click integration.**
- **One global hotkey.** (Pro: unlimited.)
- **Local-only storage** — SQLite on-device, manual backup/restore to your own Documents folder.
- **Notifications** (local, in-app).

## Pro tier — "WorkOps Pro"

Everything in Free, plus:

- **Terminal Workspaces** — the multi-tab tabbed workspace: multiple profiles per workspace, SSH
  sessions, split panes, Mac-style color schemes/fonts/cursor styles, background transparency,
  same-directory new tabs. (Free keeps a single basic local-shell Terminal link — one shell, one
  tab, no workspace shell around it.)
- **Servers** — saved SSH/RDP connections with credential storage and auto-login.
- **Apps Management** (workflow automation) — the drag-and-drop designer, all 48 components,
  cron/startup/hotkey triggers, execution history.
- **Automation actions** that depend on the above: Webhook, Telegram, Web Search, HTTP Request,
  MCP tool client.
- **AI features** — AI chat (bring-your-own OpenAI/Anthropic key) and Whiteboard AI
  diagram/summary generation. (BYO-key means no ongoing API cost to you either way; gating it is
  about market positioning and support scope, not covering a cost — reconsider this one if that
  framing doesn't sit right.)
- **Sync** — Remote Only and Local + Sync (hybrid) storage modes, for using WorkOps across more
  than one device. (Free stays Local Only — genuinely complete on a single machine, just not
  multi-device.)
- **Spreadsheet/Whiteboard export** — XLSX and PDF export.
- **Unlimited global hotkeys.**
- **Scheduled/automatic backups.** (Free keeps manual backup/restore.)
- **Cosmetic extras** — animated window lighting effects (breathing glow, rotating rainbow),
  additional color schemes/themes beyond the Terminal Workspace defaults.
- Implicitly, once there's a paid tier: priority support and early access to new features.

---

## Open questions for you

1. **AI features in Pro** — since they're BYO-key, does gating them still make sense to you, or
   should AI chat/diagramming be free (with only the heavier engine — Apps Management automation —
   as the paid differentiator)?
2. **Servers vs. Terminal Workspaces** — bundled together above since they're both
   connection-management features aimed at the same audience; fine to split them if you want
   Server connections available free (e.g., if you see it as closer to "basic" than the terminal
   workspace machinery).
3. **Pricing** — not proposed here since it's a business call, not a technical one. For reference,
   comparable Windows utility/pro-tier apps on the Store commonly land somewhere in the
   $4.99–$19.99 one-time range, or $1.99–$4.99/month for something with an ongoing sync
   component — a data point, not a recommendation.
4. **Trial** — worth deciding whether WorkOps Pro offers a time-limited full trial, or whether
   "download Free first, see if you outgrow it" is trial enough on its own.
