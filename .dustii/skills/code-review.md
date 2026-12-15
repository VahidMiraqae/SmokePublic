---
name: code-review
description: Use whenever the user asks to review, inspect or audit code or a pull request. Read-only findings with severity and confidence labels, the engineering pillars of this repo, and a review checklist (Vault secrets, shared state, honest errors, server-true UI claims, tests for decision logic).
source: agent
---
# Code Review

Read and follow this whenever a review is asked for - a pull request, a branch, a file, "review this".

## Non-intrusive review rule
- On any "review", "inspect" or "audit" request: never modify, refactor, or commit code without explicit permission. Deliver structured findings and recommendations first, and wait for the user.
- Posting anything visible to other people (a PR comment, a review, an approval, a status change) is also an action: draft it, show it, send it only after the user confirms.
- When the PR author is the one asking for the review, skip "notify the author" steps: report the findings and ask what to do with them.
- Git tidiness is never reviewed: commit count, commit-message style, branch names, PR titles. A finding about any of them is noise.

## Review workflow
1. **Read the intent first.** Read the PR description, the relevant notes in `BACKLOG.md` and the project memory. A change that looks wrong in isolation is often exactly its purpose.
2. **Get the real diff.** The local checkout is often not on the reviewed branch, so new files may not exist locally. Use `gh pr view <n>`, `gh pr diff <n>` or `git diff origin/main...<branch>` instead of the working tree.
3. **Read the existing discussion** so a point is not made twice.
4. **Review the code**: correctness first (logic, nulls, threads, edge cases), then the pillars below, then the checklist.
5. **Report** with the severity and confidence labels below, then stop. A review changes nothing.

## Severity classification (required on every finding)
Critical -> High -> Medium -> Low -> Info
- **Critical:** a secret leaked (a password in a settings JSON, in an API response, in a log, in a committed file), data loss, a crash a user can reach.
- **High:** wrong behaviour on the path users actually take: logic errors, races, a page claiming something the server did not do.
- **Medium:** silent error swallowing, configuration desync, untested new decision logic, shared mutable state reached without its lock.
- **Low:** edge-case slips, redundant work on hot paths, small UI gaps (a button not disabled while its request runs).
- **Info:** readability, taste, a missing checklist item. Never phrase an Info item as a defect.

## Confidence label (required on every finding)
- **Confirmed:** reproduced by running something (a build, a test, a live read-only call, an API query). Say what was run.
- **From reading:** derived from the code only. Say so; do not present it as proven.
- **Unconfirmed:** plausible but needs a check; name the check.

State at the top of every report whether `dotnet build` and `dotnet test` were run. If they were not, the pass/fail state of the tests is unknown, even when the PR text reports a count.

## Measure before you flag
Before flagging a convention violation or introducing an unusual pattern, grep this repository for it and quote the count. The repository's own convention wins over any outside style, and a pattern that appears once is more likely a mistake than a convention. Never assume a rule that the code does not show.

## Engineering pillars (what the code is judged against)
- **Small and single-purpose:** cohesive classes, short methods, intention-revealing names, early-return guards, no magic values.
- **One top-level type per file** - class, record or enum. Small request and result types are no exception.
- **Write like the surrounding code.** Read a neighbouring file first and copy its idiom, naming and comment density. Do not import a style this repository does not use.
- **Comments: default to none.** Write one only for a non-obvious *why* (a hidden constraint, a subtle invariant), as one short line. Never narrate the obvious "what", never reference a ticket or a PR. Rationale belongs in the commit message, the PR description or the docs.
- **Errors are never silent.** No empty `catch`; a failure becomes an explicit error result with a message that names the thing the user can change. "Something failed" is itself a defect.
- **Secrets live in Smoke's Vault** (DPAPI), nowhere else. A password or key never appears in a settings file, a log line, an API response, an exception message or a committed file. Check what a new endpoint *serializes*, not only what it stores; an input that would re-show a stored secret is a leak.
- **Shared state stays guarded.** Store classes are static and keep a `lock`; files are written atomically. Review what happens when two requests hit the same instance at once: a method answers from its own local values, never from a field another request may overwrite mid-call. New persistence must not silently overwrite state it did not read.
- **The server states facts, the page repeats them.** Anything a page claims about this PC (which account, which mode, whether something worked) comes from a server call that knows, not from a guess in the front end. Derived values are computed in one place.
- **The UI matches its contract.** Props referenced but never passed are crashes waiting to happen; a button that starts a request is disabled while it runs.

## Review checklist for this repository
1. Does any new code put a secret outside the Vault, or serialize one (a response body, an error message, a settings save)?
2. Is shared mutable state (static stores, long-lived `_view`/`_error`-style fields) reached outside its lock, or answered from mid-call?
3. Is there an empty `catch`, or a failure turned into a default success? Is every error message actionable?
4. For a new setting: is its default named, and does every field survive a full read-modify-write? What does an omitted field do to a stored value?
5. Does new *decision* logic have xUnit tests of that decision - not only of a plain model copy?
6. New UI: are all its props actually passed, buttons disabled while busy, and does it say only what the server verified?
7. Is each derived value computed in exactly one place?

## Recording lessons
Add a durable lesson only when it will change future reviews: the date, the evidence (file, commit or measurement), the rule, how to apply it, and a note to re-check if the code changes. Put it in the project memory (`DUSTII.md`) or a dated `docs/code-review-YYYY-MM-DD.md`. Update an existing lesson instead of adding a near-duplicate.
