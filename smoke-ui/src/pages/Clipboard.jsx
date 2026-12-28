import { useEffect, useRef, useState } from 'react'
import { Clipboard as ClipboardIcon, Copy, Pause, Pin, PinOff, Play, Trash2 } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import PagePending from '../components/PagePending.jsx'
import SearchField from '../components/SearchField.jsx'
import { clipboardApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useCopy } from '../lib/useCopy.js'
import { fmtUtc } from '../lib/dateFmt.js'
import { clickable } from '../lib/clickable.js'
import { askConfirm } from '../lib/confirm.js'

export default function Clipboard() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const copy = useCopy()
  const [state, setState] = useState(null)
  const [error, setError] = useState('')
  const [q, setQ] = useState('')
  const sent = useRef(0)     // number of the newest request sent
  const shownId = useRef(0)  // number of the newest response on screen
  // Only a response newer than the one on screen is shown, so a slow poll cannot bring back an older list.
  const show = (id) => (r) => { if (id > shownId.current) { shownId.current = id; setState(r) } }
  // The error stays on the page while the backend is down, instead of a message every 3 seconds.
  const load = () => {
    const id = ++sent.current
    return clipboardApi.list().then((r) => { setError(''); show(id)(r) }, (e) => setError(e.message))
  }
  useEffect(() => {
    load()
    // Skip ticks while the page is hidden; the next visible tick catches up.
    const i = setInterval(() => { if (document.visibilityState !== 'hidden') load() }, 3000)
    return () => clearInterval(i)
  }, []) // eslint-disable-line react-hooks/exhaustive-deps

  if (!state) return <PagePending title="Clipboard" label="the clipboard history" error={error} onRetry={load} />
  const needle = q.trim().toLowerCase()
  const shown = state.items.filter((c) => !needle || c.text.toLowerCase().includes(needle))
  const act = (fn) => { const id = ++sent.current; return run(fn, { onSuccess: show(id) }) }
  const remove = async (c) => {
    if (!(await askConfirm('Delete this clipboard entry? This cannot be undone.', { action: 'Delete' }))) return
    act(() => clipboardApi.remove(c.id))
  }
  const clearUnpinned = async () => {
    const n = state.items.filter((c) => !c.pinned).length
    const hidden = needle ? ' This includes entries hidden by the search.' : ''
    if (!(await askConfirm(`Delete ${n} unpinned ${n === 1 ? 'entry' : 'entries'}?${hidden} Pinned entries are kept. This cannot be undone.`, { action: 'Delete' }))) return
    act(() => clipboardApi.clear())
  }

  return (
    <PageShell title="Clipboard" subtitle="The last 200 texts you copied, encrypted on this PC. Unpinned entries go after 24 hours; passwords from the Vault or a password manager are never kept."
      status={state.paused && <span className="text-warning">Paused</span>}
      nav={<SearchField value={q} onChange={setQ} label="Search clipboard history" />}
      actions={<>
        <button className="btn btn-secondary" title={state.paused ? 'Keep what you copy again' : 'Stop keeping what you copy'} onClick={() => act(() => clipboardApi.pause(!state.paused))} disabled={busy}>
          {state.paused ? <><Play /> Resume</> : <><Pause /> Pause</>}
        </button>
        <button className="btn btn-ghost" onClick={clearUnpinned} disabled={busy || !state.items.some((c) => !c.pinned)}><Trash2 /> Clear unpinned</button>
      </>}>
      <ErrorText message={error} prefix="Not up to date: " />
      <div className="tiles">
        {shown.map((c) => (
          // Selecting a part of the text with the mouse is not a click on the row.
          <div key={c.id} className="list-row clickable" title="Copy" {...clickable(() => { if (!String(window.getSelection())) copy(c.text) })}>
            <div className="clip-body">
              <div className="clip-text mono">{c.text}</div>
              <div className="list-sub">{fmtUtc(c.timeUtc)}</div>
            </div>
            <Copy className="row-hint" aria-hidden="true" />
            <div className="row-actions always" onClick={(e) => e.stopPropagation()}>
              <button className="btn btn-ghost btn-sm btn-icon" title={c.pinned ? 'Unpin' : 'Pin'} aria-label={c.pinned ? 'Unpin' : 'Pin'} aria-pressed={c.pinned}
                onClick={() => act(() => clipboardApi.pin(c.id))} disabled={busy}>{c.pinned ? <PinOff /> : <Pin />}</button>
              <button className="btn btn-ghost btn-sm btn-icon" title="Delete" aria-label="Delete" onClick={() => remove(c)} disabled={busy}><Trash2 /></button>
            </div>
          </div>
        ))}
      </div>
      {shown.length === 0 && (needle
        ? <EmptyState title="No matches" />
        : <EmptyState icon={ClipboardIcon} title="Nothing captured yet">{state.paused ? 'Capture is paused. Resume it to keep what you copy.' : 'Copy some text and it appears here.'}</EmptyState>)}
    </PageShell>
  )
}
