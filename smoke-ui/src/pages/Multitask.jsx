import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { ExternalLink, Square, Columns2, Columns3, LayoutGrid, Plus } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import Segmented from '../components/Segmented.jsx'
import { usePrompt } from '../components/PromptDialog.jsx'
import { navLinks } from '../sections.js'
import { useLanNav, isShown } from '../lib/lanNav.js'
import { kvGet, kvSet } from '../lib/serverStore.js'

// Multitask: several Smoke pages in one place. Each shows up to four pages at once. Each pane is an iframe
// of the same app; a page inside a pane renders without the shell (see Layout.jsx).
// The layouts are stored data now, like notes and snippets, so they survive another browser and travel with the
// workspace. They are named "multitask" and not "workspaces": the name "workspace" belongs to the data workspaces
// the Settings page manages.
const KEY = 'smoke.multitask'
const OLD_KEY = 'smoke.workspace' // single-workspace format, still only in the browser, read once

const LAYOUTS = [
  { id: 1, label: 'One page', icon: Square, cols: 1, rows: 1 },
  { id: 2, label: 'Two pages side by side', icon: Columns2, cols: 2, rows: 1 },
  { id: 3, label: 'Three pages side by side', icon: Columns3, cols: 3, rows: 1 },
  { id: 4, label: 'Four pages', icon: LayoutGrid, cols: 2, rows: 2 },
]

const DEFAULT_PANES = ['/', '/usage', '/todos', '/timetracker']

function makeWorkspace(seq, layout = 2, panes = DEFAULT_PANES) {
  return { id: String(seq), name: `Multitask ${seq}`, layout, panes: [...panes, ...DEFAULT_PANES].slice(0, 4) }
}

function isValid(w) {
  return w && typeof w.id === 'string' && LAYOUTS.some((l) => l.id === w.layout) && Array.isArray(w.panes)
}

// Reads the layouts: from the workspace when it has them, otherwise from what an older version of this page left in
// the browser, otherwise the default. needsSave is true only for the middle case, so the browser's layouts are written
// up once; a brand new PC keeps its default on the screen until the user changes something, rather than filling the
// workspace and the sync with a layout nobody chose.
function load() {
  // A document another workspace's moved item landed in holds the items and nothing else, so the view the page shows
  // and the number new views are counted from are taken from what is there rather than left undefined.
  const saved = kvGet(KEY, null)
  if (saved && Array.isArray(saved.items) && saved.items.length && saved.items.every(isValid))
    return {
      store: {
        active: saved.items.some((w) => w.id === saved.active) ? saved.active : saved.items[0].id,
        seq: Number.isFinite(saved.seq) ? saved.seq : saved.items.reduce((m, w) => Math.max(m, Number(w.id) || 0), 0),
        items: saved.items,
      },
      needsSave: false,
    }

  let first = makeWorkspace(1)
  let needsSave = false
  try {
    const old = JSON.parse(localStorage.getItem(OLD_KEY))
    if (old && LAYOUTS.some((l) => l.id === old.layout) && Array.isArray(old.panes)) {
      first = makeWorkspace(1, old.layout, old.panes)
      needsSave = true
      localStorage.removeItem(OLD_KEY) // taken over; the write below is flushed even if the page closes right away
    }
  } catch { /* keep the default */ }
  return { store: { active: first.id, seq: 1, items: [first] }, needsSave }
}

export default function Multitask() {
  const loaded = useRef(null)
  if (loaded.current === null) loaded.current = load()
  const [store, setStore] = useState(loaded.current.store)
  const lastSent = useRef(JSON.stringify(loaded.current.store))
  const allowed = useLanNav()
  // A multitask view cannot show itself, and LAN-restricted pages stay hidden as in the menu.
  const options = navLinks.filter((l) => l.to !== '/multitask' && isShown(l, allowed))
  const current = store.items.find((w) => w.id === store.active) ?? store.items[0]
  const layout = LAYOUTS.find((l) => l.id === current.layout)

  // Only a real change is written. Opening the page must not save anything: it would count as an edit for the sync,
  // and in a second window it would turn into a version conflict over a change nobody made.
  useEffect(() => {
    const text = JSON.stringify(store)
    if (text === lastSent.current && !loaded.current.needsSave) return
    lastSent.current = text
    loaded.current.needsSave = false
    kvSet(KEY, store)
  }, [store])

  function update(change) {
    setStore((s) => ({ ...s, items: s.items.map((w) => (w.id === s.active ? { ...w, ...change(w) } : w)) }))
  }

  function setPane(index, to) {
    update((w) => ({ panes: w.panes.map((p, i) => (i === index ? to : p)) }))
  }

  const prompt = usePrompt()
  async function rename() {
    const { id, name } = current
    const next = (await prompt('Name', 'Rename multitask', { action: 'Rename', initial: name }))?.trim()
    if (next) setStore((s) => ({ ...s, items: s.items.map((w) => (w.id === id ? { ...w, name: next } : w)) }))
  }

  function addWorkspace() {
    setStore((s) => {
      const seq = Number.isFinite(s.seq) ? s.seq : 0
      const w = makeWorkspace(seq + 1)
      return { active: w.id, seq: seq + 1, items: [...s.items, w] }
    })
  }

  // The page holds the layouts, so a move takes the row out once the copy has landed. A page always keeps one:
  // with a single layout there is nothing to take out.
  function removeWorkspace(id) {
    setStore((s) => {
      const target = id ?? s.active
      if (s.items.length < 2) return s
      const items = s.items.filter((w) => w.id !== target)
      // A deleted multitask leaves its panes' column settings behind in the browser; nothing will read them again,
      // and pane ids are never reused, so they would only pile up.
      for (const name of Object.keys(localStorage))
        if (name.startsWith(`smoke.jira.pane.${target}-`)) localStorage.removeItem(name)
      return { ...s, active: s.active === target ? items[0].id : s.active, items }
    })
  }

  return (
    <div className="workspace">
      <PageShell
        title="Multitask"
        subtitle="Up to four sections side by side. Each set keeps its own sections and layout."
        fill
        sections={store.items.map((w) => ({ key: w.id, label: w.name }))}
        activeSection={current.id}
        onSectionChange={(id) => setStore((s) => ({ ...s, active: id }))}
        actions={
          <>
            <Segmented label="Layout" value={current.layout} onChange={(id) => update(() => ({ layout: id }))}
              options={LAYOUTS.map((l) => ({ value: l.id, label: l.label, icon: l.icon }))} />
            <button className="btn btn-ghost btn-icon" onClick={addWorkspace} title="New multitask" aria-label="New multitask">
              <Plus />
            </button>
            {/* The kebab is on the layout the page is showing: copy it or move it to another workspace, or delete it. */}
            {/* The last view can neither be taken out nor moved out: the kebab keeps only the copy. */}
            <ItemMenu item={{ kind: 'multitask', id: current.id, title: current.name }}
              kebabClassName="" extra={[{ label: 'Rename', onClick: rename }]}
              onDelete={store.items.length > 1 ? () => removeWorkspace(current.id) : undefined}
              canMove={store.items.length > 1} />
          </>
        }
      >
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
              <Link className="btn btn-ghost btn-icon btn-sm" to={to} title="Open alone" aria-label="Open alone"><ExternalLink /></Link>
            </div>
            <iframe title={`Pane ${i + 1}`} src={`${to}?pane=${current.id}-${i}`} />
          </section>
        ))}
      </div>
      </PageShell>
    </div>
  )
}
