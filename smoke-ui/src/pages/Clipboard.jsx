import { useEffect, useRef, useState } from 'react'
import { Copy, Pause, Pin, PinOff, Play, Search, Trash2 } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'
import { clipboardApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'

export default function Clipboard() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [state, setState] = useState(null)
  const [q, setQ] = useState('')
  const sent = useRef(0)     // number of the newest request sent
  const shownId = useRef(0)  // number of the newest response on screen
  const failing = useRef(false)
  // Only a response newer than the one on screen is shown, so a slow poll cannot bring back an older list.
  const show = (id) => (r) => { if (id > shownId.current) { shownId.current = id; setState(r) } }
  useEffect(() => {
    const load = () => {
      const id = ++sent.current
      clipboardApi.list().then((r) => { failing.current = false; show(id)(r) }, (e) => {
        if (!failing.current) toast(e.message, 'error') // once while the backend is down, not every 3 seconds
        failing.current = true
      })
    }
    load()
    // Skip ticks while the page is hidden; the next visible tick catches up.
    const i = setInterval(() => { if (document.visibilityState !== 'hidden') load() }, 3000)
    return () => clearInterval(i)
  }, [toast])

  if (!state) return <Loading label="clipboard" />
  const needle = q.trim().toLowerCase()
  const shown = state.items.filter((c) => !needle || c.text.toLowerCase().includes(needle))
  const act = (fn) => { const id = ++sent.current; return run(fn, { onSuccess: show(id) }) }
  const remove = (c) => {
    if (!confirm('Delete this clipboard entry? This cannot be undone.')) return
    act(() => clipboardApi.remove(c.id))
  }
  const clearUnpinned = () => {
    const n = state.items.filter((c) => !c.pinned).length
    const hidden = needle ? ' This includes entries hidden by the search.' : ''
    if (!confirm(`Delete ${n} unpinned ${n === 1 ? 'entry' : 'entries'}?${hidden} Pinned entries are kept. This cannot be undone.`)) return
    act(() => clipboardApi.clear())
  }

  return (
    <>
      <PageHeader title="Clipboard" subtitle="Text you copied while Smoke was running. Latest 200, up to 20,000 characters each; unpinned entries go after 24 hours. Encrypted on this PC. Password-manager, Vault and message-window copies are not kept."
        actions={<>
          <button className="btn btn-secondary" onClick={() => act(() => clipboardApi.pause(!state.paused))} disabled={busy}>
            {state.paused ? <><Play /> Resume capture</> : <><Pause /> Pause capture</>}
          </button>
          <button className="btn btn-secondary" onClick={clearUnpinned} disabled={busy || !state.items.some((c) => !c.pinned)}>Clear unpinned</button>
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
          <button className="btn btn-ghost btn-sm btn-icon" title="Copy" onClick={() => navigator.clipboard.writeText(c.text).then(() => toast('Copied', 'success'), (e) => toast(`Copy failed: ${e.message}`, 'error'))}><Copy /></button>
          <button className="btn btn-ghost btn-sm btn-icon" title={c.pinned ? 'Unpin' : 'Pin'} onClick={() => act(() => clipboardApi.pin(c.id))} disabled={busy}>{c.pinned ? <PinOff /> : <Pin />}</button>
          <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete" onClick={() => remove(c)} disabled={busy}><Trash2 /></button>
        </div>
      ))}
      {shown.length === 0 && <p className="text-secondary">{needle ? 'No matches.' : 'Nothing captured yet. Copy some text.'}</p>}
    </>
  )
}
