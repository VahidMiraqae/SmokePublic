import { useMemo, useRef, useState } from 'react'

// The JQL vocabulary, grouped by what a caret position can expect. It is
// static and offline: no Jira round-trip per keystroke, same list for everyone.
// Field names are lowercase because JQL is case-sensitive for them.
const JQL_FIELDS = [
  'project', 'assignee', 'reporter', 'creator', 'status', 'priority', 'summary', 'text',
  'description', 'comment', 'environment', 'labels', 'issuetype', 'resolution',
  'created', 'updated', 'resolved', 'duedate', 'resolutiondate', 'lastViewed',
  'component', 'components', 'fixversion', 'fixversions', 'affectedversion', 'versions',
  'watcher', 'voter', 'votes', 'watches', 'attachments', 'subtasks', 'parent', 'key',
  'timespent', 'timeestimate', 'timeoriginalestimate', 'remainingEstimate',
  'originalEstimate', 'worklogauthor', 'worklogdate', 'sprint', 'epic link',
]

const JQL_OPERATORS = [
  '=', '!=', '>', '>=', '<', '<=', '~', '!~',
  'in', 'not in', 'is', 'is not', 'changed',
  'AND', 'OR', 'NOT', 'ORDER BY', 'ASC', 'DESC',
]

const JQL_FUNCTIONS = [
  'currentUser()', 'now()', 'startOfDay()', 'endOfDay()', 'startOfWeek()', 'endOfWeek()',
  'startOfMonth()', 'endOfMonth()', 'startOfYear()', 'endOfYear()',
  'openSprints()', 'closedSprints()', 'futureSprints()',
  'releasedVersions()', 'unreleasedVersions()', 'latestReleasedVersion()',
  'membersOf()', 'linkedIssues()', 'votedIssues()', 'watchedIssues()',
  'projectsLeadByUser()', 'issuesWithRemoteLinks()',
]

const JQL_VALUES = [
  'Done', 'Closed', 'Cancelled', 'In Progress', 'To Do', 'Open', 'Reopened', 'In Review',
  'Blocked', 'Resolved',
  'Highest', 'High', 'Medium', 'Low', 'Lowest', 'Blocker', 'Critical', 'Major', 'Minor',
  'Trivial', 'Bug', 'Task', 'Story', 'Epic', 'Sub-task', 'Improvement', 'New Feature',
  'Fixed', "Won't Fix", 'Duplicate', 'Incomplete', 'Cannot Reproduce', 'Unresolved',
]

// Flat (word, group) list, built once so ranking never re-scans the groups.
const JQL_VOCAB = [
  ...JQL_FIELDS.map((w) => ({ w, group: 'field' })),
  ...JQL_OPERATORS.map((w) => ({ w, group: 'operator' })),
  ...JQL_FUNCTIONS.map((w) => ({ w, group: 'function' })),
  ...JQL_VALUES.map((w) => ({ w, group: 'value' })),
]

const JQL_FIELD_WORDS = new Set(JQL_FIELDS.map((w) => w.toLowerCase()))

// What the next word should be, judged by the last complete token. The groups
// are offered in this order: after a field comes an operator, after an
// operator a value or function, after AND/OR/NOT a field again.
function expectedGroups(text) {
  const tokens = text.trim().split(/\s+/).filter(Boolean)
  // A trailing "(" or "," still belongs to the previous token's clause:
  // "status in (" expects values, "AND (" expects fields.
  let i = tokens.length - 1
  while (i >= 0 && /^[(,]+$/.test(tokens[i])) i -= 1
  const last = i >= 0 ? tokens[i].toLowerCase() : ''
  if (!last) return ['field', 'operator']
  if (last === 'and' || last === 'or' || last === 'not') return ['field', 'function']
  if (last === 'by') return ['field']
  if (JQL_FIELD_WORDS.has(last)) return ['operator']
  if (last === 'in' || last === 'is' || last === 'changed' || /[=<>~]$/.test(last)) {
    return ['value', 'function']
  }
  return ['field', 'value', 'operator', 'function']
}

// Ranked suggestions for the caret: the word being typed is matched by prefix,
// and from three characters also by substring ("gress" finds "In Progress").
// Words from an expected group sort ahead of the rest.
function completeJql(before, prefix) {
  const lower = prefix.toLowerCase()
  const expected = new Set(expectedGroups(before.slice(0, before.length - prefix.length)))
  const scored = []
  for (const { w, group } of JQL_VOCAB) {
    const wl = w.toLowerCase()
    if (!lower) {
      if (expected.has(group)) scored.push({ w, group, score: 0 })
      continue
    }
    if (wl === lower) continue
    const starts = wl.startsWith(lower)
    if (!starts && !(lower.length >= 3 && wl.includes(lower))) continue
    scored.push({ w, group, score: (expected.has(group) ? 0 : 2) + (starts ? 0 : 1) })
  }
  scored.sort((a, b) => a.score - b.score)
  const seen = new Set()
  const out = []
  for (const { w, group } of scored) {
    if (seen.has(w)) continue
    seen.add(w)
    out.push({ word: w, insert: jqlInsert(w, group) })
    if (out.length >= 10) break
  }
  return out
}

// What actually gets typed for a suggestion. JQL wants quotes around
// multi-word field names and values but not around multi-word operators such
// as "not in" or "ORDER BY", so only those stay bare.
function jqlInsert(word, group) {
  if (group === 'operator' || !/\s/.test(word)) return word
  return `"${word}"`
}

// The part of the query a suggestion would replace: the longest tail of the
// text before the caret that could still grow into a vocabulary word. Matching
// the vocabulary instead of splitting on spaces is what lets "In Pro" complete
// to "In Progress" as one unit, and stopping at the longest such tail keeps
// the words before it intact. After whitespace or a bracket the caret starts a
// fresh word, and text that can never match is returned whole, so accepting a
// suggestion always replaces exactly the word the caret is in.
function currentPrefix(before) {
  if (!before || /[\s(,]$/.test(before)) return ''
  const lower = before.toLowerCase()
  const boundary = (start) => start === 0 || /[\s(,]/.test(lower[start - 1])
  let len = 0
  for (const { w } of JQL_VOCAB) {
    const wl = w.toLowerCase()
    for (let n = Math.min(wl.length, lower.length); n > len; n -= 1) {
      if (!boundary(lower.length - n)) continue
      if (wl.startsWith(lower.slice(-n))) { len = n; break }
    }
  }
  if (len > 0) return before.slice(before.length - len)
  return before.match(/[A-Za-z0-9_]+$/)?.[0] ?? ''
}

// JQL box with inline suggestions. Only the word at the caret is matched, so
// editing mid-query behaves the same as typing at the end. The list is
// context-aware: after a field it offers operators, after an operator values
// and functions, and a blank word at a clause start lists the fields.
// Up/Down move, Tab always accepts, Enter accepts only while a word is being
// typed so it can still run the query, Escape dismisses. `children` are the buttons inside the box.
export default function JqlInput({ value, onChange, onSubmit, children }) {
  const inputRef = useRef(null)
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(0)
  const [caret, setCaret] = useState(0)

  const before = value.slice(0, caret)
  const prefix = currentPrefix(before)

  const suggestions = useMemo(() => {
    if (!open) return []
    return completeJql(before, prefix)
  }, [open, before, prefix])

  function accept(suggestion) {
    if (!suggestion) return
    const start = caret - prefix.length
    const rest = value.slice(caret)
    // Follow a finished word with a space so the next list (operators after a
    // field, say) appears without another keystroke.
    const tail = rest === '' || !/^[\s),]/.test(rest) ? ' ' : ''
    const next = value.slice(0, start) + suggestion.insert + tail + rest
    onChange(next)
    const pos = start + suggestion.insert.length + tail.length
    setCaret(pos)
    setActive(0)
    // Keep the list open so the follow-up suggestions are one keystroke away.
    setOpen(tail !== '')
    // React paints the new value asynchronously; move the caret afterwards.
    requestAnimationFrame(() => {
      const el = inputRef.current
      if (el) { el.focus(); el.setSelectionRange(pos, pos) }
    })
  }

  function handleChange(e) {
    onChange(e.target.value)
    setCaret(e.target.selectionStart ?? e.target.value.length)
    setOpen(true)
    setActive(0)
  }

  function handleKeyDown(e) {
    const has = open && suggestions.length > 0
    if (has && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
      e.preventDefault()
      const step = e.key === 'ArrowDown' ? 1 : -1
      setActive((i) => (i + step + suggestions.length) % suggestions.length)
      return
    }
    if (has && e.key === 'Tab') {
      e.preventDefault()
      accept(suggestions[Math.min(active, suggestions.length - 1)])
      return
    }
    // Enter accepts only while a word is being typed; on an empty word it
    // means "run the query", which is what the user asked for by pressing it.
    if (has && e.key === 'Enter' && prefix) {
      e.preventDefault()
      accept(suggestions[Math.min(active, suggestions.length - 1)])
      return
    }
    if (e.key === 'Escape') {
      setOpen(false)
      return
    }
    if (e.key === 'Enter') {
      setOpen(false)
      onSubmit()
    }
  }

  return (
    <div className="jql-input">
      <input
        ref={inputRef}
        value={value}
        onChange={handleChange}
        onKeyDown={handleKeyDown}
        onKeyUp={(e) => setCaret(e.currentTarget.selectionStart ?? 0)}
        onClick={(e) => setCaret(e.currentTarget.selectionStart ?? 0)}
        onBlur={() => setOpen(false)}
        placeholder="JQL query"
        autoComplete="off"
        spellCheck={false}
      />
      {children && <span className="jql-actions">{children}</span>}
      {open && suggestions.length > 0 && (
        <ul className="jql-suggest" role="listbox">
          {suggestions.map((s, i) => (
            <li
              key={s.word}
              role="option"
              aria-selected={i === active}
              className={i === active ? 'active' : undefined}
              onMouseDown={(e) => { e.preventDefault(); accept(s) }}
            >
              {s.word}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
