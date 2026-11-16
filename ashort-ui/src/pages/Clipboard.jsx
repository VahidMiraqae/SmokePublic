import { useEffect, useState } from 'react'
import { Copy, Pause, Pin, PinOff, Play, Search, Trash2 } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'
import { clipboardApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'

export default function Clipboard() {
  const toast = useToast()
  const [state, setState] = useState(null)
  const [q, setQ] = useState('')
  useEffect(() => {
    const load = () => clipboardApi.list().then(setState).catch((e) => toast(e.message, 'error'))
    load()
    const i = setInterval(load, 3000)
    return () => clearInterval(i)
  }, [toast])

  if (!state) return <Loading label="clipboard" />
  const needle = q.trim().toLowerCase()
  const shown = state.items.filter((c) => !needle || c.text.toLowerCase().includes(needle))
  const act = (p) => p.then(setState).catch((e) => toast(e.message, 'error'))

  return (
    <>
      <PageHeader title="Clipboard" subtitle="Text you copied while AShort was running (latest 200). Stored on this PC."
        actions={<>
          <button className="btn btn-secondary" onClick={() => act(clipboardApi.pause(!state.paused))}>
            {state.paused ? <><Play /> Resume capture</> : <><Pause /> Pause capture</>}
          </button>
          <button className="btn btn-secondary" onClick={() => act(clipboardApi.clear())}>Clear unpinned</button>
        </>} />
      <div className="flex gap-6 items-center" style={{ marginBottom: 12 }}>
        <Search size={16} />
        <input className="input" style={{ flex: 1 }} placeholder="Search clipboard history" value={q} onChange={(e) => setQ(e.target.value)} />
      </div>
      {shown.map((c) => (
        <div key={c.id} className="flex gap-8 items-center" style={{ padding: '8px 0', borderBottom: '1px solid var(--border)' }}>
          <div style={{ flex: 1, minWidth: 0 }}>
            <div style={{ fontFamily: 'monospace', fontSize: 12, maxHeight: 54, overflow: 'hidden', whiteSpace: 'pre-wrap', wordBreak: 'break-all' }}>{c.text}</div>
            <div className="text-secondary" style={{ fontSize: 11 }}>{new Date(c.timeUtc + (c.timeUtc.endsWith('Z') ? '' : 'Z')).toLocaleString()}</div>
          </div>
          <button className="btn btn-ghost btn-sm btn-icon" title="Copy" onClick={() => navigator.clipboard.writeText(c.text).then(() => toast('Copied', 'success'))}><Copy /></button>
          <button className="btn btn-ghost btn-sm btn-icon" title={c.pinned ? 'Unpin' : 'Pin'} onClick={() => act(clipboardApi.pin(c.id))}>{c.pinned ? <PinOff /> : <Pin />}</button>
          <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete" onClick={() => act(clipboardApi.remove(c.id))}><Trash2 /></button>
        </div>
      ))}
      {shown.length === 0 && <p className="text-secondary">{needle ? 'No matches.' : 'Nothing captured yet. Copy some text.'}</p>}
    </>
  )
}
