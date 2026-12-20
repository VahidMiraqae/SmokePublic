import { Fragment, useEffect, useState } from 'react'
import { Plus, Bell } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import { useToast } from '../components/Toast.jsx'
import { loadTodos, mutateTodos, TODOS_EVENT } from '../lib/todoWatcher.js'
import { trashApi } from '../api.js'
import ItemMenu from '../components/ItemMenu.jsx'

const uid = () => Math.random().toString(36).slice(2, 10)
const fmtDue = (d) => new Date(d).toLocaleString([], { dateStyle: 'medium', timeStyle: 'short' })
const card = { border: '1px solid var(--border)', borderRadius: 8, padding: 14, background: 'var(--surface)' }
const grid = { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: 12 }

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
    if (!viaMove && !confirm(`Move todo "${t.text}" to the trash?`)) return
    if (await toTrash([t])) mutate((all) => all.filter((x) => x.id !== t.id))
  }
  const clearCompleted = async () => {
    const completed = list.filter((t) => t.done)
    const n = completed.length
    if (!confirm(`Move ${n} completed todo${n === 1 ? '' : 's'} to the trash?`)) return
    if (await toTrash(completed)) mutate((all) => all.filter((t) => !t.done))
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
  const now = Date.now()

  // A plain function rather than a component: a component declared here would remount on every render and lose focus while typing.
  const todoCard = (t) => edit?.id === t.id ? (
    <div style={{ ...card, display: 'flex', flexDirection: 'column', gap: 8 }}>
      <input className="input" autoFocus value={edit.text} style={{ width: '100%' }}
        onChange={(e) => setEdit({ ...edit, text: e.target.value })}
        onKeyDown={(e) => { if (e.key === 'Enter') saveEdit(); if (e.key === 'Escape') setEdit(null) }} />
      <input className="input" type="datetime-local" style={{ width: '100%' }} value={edit.due} title="Reminder (optional)"
        onChange={(e) => setEdit({ ...edit, due: e.target.value })} />
      <div className="flex gap-6 items-center" style={{ marginTop: 'auto' }}>
        <button className="btn btn-primary btn-sm" onClick={saveEdit} disabled={!edit.text.trim()}>Save</button>
        <button className="btn btn-ghost btn-sm" onClick={() => setEdit(null)}>Cancel</button>
      </div>
    </div>
  ) : (
    <div style={{ ...card, display: 'flex', flexDirection: 'column', gap: 8 }}>
      <div className="flex gap-8" style={{ alignItems: 'flex-start' }}>
        <input type="checkbox" checked={t.done} onChange={(e) => toggle(t, e.target.checked)} style={{ marginTop: 3 }} />
        <span style={{ flex: 1, minWidth: 0, overflowWrap: 'anywhere', textDecoration: t.done ? 'line-through' : 'none', opacity: t.done ? 0.6 : 1 }}>{t.text}</span>
        {/* The menu sits at the top right of the card, beside the text, as it does on a note or a shortcut. */}
        <ItemMenu item={{ kind: 'todo', id: t.id, title: t.text }}
          extra={[{ label: 'Edit', onClick: () => setEdit({ id: t.id, text: t.text, due: t.due || '' }) }]}
          onDelete={({ viaMove } = {}) => remove(t, viaMove)} />
      </div>
      {t.due && (
        <span className="text-secondary" style={{ fontSize: 12, display: 'flex', alignItems: 'center', gap: 4, color: !t.done && new Date(t.due).getTime() < now ? 'var(--danger, #dc2626)' : undefined }}>
          <Bell size={12} /> {fmtDue(t.due)}
        </span>
      )}
    </div>
  )

  return (
    <PageShell title="Todos" subtitle="Tasks with optional reminders. A notification appears when one is due.">
      <div className="flex gap-6 items-center" style={{ marginBottom: 16, flexWrap: 'wrap' }}>
        <input className="input" style={{ flex: 1, minWidth: 220 }} placeholder="New todo" value={text}
          onChange={(e) => setText(e.target.value)} onKeyDown={(e) => e.key === 'Enter' && add()} />
        <input className="input" type="datetime-local" style={{ width: 210 }} value={due} onChange={(e) => setDue(e.target.value)} title="Reminder (optional)" />
        <button className="btn btn-primary" onClick={add} disabled={!text.trim()}><Plus /> Add</button>
      </div>
      <div style={grid}>
        {open.map((t) => <Fragment key={`${t.id}:${edit?.id === t.id ? 'edit' : 'view'}`}>{todoCard(t)}</Fragment>)}
      </div>
      {open.length === 0 && <p className="text-secondary">Nothing to do.</p>}
      {done.length > 0 && (
        <>
          <div style={{ marginTop: 16 }}>
            <button className="btn btn-ghost btn-sm" onClick={() => setShowDone(!showDone)}>{showDone ? 'Hide' : 'Show'} completed ({done.length})</button>
            {showDone && <button className="btn btn-ghost btn-sm" onClick={clearCompleted}>Clear completed</button>}
          </div>
          {showDone && <div style={{ ...grid, marginTop: 12 }}>{done.map((t) => <Fragment key={`${t.id}:${edit?.id === t.id ? 'edit' : 'view'}`}>{todoCard(t)}</Fragment>)}</div>}
        </>
      )}
    </PageShell>
  )
}
