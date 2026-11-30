# AShort backlog

Issues and feature ideas to do later. Add an item when asked to save something "for later".

Format: `- [ ] Title: short description (added YYYY-MM-DD)`. Mark `- [x]` when done.

## Features

- [ ] More Home widgets: Usage, Time, Todos and Snippets are on Home; consider Clocks, Notes or Clipboard if they prove useful there (added 2026-11-24)
- [ ] Downloader section: a download manager like Internet Download Manager, with queued and segmented downloads, pause/resume, and a list of progress per file (added 2026-11-28)
- [ ] Top bar integration: make the whole AShort work more with the top bar, and give the top bar icons of different shapes to indicate different kinds of status and notices about AShort (added 2026-11-28)
- [x] Git section: list the files changed in the current branch compared with its base branch, including added, modified, deleted, renamed and untracked files (added 2026-11-28)
- [x] Git section tabs: add tabs to the Git section. The first tab is fixed and cannot be closed and shows the commits of the selected branch. Double-clicking an item in the Changes section opens a new tab that shows that change (diff) (added 2026-11-28)
- [x] Git section Changes panel with two tabs: one fixed tab for the changes of the current branch, and one tab for the changes of the currently selected commit (added 2026-11-28)

## Issues

- [x] Usage page does not reload values written by the Claude usage report endpoint while it is open; reopen the page to see them (added 2026-11-24)

## Performance and cleanup (from the 2026-11-30 review)

- [x] Untracked file diffs: `GitManager.DescribeUntracked` read each untracked file fully twice. Now one streamed pass for binary detection and line count. The size cap is not added yet (added 2026-11-30)
- [x] Git diff patch: `GitManager` diff path runs up to four git processes and fetches old and new content before the `tooLarge` check. Check size first and fetch content in one `cat-file --batch` session (added 2026-11-30)
- [x] Cmd retry: `Svm.Common/WinCmd/Cmd.RunWithRetry` retries non-zero exits and sleeps 100 ms on the calling thread. Retry only on timeout, and use an async delay where the caller is async (added 2026-11-30)
- [x] Hoster SSE channel: `HosterController` uses an unbounded channel for process output, so a stalled client grows memory without limit. Use a bounded channel with DropOldest or coalesce state events (added 2026-11-30)
- [x] Share listing: `ShareController.Describe` walks the whole share tree and stats every file on each list request. Store size and count on the share, or cache until the folder changes (added 2026-11-30)
- [x] Startup weight: Engineering tabs and the Meriam Calculator (mathjs, nerdamer) load eagerly. Lazy-load each tab and the Calculator with React.lazy (added 2026-11-30). Already lazy in `main.jsx`
- [x] Prayer time duplication: `ashort-ui/src/lib/prayerTimes.js` repeated the solar code in `AShort/Data/PrayerTimes.cs`. The Prayer page now gets times from `/api/prayer/day` (`Web/Controllers/PrayerController.cs`), and the JS solar code is removed (added 2026-11-30)
- [ ] Focus and visibility refresh: Git, Jira and Usage now share `useVisibilityRefresh`. Still open: a shared async-load hook for their load effects (added 2026-11-30)
- [ ] JSON load-or-default: `JsonFile.LoadOrDefault<T>` now exists (System.Text.Json and a parse-delegate overload for Newtonsoft) and 9 stores use it. Still open: `ToastStore`, `ClipboardRules`, `DataStores` and `UsageController` keep their own handling (added 2026-11-30)
- [x] Worktree cache: `GitManager` keeps a RepoState per worktree until the repo is closed. Cap it or prune against `git worktree list` (added 2026-11-30)
- [x] Store scans: `KvStore.All` re-parses every file under a global lock, and `Get` hashes full text on each call in `DataStores.cs`. Keep an in-memory map (added 2026-11-30)
- [x] Static dictionaries: `PrayerIndicators` (Shown, Announced) and `UsageIndicators` (Shown) never prune old keys. Drop keys from earlier days (added 2026-11-30). Already handled: Announced is pruned daily and Shown follows the active keys
- [x] MyCacher: `GetOrCreatePersist` and `GetOrCreate` duplicate expiry and refresh logic, and the static cache has no eviction. Share the helpers and check callers first (added 2026-11-30)
- [x] Small Git duplicates: commit-id shortening, path-combine and repo-not-found guard extracted to helpers in `GitManager` (added 2026-11-30)
- [x] Unmount leaks: `Hoster.jsx` setTimeout in setPortStatus is never cleared, and `Git.jsx` resize listeners are removed only on mouseup. Clean both up in effect cleanup (added 2026-11-30)
- [x] Per-request HttpClient: `TimeTrackerController` now uses one shared client. Each login clears the site's cookies first, so a stale session cannot skip the login (added 2026-11-30)
