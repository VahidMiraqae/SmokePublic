import { useEffect, useState } from 'react'
import { Bell, CheckCheck, ListChecks, Plus, Trash2 } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import Panel from '../components/Panel.jsx'
import EmptyState from '../components/EmptyState.jsx'
import { useToast } from '../components/Toast.jsx'
import { byDue, isOverdue, loadTodos, mutateTodos, newTodo, TODOS_EVENT } from '../lib/todoWatcher.js'
import { trashApi } from '../api.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import ItemMenu from '../components/ItemMenu.jsx'
import { askConfirm } from '../lib/confirm.js'

const fmtDue = (d) => new Date(d).toLocaleString([], { dateStyle: 'medium', timeStyle: 'short' })

// The open todos by when they are due. A group without any is not shown.
function groupsOf(open, now) {
  const tomorrow = new Date(now)
  tomorrow.setHours(24, 0, 0, 0)
  const at = (t) => new Date(t.due).getTime()
  return [
    { key: 'overdue', title: 'Overdue', items: open.filter((t) => isOverdue(t, now)) },
    { key: 'today', title: 'Today', items: open.filter((t) => t.due && at(t) >= now && at(t) < tomorrow.getTime()) },
    { key: 'later', title: 'Later', items: open.filter((t) => t.due && at(t) >= tomorrow.getTime()) },
    { key: 'open', title: 'Any time', items: open.filter((t) => !t.due) },
  ].filter((g) => g.items.length > 0)
}

export default function Todos() {
  const toast = useToast()
  const [list, setList] = useState(loadTodos)
  const [text, setText] = useState('')
  const [due, setDue] = useState('')
  const [showDone, setShowDone] = useState(false)
  const [edit, setEdit] = useState(null) // { id, text, due } for the todo being edited
  useEffect(() => { const r = () => setList(loadTodos()); window.addEventListener(TODOS_EVENT, r); return () => window.removeEventListener(TODOS_EVENT, r) }, [])
  // The clock moves on its own, so a todo turns overdue while the page is open.
  const [now, setNow] = useState(Date.now)
  usePollWhenVisible(() => setNow(Date.now()), 30000)

  // The change shows at once. If it cannot be saved, the list goes back to the saved one and the user is told.
  const mutate = (change) => mutateTodos(change).catch((e) => toast(`Todo not saved: ${e.message}`, 'error'))

  const add = () => {
    if (!text.trim()) return
    const item = newTodo(text, due)
    setText(''); setDue('')
    setNow(Date.now())
    mutate((all) => [...all, item])
  }
  const toggle = (t, checked) => mutate((all) => all.map((x) => (x.id === t.id ? { ...x, done: checked } : x)))
  // Moves todos to the trash first. If that fails, nothing is removed from the list.
  const toTrash = async (items) => {
    try { await trashApi.add(items.map((t) => ({ kind: 'todo', label: t.text, item: t }))); return true }
    catch (e) { toast(`Not moved to the trash: ${e.message}`, 'error'); return false }
  }
  // A move to another workspace takes the row out once the copy has landed, so it does not ask again.
  const remove = async (t, viaMove) => {
    if (!viaMove && !(await askConfirm(`Move todo "${t.text}" to the trash?`, { action: 'Move to trash' }))) return
    if (await toTrash([t])) mutate((all) => all.filter((x) => x.id !== t.id))
  }
  const clearCompleted = async () => {
    const completed = list.filter((t) => t.done)
    const n = completed.length
    if (!(await askConfirm(`Move ${n} completed todo${n === 1 ? '' : 's'} to the trash?`, { action: 'Move to trash' }))) return
    // Only what went to the trash is removed: a todo ticked meanwhile in another window is not in it.
    const moved = new Set(completed.map((t) => t.id))
    if (await toTrash(completed)) mutate((all) => all.filter((t) => !moved.has(t.id)))
  }
  const saveEdit = () => {
    const { id, text: newText, due: newDue } = edit
    if (!newText.trim()) return
    setEdit(null)
    // Moving the due time re-arms the reminder. Leaving it as it was keeps the notified flag.
    mutate((all) => all.map((x) => (x.id === id
      ? { ...x, text: newText.trim(), due: newDue || null, notified: (newDue || null) === (x.due || null) ? x.notified : false }
      : x)))
  }

  const open = list.filter((t) => !t.done).sort(byDue)
  const done = list.filter((t) => t.done)
  const groups = groupsOf(open, now)

  // A plain function rather than a component: a component declared here would remount on every render and lose focus while typing.
  const row = (t) => edit?.id === t.id ? (
    <div key={`${t.id}:edit`} className="line todo-edit">
      <input autoFocus aria-label="Todo" value={edit.text}
        onChange={(e) => setEdit({ ...edit, text: e.target.value })}
        onKeyDown={(e) => { if (e.key === 'Enter') saveEdit(); if (e.key === 'Escape') setEdit(null) }} />
      <input type="datetime-local" className="todo-when" value={edit.due} title="Reminder (optional)" aria-label="Reminder"
        onChange={(e) => setEdit({ ...edit, due: e.target.value })} />
      <span className="flex gap-6">
        <button className="btn btn-secondary btn-sm" onClick={saveEdit} disabled={!edit.text.trim()}>Save</button>
        <button className="btn btn-ghost btn-sm" onClick={() => setEdit(null)}>Cancel</button>
      </span>
    </div>
  ) : (
    <div key={t.id} className="line" data-item>
      <label className={`todo-text${t.done ? ' done' : ''}`}>
        <input type="checkbox" checked={t.done} onChange={(e) => toggle(t, e.target.checked)} />
        <span>
          {t.text}
          {t.due && (
            <span className={`todo-due${isOverdue(t, now) ? ' text-danger' : ''}`}><Bell size={12} aria-label="Reminder" /> {fmtDue(t.due)}</span>
          )}
        </span>
      </label>
      <ItemMenu item={{ kind: 'todo', id: t.id, title: t.text }}
        extra={[{ label: 'Edit', onClick: () => setEdit({ id: t.id, text: t.text, due: t.due || '' }) }]}
        onDelete={({ viaMove } = {}) => remove(t, viaMove)} />
    </div>
  )

  return (
    <PageShell title="Todos" subtitle="Give a todo a time, and Smoke reminds you when it is due."
      actions={done.length > 0 && (
        <button className="btn btn-ghost" aria-pressed={showDone} onClick={() => setShowDone(!showDone)}
          title={showDone ? 'Hide the completed todos' : 'Show the completed todos'}><CheckCheck /> Done {done.length}</button>
      )}>
      <div className="toolbar">
        <input className="flex-1" style={{ minWidth: 220 }} placeholder="New todo" aria-label="New todo" value={text}
          onChange={(e) => setText(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') add() }} />
        <input type="datetime-local" className="todo-when" aria-label="Reminder" value={due} onChange={(e) => setDue(e.target.value)} title="Reminder (optional)" />
        <button className="btn btn-primary" onClick={add} disabled={!text.trim()}><Plus /> Add</button>
      </div>
      <div className="board">
        {groups.map((g) => (
          <Panel key={g.key} title={<span className={g.key === 'overdue' ? 'text-danger' : ''}>{g.title}<span className="panel-count">{g.items.length}</span></span>}>
            <div className="lines">{g.items.map(row)}</div>
          </Panel>
        ))}
        {showDone && done.length > 0 && (
          <Panel title={<>Done<span className="panel-count">{done.length}</span></>}
            actions={<button className="btn btn-ghost btn-sm" onClick={clearCompleted}><Trash2 /> Clear</button>}>
            <div className="lines">{done.map(row)}</div>
          </Panel>
        )}
      </div>
      {open.length === 0 && !showDone && <EmptyState icon={ListChecks} title="Nothing to do">{done.length > 0 ? 'Everything is done.' : 'Type a todo above and press Enter.'}</EmptyState>}
    </PageShell>
  )
}
