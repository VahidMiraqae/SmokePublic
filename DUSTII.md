# Project Memory

## Standing instructions
- Whenever the user asks to review, inspect or audit code or a pull request, first load the `code-review` skill and follow it.
- Always run `publish.ps1` (workspace root) before finishing any task.
- Run `publish.ps1` at the end of **each phase** of a multi-phase refactor, not only at the end of the whole plan. Each phase ends with: verify -> review (fresh session) -> resolve -> commit -> publish.


## Available Skills
Call load_skill with a name to load its full instructions when relevant.
- calm-task-focused-ui: Design and refactor web UIs to be calm, uncluttered, and task-focused: function over decoration, one primary action per screen, flat navigation, inline editing.
- code-review: Any "review", "inspect" or "audit" of code or a pull request: read-only findings with severity and confidence labels, the engineering pillars of this repo, and its review checklist (Vault secrets, guarded shared state, honest errors, server-true UI claims, tests for decision logic).
- review-gated-batching: Batch a large refactor into small one-commit slices, pause for an independent review before each commit, and push only when explicitly asked.
- tool-friction-retrospective: Run an honest post-mortem of friction hit while using DustII's agent tools in a session.
- When the user asks to save an issue or feature "for later", open a GitHub issue in VahidMiraqae/SmokePublic (use the stored git credential for API access).
