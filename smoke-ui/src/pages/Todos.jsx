import { Fragment, useEffect, useState } from 'react'
import { Bell, ListChecks, Plus } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import EmptyState from '../components/EmptyState.jsx'
import { useToast } from '../components/Toast.jsx'
import { loadTodos, mutateTodos, TODOS_EVENT } from '../lib/todoWatcher.js'
import { trashApi } from '../api.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import ItemMenu from '../components/ItemMenu.jsx'
import { askConfirm } from '../lib/confirm.js'

const uid = () => Math.random().toString(36).slice(2, 10)
const fmtDue = (d) => new Date(d).toLocaleString([], { dateStyle: 'medium', timeStyle: 'short' })

export default function Todos() {
  const toast = useToast()
  const [list, setList] = useState(loadTodos)
  const [text, setText] = useState('')
  const [due, setDue] = useState('')
  const [showDone, setShowDone] = useState(false)
  const [edit, setEdit] = useState(null) // { id, text, due } for the todo being edited
  useEffect(() => { const r = () => setList(loadTodos()); window.addEventListener(TODOS_EVENT, r); return () => window.removeEventListener(TODOS_EVENT, r) }, [])

  // The change shows at once. If it cannot be saved, the list goes back to the saved one and the user is told.
  const mutate = (change) => mutateTodos(change).catch((e) => toast(`Todo not saved: ${e.message}`, 'error'))

  const add = () => {
    if (!text.trim()) return
    const item = { id: uid(), text: text.trim(), due: due || null, done: false, notified: false }
    setText(''); setDue('')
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

  const byDue = (a, b) => (a.due || '9') < (b.due || '9') ? -1 : 1
  const open = list.filter((t) => !t.done).sort(byDue)
  const done = list.filter((t) => t.done)
  // The clock moves on its own, so a todo turns overdue while the page is open.
  const [now, setNow] = useState(Date.now)
  usePollWhenVisible(() => setNow(Date.now()), 30000)

  const overdue = (t) => !t.done && !!t.due && new Date(t.due).getTime() < now

  // A plain function rather than a component: a component declared here would remount on every render and lose focus while typing.
  const todoCard = (t) => edit?.id === t.id ? (
    <div className="card">
      <input autoFocus aria-label="Todo" value={edit.text}
        onChange={(e) => setEdit({ ...edit, text: e.target.value })}
        onKeyDown={(e) => { if (e.key === 'Enter') saveEdit(); if (e.key === 'Escape') setEdit(null) }} />
      <input type="datetime-local" value={edit.due} title="Reminder (optional)" aria-label="Reminder"
        onChange={(e) => setEdit({ ...edit, due: e.target.value })} />
      <div className="flex gap-6 items-center">
        <button className="btn btn-primary btn-sm" onClick={saveEdit} disabled={!edit.text.trim()}>Save</button>
        <button className="btn btn-ghost btn-sm" onClick={() => setEdit(null)}>Cancel</button>
      </div>
    </div>
  ) : (
    <div className="card">
      <div className="flex gap-8 todo-line">
        <label className={`todo-text${t.done ? ' done' : ''}`}>
          <input type="checkbox" checked={t.done} onChange={(e) => toggle(t, e.target.checked)} />
          <span>{t.text}</span>
        </label>
        {/* The menu sits at the top right of the card, beside the text, as it does on a note or a shortcut. */}
        <ItemMenu item={{ kind: 'todo', id: t.id, title: t.text }}
          extra={[{ label: 'Edit', onClick: () => setEdit({ id: t.id, text: t.text, due: t.due || '' }) }]}
          onDelete={({ viaMove } = {}) => remove(t, viaMove)} />
      </div>
      {t.due && (
        <span className={`todo-due${overdue(t) ? ' text-danger' : ''}`}>
          <Bell size={12} aria-hidden="true" /> {fmtDue(t.due)}{overdue(t) && ' · overdue'}
        </span>
      )}
    </div>
  )

  return (
    <PageShell title="Todos" subtitle="Tasks with optional reminders. A notification appears when one is due.">
      <div className="toolbar">
        <input className="flex-1" style={{ minWidth: 220 }} placeholder="New todo" aria-label="New todo" value={text}
          onChange={(e) => setText(e.target.value)} onKeyDown={(e) => e.key === 'Enter' && add()} />
        <input type="datetime-local" aria-label="Reminder" style={{ width: 210 }} value={due} onChange={(e) => setDue(e.target.value)} title="Reminder (optional)" />
        <button className="btn btn-primary" onClick={add} disabled={!text.trim()}><Plus /> Add</button>
      </div>
      <div className="card-grid">
        {open.map((t) => <Fragment key={`${t.id}:${edit?.id === t.id ? 'edit' : 'view'}`}>{todoCard(t)}</Fragment>)}
      </div>
      {open.length === 0 && <EmptyState icon={ListChecks} title="Nothing to do">{done.length > 0 ? 'Everything is done.' : 'Type a todo above and press Enter. Give it a time to be reminded.'}</EmptyState>}
      {done.length > 0 && (
        <>
          <div className="mt-16">
            <button className="btn btn-ghost btn-sm" aria-expanded={showDone} onClick={() => setShowDone(!showDone)}>{showDone ? 'Hide' : 'Show'} completed ({done.length})</button>
            {showDone && <button className="btn btn-ghost btn-sm" onClick={clearCompleted}>Clear completed</button>}
          </div>
          {showDone && <div className="card-grid mt-8">{done.map((t) => <Fragment key={`${t.id}:${edit?.id === t.id ? 'edit' : 'view'}`}>{todoCard(t)}</Fragment>)}</div>}
        </>
      )}
    </PageShell>
  )
}
