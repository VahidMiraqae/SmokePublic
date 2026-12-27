import { useEffect, useMemo, useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Search } from 'lucide-react'
import { navLinks } from '../sections.js'
import { jiraApi, notesApi, shortcutsApi } from '../api.js'
import { loadTodos } from '../lib/todoWatcher.js'
import { useLanNav, isShown } from '../lib/lanNav.js'
import { useToast } from './Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useShortcutRun } from '../lib/runShortcut.js'
import Loading from './Loading.jsx'

// Ctrl+K: jump to a section, run a shortcut, or open a note/todo.
export default function CommandPalette() {
  const allowed = useLanNav()
  const [open, setOpen] = useState(false)
  const [q, setQ] = useState('')
  const [sel, setSel] = useState(0)
  const [data, setData] = useState({ shortcuts: [], notes: [], todos: [], jira: null })
  const [loading, setLoading] = useState(false)
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const runShortcut = useShortcutRun()
  const nav = useNavigate()
  const input = useRef(null)

  useEffect(() => {
    const onKey = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); setOpen((o) => !o) }
      else if (e.key === 'Escape') setOpen(false)
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  useEffect(() => {
    if (!open) return
    setQ(''); setSel(0)
    setTimeout(() => input.current?.focus(), 0)
    setLoading(true)
    Promise.all([
      shortcutsApi.list().then((r) => r.shortcuts).catch(() => []),
      notesApi.list().then((r) => r.notes).catch(() => []),
      jiraApi.getState().then((s) => (s?.loggedIn ? s : null)).catch(() => null),
    ]).then(([shortcuts, notes, jira]) => setData({ shortcuts, notes, todos: loadTodos().filter((t) => !t.done), jira }))
      .finally(() => setLoading(false))
  }, [open])

  const items = useMemo(() => {
    // Jira entries need a signed-in session; the page re-reads its state on 'jira-changed'.
    const changed = () => window.dispatchEvent(new Event('jira-changed'))
    const jira = data.jira ? [
      { key: 'jgo', label: 'Jira: go to Jira', hint: 'Jira', run: () => nav('/jira') },
      { key: 'jrefresh', label: 'Jira: refresh', hint: 'Jira', run: () => run(() => jiraApi.refresh().then(changed)) },
      ...(data.jira.savedQueries ?? []).map((sq) => ({ key: `jq${sq.name}`, label: `Jira: run query ${sq.name}`, hint: 'Jira', text: sq.jql,
        run: () => { nav('/jira'); run(() => jiraApi.setJql(sq.jql, sq.name).then(changed)) } })),
      ...[...(data.jira.tasks ?? []), ...(data.jira.detachedRunning ?? [])].map((t) => ({ key: `jt${t.id}`,
        label: `Jira: ${t.isTimerRunning ? 'stop' : 'start'} timer ${t.key}`, hint: 'Jira', text: t.summary,
        run: () => run(() => jiraApi.toggleTimer(t.id).then(changed)) })),
    ] : [{ key: 'jgo', label: 'Jira: go to Jira', hint: 'Jira', run: () => nav('/jira') }]
    const all = [
      ...jira,
      ...navLinks.filter((l) => isShown(l, allowed)).map((l) => ({ key: `n${l.to}`, label: l.label, hint: 'Go to', run: () => nav(l.to) })),
      ...data.shortcuts.map((s) => ({ key: `s${s.id}`, label: s.name, hint: 'Shortcut', run: () => run(() => runShortcut(s)) })),
      ...data.notes.map((n) => ({ key: `o${n.id}`, label: n.title || (n.body || '').slice(0, 60) || 'Untitled note', hint: 'Note', text: `${n.title} ${n.body}`, run: () => nav('/notes') })),
      ...data.todos.map((t) => ({ key: `t${t.id}`, label: t.text, hint: 'Todo', run: () => nav('/todos') })),
    ]
    const s = q.trim().toLowerCase()
    return (s ? all.filter((i) => `${i.label} ${i.text || ''}`.toLowerCase().includes(s)) : all).slice(0, 12)
  }, [q, data, nav, allowed, run])

  if (!open) return null
  const go = (i) => { if (i) { setOpen(false); i.run() } }
  return (
    <div className="dialog-backdrop" style={{ alignItems: 'flex-start', paddingTop: '15vh' }}
      onMouseDown={(e) => { if (e.target === e.currentTarget) setOpen(false) }}>
      <div className="dialog" style={{ width: 520 }} onClick={(e) => e.stopPropagation()}>
        <div className="flex gap-6 items-center" style={{ padding: '10px 14px', borderBottom: '1px solid var(--border)' }}>
          <Search size={16} />
          <input ref={input} className="input" style={{ flex: 1, border: 'none', boxShadow: 'none' }} placeholder="Type to search…" value={q}
            onChange={(e) => { setQ(e.target.value); setSel(0) }}
            onKeyDown={(e) => {
              if (e.key === 'ArrowDown') { e.preventDefault(); setSel((s) => Math.min(s + 1, items.length - 1)) }
              else if (e.key === 'ArrowUp') { e.preventDefault(); setSel((s) => Math.max(s - 1, 0)) }
              else if (e.key === 'Enter') go(items[sel])
            }} />
        </div>
        <div style={{ maxHeight: 360, overflow: 'auto', padding: 4 }}>
          {items.map((i, idx) => (
            <div key={i.key} onClick={() => go(i)} onMouseEnter={() => setSel(idx)}
              style={{ display: 'flex', justifyContent: 'space-between', gap: 12, padding: '7px 10px', borderRadius: 6, cursor: 'pointer', background: idx === sel ? 'var(--accent-soft)' : 'none' }}>
              <span style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{i.label}</span>
              <span className="text-secondary" style={{ fontSize: 12 }}>{i.hint}</span>
            </div>
          ))}
          {items.length === 0 && (loading ? <Loading label="results" /> : <p className="text-secondary" style={{ padding: 10 }}>No results.</p>)}
        </div>
      </div>
    </div>
  )
}
