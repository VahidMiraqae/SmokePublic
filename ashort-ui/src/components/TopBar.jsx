import { useEffect, useState } from 'react'
import { shortcutsApi } from '../api.js'
import { useToast } from './Toast.jsx'
import { getTopbarIds, moveTopbarId, onTopbarChanged } from '../lib/topbar.js'

// Very narrow bar of one-click shortcuts. Hidden when none are chosen
// (choose them with the pin button on the Shortcuts page).
export default function TopBar() {
  const [items, setItems] = useState([])
  const [ids, setIds] = useState(getTopbarIds)
  const [dragId, setDragId] = useState(null)
  const toast = useToast()

  useEffect(() => {
    const load = () => shortcutsApi.list().then((r) => setItems(r.shortcuts)).catch(() => {})
    load()
    return onTopbarChanged(() => { setIds(getTopbarIds()); load() })
  }, [])

  const shown = ids.map((id) => items.find((s) => s.id === id)).filter(Boolean)
  if (shown.length === 0) return null

  return (
    <div className="topbar">
      {shown.map((s) => (
        <button key={s.id} className="topbar-item" title={s.target}
          draggable
          onDragStart={(e) => { setDragId(s.id); e.dataTransfer.effectAllowed = 'move' }}
          onDragOver={(e) => e.preventDefault()}
          onDrop={(e) => { e.preventDefault(); if (dragId && dragId !== s.id) moveTopbarId(dragId, s.id); setDragId(null) }}
          onDragEnd={() => setDragId(null)}
          style={{ ...(s.color ? { borderBottom: `2px solid ${s.color}`, borderRadius: '4px 4px 0 0' } : {}), ...(dragId === s.id ? { opacity: 0.4 } : {}) }}
          onClick={() => shortcutsApi.run(s.id).catch((e) => toast(e.message, 'error'))}>
          {s.name}
        </button>
      ))}
    </div>
  )
}
