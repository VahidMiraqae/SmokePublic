# SmokePublic-only code

SmokePublic (github VahidMiraqae/SmokePublic, branch `main`) is the public release of Smoke.
The items below exist only in SmokePublic. They are never ported to Smoke.

Paths are relative to the repo root.

## Update feature

Smoke (private) must NOT have this feature. Do not cherry-pick these into Smoke.

| What | Where |
|---|---|
| Update checker and installer | `Smoke/Services/AppUpdater.cs` |
| Update API (`GET /api/update`, `POST /api/update/install`) | `Smoke/Web/Controllers/UpdateController.cs` |
| Client calls `getUpdate`, `installUpdate` | `smoke-ui/src/api.js` (in the `smokeApi` object) |
| Update check when the app loads, and the update state it sets | `smoke-ui/src/components/Layout.jsx` (around line 50) |
| Update section in Settings (check, install button) | `smoke-ui/src/pages/Settings.jsx` (around lines 85-160) |

## Shared files

The shared files (`main.jsx`, `sections.js`, `LanAccess.cs`, `DataSync.cs`) have no SmokePublic-only lines.
Smoke-only lines in those files are listed in Smoke's `SMOKE-ONLY.md`; leave them out of any port.

## Rule for porting

- Commits that touch the paths above are not ported to Smoke. Port the rest.
- Commits made in Smoke that touch only Smoke-only paths (see Smoke's `SMOKE-ONLY.md`) are not ported here.
