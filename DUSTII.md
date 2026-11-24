# Project Memory

## Standing instructions
- Always run `publish.ps1` (workspace root) before finishing any task.
- Run `publish.ps1` at the end of **each phase** of a multi-phase refactor, not only at the end of the whole plan. Each phase ends with: verify -> review (fresh session) -> resolve -> commit -> publish.


## Available Skills
Call load_skill with a name to load its full instructions when relevant.
- calm-task-focused-ui: Design and refactor web UIs to be calm, uncluttered, and task-focused: function over decoration, one primary action per screen, flat navigation, inline editing.
- review-gated-batching: Batch a large refactor into small one-commit slices, pause for an independent review before each commit, and push only when explicitly asked.
- tool-friction-retrospective: Run an honest post-mortem of friction hit while using DustII's agent tools in a session.
- When the user asks to save an issue or feature "for later", add it to BACKLOG.md at the repo root.
