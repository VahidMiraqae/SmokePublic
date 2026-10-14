---
name: calm-task-focused-ui
description: Design and refactor web UIs to be calm, uncluttered, and task-focused: function over decoration, one primary action per screen, flat navigation, inline editing.
source: agent
---
# Calm, Task-Focused UI

Apply when designing or refactoring any UI in this repo.

## Priorities
1. Function over decoration. If a visual element does not help the user complete a task, remove or de-emphasize it.
2. One primary action per screen. Secondary actions are visually quieter; destructive actions are separated.
3. Flat information architecture. Common tasks reachable in 1-2 clicks.

## Do
- Keep navigation persistent and always visible. No hamburger menus for primary nav.
- Surface frequent actions directly on the page (inline buttons, row actions, contextual toolbars).
- Use inline editing for values that change often.
- Use progressive disclosure ONLY for rare/advanced settings (collapsed "Advanced" sections).
- Keep labels explicit and short. Keep user flows short.
- Establish a clear hierarchy: page title > section > content.

## Avoid / remove
- Excessive animations, transitions, gradients, drop shadows.
- Decorative badges, pills, and status chips that carry no meaning.
- Nested cards (cards inside cards). Prefer plain sections with spacing and rules.
- Duplicate or competing CTAs for the same action.
- Modals and multi-step wizards for common tasks; prefer inline panels.

## Visual system
- Calm, low-contrast surfaces. Muted palette, one accent color.
- Generous whitespace; align to a consistent spacing scale.
- Use borders/dividers and spacing for grouping instead of shadows and fills.
- Typography carries hierarchy: size/weight, not color or boxes.
- Restrained color: accent for primary action, red for destructive, neutral otherwise.