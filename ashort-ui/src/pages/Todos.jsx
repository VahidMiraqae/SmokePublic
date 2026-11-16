import { useEffect, useState } from 'react'
import { Plus, Trash2, Bell } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import { loadTodos, saveTodos, TODOS_EVENT } from '../lib/todoWatcher.js'

const uid = () => Math.random().toString(36).slice(2, 10)
const fmtDue = (d) => new Date(d).toLocaleString([], { dateStyle: 'medium', timeStyle: 'short' })

export default function Todos() {
  const [list, setList] = useState(loadTodos)
  const [text, setText] = useState('')
  const [due, setDue] = useState('')
  const [showDone, setShowDone] = useState(false)
  useEffect(() => { const r = () => setList(loadTodos()); window.addEventListener(TODOS_EVENT, r); return () => window.removeEventListener(TODOS_EVENT, r) }, [])
  const update = (id, fn) => saveTodos(loadTodos().map((t) => (t.id === id ? fn(t) : t)))

  const add = () => {
    if (!text.trim()) return
    saveTodos([...loadTodos(), { id: uid(), text: text.trim(), due: due || null, done: false, notified: false }])
    setText(''); setDue('')
  }
  const byDue = (a, b) => (a.due || '9') < (b.due || '9') ? -1 : 1
  const open = list.filter((t) => !t.done).sort(byDue)
  const done = list.filter((t) => t.done)
  const now = Date.now()

  const Row = ({ t }) => (
    <div className="flex gap-8 items-center" style={{ padding: '8px 0', borderBottom: '1px solid var(--border)' }}>
      <input type="checkbox" checked={t.done} onChange={(e) => update(t.id, (x) => ({ ...x, done: e.target.checked }))} />
      <span style={{ flex: 1, textDecoration: t.done ? 'line-through' : 'none', opacity: t.done ? 0.6 : 1 }}>{t.text}</span>
      {t.due && (
        <span className="text-secondary" style={{ fontSize: 12, display: 'flex', alignItems: 'center', gap: 4, color: !t.done && new Date(t.due).getTime() < now ? 'var(--danger, #dc2626)' : undefined }}>
          <Bell size={12} /> {fmtDue(t.due)}
        </span>
      )}
      <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete" onClick={() => saveTodos(loadTodos().filter((x) => x.id !== t.id))}><Trash2 /></button>
    </div>
  )

  return (
    <>
      <PageHeader title="Todos" subtitle="Tasks with optional reminders. A notification appears when one is due." />
      <div className="flex gap-6 items-center" style={{ marginBottom: 16, flexWrap: 'wrap' }}>
        <input className="input" style={{ flex: 1, minWidth: 220 }} placeholder="New todo" value={text}
          onChange={(e) => setText(e.target.value)} onKeyDown={(e) => e.key === 'Enter' && add()} />
        <input className="input" type="datetime-local" style={{ width: 210 }} value={due} onChange={(e) => setDue(e.target.value)} title="Reminder (optional)" />
        <button className="btn btn-primary" onClick={add} disabled={!text.trim()}><Plus /> Add</button>
      </div>
      {open.map((t) => <Row key={t.id} t={t} />)}
      {open.length === 0 && <p className="text-secondary">Nothing to do.</p>}
      {done.length > 0 && (
        <>
          <div style={{ marginTop: 16 }}>
            <button className="btn btn-ghost btn-sm" onClick={() => setShowDone(!showDone)}>{showDone ? 'Hide' : 'Show'} completed ({done.length})</button>
            {showDone && <button className="btn btn-ghost btn-sm" onClick={() => saveTodos(loadTodos().filter((t) => !t.done))}>Clear completed</button>}
          </div>
          {showDone && done.map((t) => <Row key={t.id} t={t} />)}
        </>
      )}
    </>
  )
}
