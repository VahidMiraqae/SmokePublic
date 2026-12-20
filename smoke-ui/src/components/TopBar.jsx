import { useEffect, useRef, useState } from 'react'
import { shortcutsApi } from '../api.js'
import { useShortcutRun } from '../lib/runShortcut.js'
import ShortcutIcon from './ShortcutIcon.jsx'
import { getTopbarAlign, getTopbarIds, moveTopbarId, onTopbarChanged } from '../lib/topbar.js'

// Pick black or white text, whichever has the higher WCAG contrast against the
// chip colour. The better of the two is always >= ~4.58:1, so text stays readable.
function textOn(color) {
  const m = /^#?([0-9a-f]{6})$/i.exec((color || '').trim())
  if (!m) return null
  const lin = [0, 2, 4].map((i) => {
    const c = parseInt(m[1].slice(i, i + 2), 16) / 255
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
  })
  const L = 0.2126 * lin[0] + 0.7152 * lin[1] + 0.0722 * lin[2]
  return 1.05 / (L + 0.05) > (L + 0.05) / 0.05 ? '#fff' : '#111'
}

// Very narrow bar of one-click shortcuts. Hidden when none are chosen
// (choose them with the pin button on the Shortcuts page).
export default function TopBar() {
  const [items, setItems] = useState([])
  const [ids, setIds] = useState(getTopbarIds)
  const [align, setAlign] = useState(getTopbarAlign)
  const [dragId, setDragId] = useState(null)
  const runShortcut = useShortcutRun()
  const running = useRef(false) // blocks a second launch while one is in flight
  const launch = async (s) => {
    if (running.current) return
    running.current = true
    try { await runShortcut(s) } finally { running.current = false }
  }

  useEffect(() => {
    const load = () => shortcutsApi.list().then((r) => setItems(r.shortcuts)).catch(() => {})
    load()
    return onTopbarChanged(() => { setIds(getTopbarIds()); setAlign(getTopbarAlign()); load() })
  }, [])

  const shown = ids.map((id) => items.find((s) => s.id === id)).filter(Boolean)
  if (shown.length === 0) return null

  return (
    <div className={`topbar${align === 'center' ? ' topbar-center' : align === 'right' ? ' topbar-right' : ''}`}>
      {shown.map((s) => (
        <button key={s.id} className="topbar-item topbar-item-icon" title={s.target}
          draggable
          onDragStart={(e) => { setDragId(s.id); e.dataTransfer.effectAllowed = 'move' }}
          onDragOver={(e) => e.preventDefault()}
          onDrop={(e) => { e.preventDefault(); if (dragId && dragId !== s.id) moveTopbarId(dragId, s.id); setDragId(null) }}
          onDragEnd={() => setDragId(null)}
          style={{ ...(s.color ? { background: s.color, color: textOn(s.color) || undefined } : {}), ...(dragId === s.id ? { opacity: 0.4 } : {}) }}
          onClick={() => launch(s)}>
          <ShortcutIcon s={s} size={14} />
          {s.name}
        </button>
      ))}
    </div>
  )
}
