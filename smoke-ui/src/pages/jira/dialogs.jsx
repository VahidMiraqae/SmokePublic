import { useState } from 'react'
import Dialog from '../../components/Dialog.jsx'
import Field from '../../components/Field.jsx'
import { formatDuration } from '../../lib/duration.js'

export function ColorsDialog({ statusColors, priorityColors, busy, onClose, onChange }) {
  // A pick is applied optimistically: while one PUT is in flight the shared
  // busy guard drops further calls, which without this made the swatch snap
  // back to the old colour and lost the edit.
  const [draft, setDraft] = useState({})

  const colorOf = (kind, name, colors) => draft[`${kind}:${name}`] ?? colors[name] ?? '#6b7280'

  const pick = (kind, name, color) => {
    setDraft((prev) => ({ ...prev, [`${kind}:${name}`]: color }))
    onChange(kind, name, color)
  }

  // Sorted so the list order does not shuffle when a colour is saved.
  const statuses = Object.keys(statusColors ?? {}).sort((a, b) => a.localeCompare(b))
  const priorities = Object.keys(priorityColors ?? {}).sort((a, b) => a.localeCompare(b))

  const section = (title, kind, names, colors) => (
    <div className="field">
      <label>{title}</label>
      {names.length === 0 && <div className="text-secondary">None found for this host.</div>}
      <div className="jira-color-list">
        {names.map((name) => (
          <div key={name} className="jira-color-row">
            <input
              type="color"
              value={colorOf(kind, name, colors)}
              onChange={(e) => pick(kind, name, e.target.value)}
            />
            <span>{name}</span>
          </div>
        ))}
      </div>
    </div>
  )

  return (
    <Dialog title="Colours" onClose={onClose}
            footer={<button className="btn btn-secondary" onClick={onClose}>Close</button>}>
      <div className="text-secondary" style={{ marginBottom: 12 }}>
        Click a swatch to repaint a status or priority.
      </div>
      {section('Statuses', 'status', statuses, statusColors ?? {})}
      {section('Priorities', 'priority', priorities, priorityColors ?? {})}
    </Dialog>
  )
}

export function SaveQueryDialog({ initialName, onCancel, onSave }) {
  const [name, setName] = useState(initialName || '')
  return (
    <Dialog title="Save query" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!name.trim()} onClick={() => onSave(name.trim())}>Save</button>
            </>}>
      <Field label="Name for this query">
        <input value={name} onChange={(e) => setName(e.target.value)} autoFocus />
      </Field>
    </Dialog>
  )
}

// Corrects today's tracked total when the timer was never started. Hours and
// minutes are separate fields because a duration input is awkward to type into.
export function CorrectTimeDialog({ task, busy, onCancel, onSave }) {
  const current = Math.max(0, task.timedSeconds ?? 0)
  const [hours, setHours] = useState(String(Math.floor(current / 3600)))
  const [minutes, setMinutes] = useState(String(Math.floor((current % 3600) / 60)))

  const h = Number(hours)
  const m = Number(minutes)
  // Blank counts as zero so the user can clear a field without it turning into NaN.
  const valid =
    Number.isInteger(h) && h >= 0 &&
    Number.isInteger(m) && m >= 0 && m < 60

  return (
    <Dialog title="Correct time" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!valid || busy}
                      onClick={() => onSave(h * 3600 + m * 60)}>
                Save
              </button>
            </>}>
      <div className="text-secondary" style={{ marginBottom: 12 }}>
        Set the total tracked today for {task.key}. Currently {formatDuration(current)}.
      </div>
      <div className="jira-correct-time">
        <Field label="Hours">
          <input type="number" min="0" step="1" value={hours}
                 onChange={(e) => setHours(e.target.value)} autoFocus />
        </Field>
        <Field label="Minutes">
          <input type="number" min="0" max="59" step="1" value={minutes}
                 onChange={(e) => setMinutes(e.target.value)} />
        </Field>
      </div>
      {!valid && (
        <div className="text-secondary">
          Enter whole hours and 0-59 minutes.
        </div>
      )}
    </Dialog>
  )
}

export function LogTimeDialog({ task, onCancel, onLog }) {
  // Whole minutes pending, as the server computes them; the user may log fewer, never more.
  const maxMinutes = Math.max(1, Math.floor((task.pendingSeconds ?? 0) / 60))
  // Pre-fill with what was typed last time on this ticket, else the summary.
  const [description, setDescription] = useState(task.lastDescription || task.summary || '')
  const [minutes, setMinutes] = useState(maxMinutes)
  const valid = Number.isInteger(minutes) && minutes >= 1 && minutes <= maxMinutes && description.trim()
  // The server records the real start of the work; without one it assumes the work just ended.
  const started = task.pendingSinceUtc
    ? new Date(task.pendingSinceUtc)
    : new Date(Date.now() - minutes * 60000)
  return (
    <Dialog title="Log time" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!valid} onClick={() => onLog(description.trim(), minutes)}>
                Log {formatDuration(minutes * 60)}
              </button>
            </>}>
      <Field label={<>Description for {task.key}</>}>
        <input value={description} onChange={(e) => setDescription(e.target.value)} autoFocus />
      </Field>
      <Field label={<>Minutes (1 to {maxMinutes})</>}>
        <input type="number" min={1} max={maxMinutes} value={Number.isNaN(minutes) ? '' : minutes}
               onChange={(e) => setMinutes(e.target.value === '' ? NaN : parseInt(e.target.value, 10))} />
      </Field>
      <div className="hint" data-testid="log-preview">
        Will log {formatDuration((Number.isNaN(minutes) ? 0 : minutes) * 60)} on {task.key}, started {started.toLocaleString()}, comment: “{description.trim()}”
      </div>
    </Dialog>
  )
}

// Columns dialog: search box plus presets. "Show all" leaves custom fields alone because
// requesting every custom field makes the Jira search slow.
export function ColumnsDialog({ columns, busy, onClose, onToggle, onPreset }) {
  const [q, setQ] = useState('')
  const shown = columns.filter((c) => c.header.toLowerCase().includes(q.trim().toLowerCase()))
  return (
    <Dialog title="Columns" onClose={onClose}>
      <div className="flex gap-8 items-center" style={{ marginBottom: 8, flexWrap: 'wrap' }}>
        <input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Search columns" autoFocus style={{ flex: 1 }} />
        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onPreset('all')}
                title="Show every built-in column (custom fields stay as they are)">Show all</button>
        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onPreset('compact')}
                title="Timer, Log Time, Key, Summary and Status only">Compact</button>
        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onPreset('default')}>Reset to defaults</button>
      </div>
      <div className="flex" style={{ flexDirection: 'column', gap: 8, maxHeight: '60vh', overflowY: 'auto' }}>
        {shown.map((c) => (
          <label key={c.key} className="flex gap-8 items-center">
            <input type="checkbox" checked={c.visible} disabled={busy}
                   onChange={(e) => onToggle(c.key, e.target.checked)} />
            {c.header}{c.custom ? <span className="text-secondary"> (custom field)</span> : null}
          </label>
        ))}
        {shown.length === 0 && <span className="text-secondary">No column matches.</span>}
      </div>
    </Dialog>
  )
}

// Recent finished days: pick one, edit minutes per ticket (0 removes the entry).
export function PastDaysDialog({ days, busy, onClose, onSave }) {
  const [date, setDate] = useState(days[0]?.date ?? '')
  const [edits, setEdits] = useState({})
  const day = days.find((d) => d.date === date) ?? days[0]
  return (
    <Dialog title="Past days" onClose={onClose}>
      {days.length === 0 ? <span className="text-secondary">No earlier days tracked yet.</span> : (
        <>
          <select value={day.date} onChange={(e) => { setDate(e.target.value); setEdits({}) }} style={{ marginBottom: 8 }}>
            {days.map((d) => <option key={d.date} value={d.date}>{d.date} - {formatDuration(d.totalSeconds)}</option>)}
          </select>
          {day.entries.map((e) => {
            const key = `${day.date}|${e.taskId}`
            const minutes = edits[key] ?? Math.round(e.seconds / 60)
            return (
              <div key={key} className="flex gap-8 items-center" style={{ marginBottom: 6 }}>
                <span className="jira-key">{e.key}</span>
                <span className="text-secondary" style={{ flex: 1, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{e.summary}</span>
                <input type="number" min={0} value={minutes} style={{ width: 80 }}
                       onChange={(ev) => setEdits({ ...edits, [key]: ev.target.value === '' ? '' : Number(ev.target.value) })} />
                <span className="text-secondary">min</span>
                <button className="btn btn-secondary btn-sm" disabled={busy || minutes === '' || minutes < 0}
                        onClick={() => onSave(day.date, e.taskId, Math.round(minutes * 60))}>Save</button>
              </div>
            )
          })}
        </>
      )}
    </Dialog>
  )
}

const HELP = `Fields:  project, assignee, reporter, status, priority, created, updated, summary, text

Operators:  =  !=  >  >=  <  <=  ~ (contains)  in (...)  not in (...)  is / is not

Functions:  currentUser()  now()  startOfDay()  startOfWeek()

Combine with AND / OR / NOT, and sort with ORDER BY <field> ASC|DESC.

Examples:
  assignee = currentUser() AND status != Done
  project = ABC AND created >= -7d ORDER BY created DESC
  text ~ "login bug"`

export function QueryHelpDialog({ onClose }) {
  return <Dialog title="Query syntax" onClose={onClose}><pre className="jql-help">{HELP}</pre></Dialog>
}
