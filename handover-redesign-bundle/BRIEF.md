# Smoke — Handover section: source bundle for redesign

Snapshot of the private Smoke repo (master @ 8ebcf23, 2026-12-21). Paths are repo-relative.
This bundle is a review copy for proposing a redesign — do not commit it back.
Sanitized: the machine-specific default paths in `HandoverSettings.cs` were replaced with the
placeholder names from Receive-Handover.ps1 (`MAIN_BACKEND_REPO`, `BACKEND_WORKTREES`,
`MAIN_FRONTEND_REPO`, `FRONTEND_WORKTREES`) before bundling; the real repo keeps its real defaults.

## What this section does

Smoke is a single-user Windows ops app (local web UI on port 5253: React frontend + .NET backend).
The **Handover** section automates the developer's ticket handover routine between a coding-agent
machine and the developer's PC:

1. The developer adds a **ticket key** (e.g. `SLWEB-13111`). Smoke fetches the orphan branch
   `handover/SQL-Handover-VahidMir` from the backend GitLab repo and reads `<KEY>/handover.json`,
   `<KEY>/apply.sql` and `<KEY>/README.md` **from origin via `git show`** — never from a worktree
   on disk. An unknown key is refused with the list of ticket folders the branch actually carries.
2. The manifest names a backend and/or frontend branch + full commit. Smoke resolves or creates a
   **git worktree** per layer at that exact commit (guarded: never destroys local work; resets only
   when the worktree is on the manifest branch and its HEAD came from a handover).
3. Smoke **publishes and runs** each layer, like the Hoster section (`dotnet publish` for the back
   end, npm build for the front end), each on its own port. Several tickets coexist as independent
   "hosts" (start / stop / republish / delete).
4. Optionally Smoke **applies** `<KEY>/apply.sql` to a local SQL Server database (idempotent
   script). It records the revision last applied (`sqlRevision` from the manifest; SHA-256 of
   apply.sql as fallback for older manifests) and shows "SQL changed — stop and Apply SQL" when
   the manifest is newer.
5. **Receive files** runs the developer's own configured copy of `Receive-Handover.ps1` (filled-in
   variables; never the copy on the branch): syncs the SVN trunk mirror with the ticket's SQL files
   and deletes files listed under `removed`. The script may ask questions; Smoke forwards each
   `[y/N]` prompt to the developer as Yes/No buttons and never answers for them.
6. Live progress streams over SSE (`/api/handover/stream`).

The upstream contract (what the coding agent produces) is fixed: handover.json with
ticket/backend/frontend/sqlRevision/removed, apply.sql, a README index, append-only handover
branch. Smoke never merges, opens merge requests, commits to SVN, or force-pushes that branch.

## Pain points driving the redesign (the user, 2026-12-21)

1. "The UI design is really hard to know what is going on." State, progress and next actions are
   not obvious at a glance.
2. "The bottom part where the details of the selected item is shown has no scroll, and when it gets
   long there is no way to see things and know if there is a new thing to do."
3. Too many manual steps. The wish: when the coding agent pushes a new handover, **one button**
   runs the whole chain automatically — refresh manifest, resolve worktrees, receive files,
   republish, apply SQL — so the routine is smooth.

## Constraints the redesign must preserve

- Manifest / apply.sql / README always read from origin (`git fetch` + `git show`), never from a
  worktree on disk.
- Unknown ticket key → refuse and list the available tickets.
- Worktree resolve/reset guards: never destroy local commits; reset only on the manifest branch
  with a handover-derived HEAD.
- SQL bookkeeping: the applied revision is stored next to the "SQL applied" time; a newer manifest
  revision must be surfaced ("stop and Apply SQL"); apply.sql runs from a Smoke-owned file, never
  from the repo working copy.
- Receive-Handover.ps1: the developer's configured copy only; the visible-question form is required
  (Windows PowerShell 5.1 never writes a `Read-Host` prompt argument to redirected stdout, so the
  script must `Write-Host` the question and then call bare `Read-Host`); questions are forwarded to
  the developer as Yes/No and never auto-answered; cancel kills the process (an abort, not an
  answer); it must never run while that ticket's host is running; success records time + handover
  commit + the script's summary line.
- A one-button flow must surface (not silently skip) any question the receive script asks, and keep
  Apply SQL's gating and bookkeeping.
- Handover is Smoke-only: excluded from the public export (SmokePublic).

## File map

Backend (C#, .NET minimal hosting):

| File | Role |
|---|---|
| `Smoke/Handover/Core/HandoverManager.cs` | Orchestration: add/refresh, worktree resolve, publish, run/stop hosts, apply SQL, receive runner with Q&A forwarding, SSE state. |
| `Smoke/Handover/Core/ReceiveScriptRules.cs` | Pure rules: prompt detection (visible form), copied-line parsing, placeholder settings detection, output pump. |
| `Smoke/Handover/Models/HandoverHost.cs` | Host state record (ticket, layers, ports, status, receive state, last-receive record, SQL-applied bookkeeping). |
| `Smoke/Handover/Models/HandoverSettings.cs` | Settings (repo/worktree paths, handover branch, receive script path, auto-receive) + the manifest model. |
| `Smoke/Handover/Services/HandoverStore.cs` | JSON persistence (`%APPDATA%\Smoke\Handover\settings.json`, `hosts.json`). |
| `Smoke/Web/Controllers/HandoverController.cs` | HTTP API (surface below). |
| `Smoke/Web/WebHost.cs` | Composition root: `HandoverManager` registered as a singleton (line 44); `StopAll` on shutdown (line 198). Included whole for wiring context. |
| `Smoke.Tests/HandoverReceiveRulesTests.cs` | Unit tests for the receive rules (output pump, prompt detection, placeholder detection). |

UI (React + Vite, `smoke-ui/`):

| File | Role |
|---|---|
| `smoke-ui/src/pages/Handover.jsx` | The whole section UI: ticket list, add dialog with origin preview, details pane, actions, Q&A dialog, settings. |
| `smoke-ui/src/api.js` | API client; `handoverApi` (lines 121–138) and `handoverStreamPath()` (line 593). Whole file included for conventions. |
| `smoke-ui/src/extras/registry.jsx` | Nav entry + route registration (Smoke-only extras). |
| `smoke-ui/src/index.css` | App-wide styles; the section uses `.detail-grid` / `.detail-label` (~line 479) and shared layout classes. |
| `smoke-ui/src/components/` | Shared components the page uses: PageShell, ListRow, ActionButtons, Dialog, StatusDot, Loading, Toast, DirectoryPicker. |
| `smoke-ui/src/lib/useThrottledLog.js` | Throttled log-polling hook. |

## API surface (current)

```
GET    /api/handover/state
PUT    /api/handover/settings
GET    /api/handover/preview?ticket=
GET    /api/handover/stream            (SSE)
POST   /api/handover/hosts             (add + run; body {ticket, applySql})
POST   /api/handover/hosts/{ticket}/republish
POST   /api/handover/hosts/{ticket}/stop
POST   /api/handover/hosts/{ticket}/apply-sql
POST   /api/handover/hosts/{ticket}/refresh
POST   /api/handover/hosts/{ticket}/receive
POST   /api/handover/hosts/{ticket}/receive/answer    (body {answer})
POST   /api/handover/hosts/{ticket}/receive/cancel
DELETE /api/handover/hosts/{ticket}
GET    /api/handover/hosts/{ticket}/log?part=
```

## Manifest (handover.json)

```json
{
  "ticket": "SLWEB-13111",
  "backend":  { "branch": "feature/...", "commit": "<full 40-char hash>" },
  "frontend": { "branch": "feature/...", "commit": "<full 40-char hash>" },
  "sqlRevision": 2,
  "removed": ["sp/dbo.Example.PRC"]
}
```

Layers are optional (a ticket may touch only one). `sqlRevision` is optional on older handovers
(SHA-256 fallback); `removed` is cumulative, trunk-relative, SVN mirror only. Older manifests may
carry 10-character commits (compare by prefix, reset to the full hash from `rev-parse`).