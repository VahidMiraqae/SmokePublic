import { useEffect, useState } from 'react'
import { Square, Columns2, Columns3, LayoutGrid, Plus, Trash2 } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import { navLinks } from '../sections.js'
import { useLanNav, isShown } from '../lib/lanNav.js'

// Named workspaces. Each shows up to four AShort pages at once. Each pane is an iframe
// of the same app; a page inside a pane renders without the shell (see Layout.jsx).
const KEY = 'ashort.workspaces'
const OLD_KEY = 'ashort.workspace' // single-workspace format, migrated once

const LAYOUTS = [
  { id: 1, label: 'One page', icon: Square, cols: 1, rows: 1 },
  { id: 2, label: 'Two pages side by side', icon: Columns2, cols: 2, rows: 1 },
  { id: 3, label: 'Three pages side by side', icon: Columns3, cols: 3, rows: 1 },
  { id: 4, label: 'Four pages', icon: LayoutGrid, cols: 2, rows: 2 },
]

const DEFAULT_PANES = ['/', '/usage', '/todos', '/timetracker']

function makeWorkspace(seq, layout = 2, panes = DEFAULT_PANES) {
  return { id: String(seq), name: `Workspace ${seq}`, layout, panes: [...panes, ...DEFAULT_PANES].slice(0, 4) }
}

function isValid(w) {
  return w && typeof w.id === 'string' && LAYOUTS.some((l) => l.id === w.layout) && Array.isArray(w.panes)
}

function load() {
  try {
    const saved = JSON.parse(localStorage.getItem(KEY))
    if (saved && Array.isArray(saved.items) && saved.items.length && saved.items.every(isValid)) return saved
  } catch { /* fall through to the default */ }
  let first = makeWorkspace(1)
  try {
    const old = JSON.parse(localStorage.getItem(OLD_KEY))
    if (old && LAYOUTS.some((l) => l.id === old.layout) && Array.isArray(old.panes)) first = makeWorkspace(1, old.layout, old.panes)
  } catch { /* keep the default */ }
  return { active: first.id, seq: 1, items: [first] }
}

export default function Workspace() {
  const [store, setStore] = useState(load)
  const allowed = useLanNav()
  // A workspace cannot show itself, and LAN-restricted pages stay hidden as in the menu.
  const options = navLinks.filter((l) => l.to !== '/workspace' && isShown(l, allowed))
  const current = store.items.find((w) => w.id === store.active) ?? store.items[0]
  const layout = LAYOUTS.find((l) => l.id === current.layout)

  useEffect(() => { localStorage.setItem(KEY, JSON.stringify(store)) }, [store])

  function update(change) {
    setStore((s) => ({ ...s, items: s.items.map((w) => (w.id === s.active ? { ...w, ...change(w) } : w)) }))
  }

  function setPane(index, to) {
    update((w) => ({ panes: w.panes.map((p, i) => (i === index ? to : p)) }))
  }

  function addWorkspace() {
    setStore((s) => {
      const w = makeWorkspace(s.seq + 1)
      return { active: w.id, seq: s.seq + 1, items: [...s.items, w] }
    })
  }

  function removeWorkspace() {
    setStore((s) => {
      if (s.items.length < 2) return s
      const items = s.items.filter((w) => w.id !== s.active)
      return { ...s, active: items[0].id, items }
    })
  }

  return (
    <div className="workspace">
      <PageHeader
        title="Workspace"
        actionsClassName="flex gap-6 items-center workspace-actions"
        actions={
          <>
            <select
              value={current.id}
              onChange={(e) => setStore((s) => ({ ...s, active: e.target.value }))}
              aria-label="Workspace"
            >
              {store.items.map((w) => (
                <option key={w.id} value={w.id}>{w.name}</option>
              ))}
            </select>
            <button className="btn btn-ghost btn-icon btn-sm" onClick={addWorkspace} title="New workspace" aria-label="New workspace">
              <Plus />
            </button>
            <button
              className="btn btn-ghost btn-icon btn-sm"
              onClick={removeWorkspace}
              disabled={store.items.length < 2}
              title="Delete workspace"
              aria-label="Delete workspace"
            >
              <Trash2 />
            </button>
            <div className="segmented">
              {LAYOUTS.map((l) => {
                const Icon = l.icon
                return (
                  <button
                    key={l.id}
                    className={`segmented-item${current.layout === l.id ? ' active' : ''}`}
                    onClick={() => update(() => ({ layout: l.id }))}
                    title={l.label}
                    aria-label={l.label}
                  >
                    <Icon />
                  </button>
                )
              })}
            </div>
          </>
        }
      />
      <div
        className="workspace-grid"
        style={{
          gridTemplateColumns: `repeat(${layout.cols}, minmax(0, 1fr))`,
          gridTemplateRows: `repeat(${layout.rows}, minmax(0, 1fr))`,
        }}
      >
        {current.panes.slice(0, layout.id).map((to, i) => (
          <section key={`${current.id}-${i}`} className="workspace-pane">
            <div className="workspace-pane-bar">
              <select value={to} onChange={(e) => setPane(i, e.target.value)} aria-label={`Pane ${i + 1} page`}>
                {options.map((l) => (
                  <option key={l.to} value={l.to}>{l.label}</option>
                ))}
              </select>
            </div>
            <iframe title={`Pane ${i + 1}`} src={`${to}?pane=${current.id}-${i}`} />
          </section>
        ))}
      </div>
    </div>
  )
}
