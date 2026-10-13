# TODO: Unify JSON parsing on SvmJson (performance notes)

Status: not started. Decide later whether to unify the read path onto `JsonSvmSerizalizer`.

## Current state

| Concern | Uses |
|---|---|
| Parse file -> tree (`JsonNode`), flatten leaves, max depth | `JsonLoader` (System.Text.Json) |
| Save an edited value back (splice, preserve formatting) | `JsonSvmSerizalizer` |

The app reads with `JsonLoader` and writes with SvmJson. The only coupling between
the two is the path format (`JsonNode.Path` must equal `JsonSection.FullName`).

## Would unifying be faster or slower?

Short answer: roughly neutral-to-slightly-worse on read performance. The real win
is architectural (single source of truth), not speed.

### Parse speed - probably slower if you read with SvmJson

- System.Text.Json is heavily optimized: UTF-8/span-based, pooled buffers, no
  per-token `string` allocation. `JsonDocument.Parse` is about as fast as managed
  JSON parsing gets.
- `JsonSvmSerizalizer.Deserialize` is a hand-rolled `for` loop doing
  `content.Substring(start, len)` per token. Every property, value, comment,
  whitespace run and comma allocates a new string. On a large file that is a lot
  of gen0 garbage, and the char-by-char `if/else` chain is inherently slower than
  a vectorized parser.
- A straight swap of the reader would likely be a measurable regression on big
  inputs and unnoticeable on small ones.

### Memory - likely worse

This is the bigger effect. `JsonNode` only materializes objects/arrays/leaves.
`JsonSection` materializes a node for every whitespace run, comma, comment and
property - plus `Parent` back-references and the `flat` dictionary. For a
formatting-heavy JSON file you could easily create several times as many objects.
If both trees are kept at once, you pay for both.

### Where it does NOT cost you

The save path is already SvmJson and already O(change) via the splice - unifying
the read path changes nothing there. Parsing also happens once per file open, not
per interaction (filtering works on the in-memory tree), so the read cost is not
paid repeatedly.

### Net assessment

| | Small files (KBs) | Large files (MBs+) |
|---|---|---|
| Read speed | negligible | somewhat worse |
| Memory | negligible | worse (extra whitespace/comma/comment nodes) |
| Correctness/consistency | better (one parser) | better |
| Save | unchanged | unchanged |

Conclusion: do not unify for performance - you would trade a fast, tuned parser
for a hand-rolled one. Unify (if at all) for correctness and single-source-of-truth
reasons: one parser means path format, escaping, comment handling and number
handling cannot drift between read and write (the class of bug just fixed in
SvmJson).

## If we do unify, the performance-preserving direction

Keep System.Text.Json as the reader, but use it to also capture the byte offsets
SvmJson needs (via `Utf8JsonReader` + `JsonDocument`), so there is one parse that
serves both browse and save. That gets the consistency win without the read
regression - at the cost of more integration work than simply pointing `Load` at
`JsonSvmSerizalizer`.

## Other options considered

1. Read path uses SvmJson too: build `JsonNode` from the `JsonSection` tree, drop
   `JsonLoader`. Work: map `JsonSectionType` -> `JsonNode.TypeLabel`, and handle
   `LineComment`/`BlockComment`/`Whitespace`/`Comma`/`Property` sections (skip or
   fold). Reconcile behavior differences (JsonLoader uses `AllowTrailingCommas`
   and `CommentHandling.Skip`; SvmJson preserves comments as sections).
2. Leave as-is: two parsers, coupled only by path format. Valid and simple, but
   the path/escaping contracts must be kept in sync manually.
