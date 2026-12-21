import { forwardRef, useCallback, useEffect, useImperativeHandle, useRef, useState } from 'react'
import { Play, Square, RotateCw, RefreshCw, ExternalLink, Trash2, Plus, Settings, Database, Terminal, Ticket, Download } from 'lucide-react'
import { handoverApi, handoverStreamPath } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useThrottledLog } from '../lib/useThrottledLog.js'
import DirectoryPicker from '../components/DirectoryPicker.jsx'
import Dialog from '../components/Dialog.jsx'
import PageShell from '../components/PageShell.jsx'
import StatusDot from '../components/StatusDot.jsx'
import ListRow from '../components/ListRow.jsx'
import ActionButtons from '../components/ActionButtons.jsx'
import Loading from '../components/Loading.jsx'

function dash(v) {
  return v && String(v).trim() ? v : '—'
}

function formatBytes(n) {
  if (n == null) return '—'
  if (n < 1024) return `${n} B`
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(1)} KB`
  return `${(n / 1024 / 1024).toFixed(1)} MB`
}

// One preview line: which tree the layer runs from, or what the run would create for it.
function TreeLine({ tree }) {
  if (!tree) return null
  if (tree.isWorktree) {
    return (
      <div className="text-secondary">
        worktree: {tree.path}
        {tree.branch ? ` — ${tree.branch} @ ${tree.commit}` : ''}
        {tree.isDirty ? ' — uncommitted changes' : ''}
      </div>
    )
  }
  return <div className="text-secondary">{tree.plan ?? tree.path}</div>
}

// What the handover branch holds for a ticket, read from origin: the run dialog and the
// details pane (after Refresh) show the same rows.
function PreviewGrid({ preview }) {
  return (
    <div className="detail-grid">
      <div className="detail-label">Handover</div>
      <div className="detail-value">
        {preview.handoverFound
          ? 'found'
          : preview.availableTickets?.length
            ? <>not on the branch — tickets on it: {preview.availableTickets.join(', ')}</>
            : 'none — dev worktrees'}
        {preview.note && <span className="text-secondary"> ({preview.note})</span>}
      </div>
      <div className="detail-label">Backend</div>
      <div className="detail-value">
        {preview.backend
          ? `${preview.backend.branch ?? '?'} @ ${preview.backend.commit ?? '?'}`
          : 'no layer in handover.json'}
        <TreeLine tree={preview.backendTree} />
      </div>
      <div className="detail-label">Frontend</div>
      <div className="detail-value">
        {preview.frontend
          ? `${preview.frontend.branch ?? '?'} @ ${preview.frontend.commit ?? '?'}`
          : 'no layer in handover.json'}
        <TreeLine tree={preview.frontendTree} />
      </div>
      <div className="detail-label">SQL</div>
      <div className="detail-value">
        {preview.hasApplySql ? `apply.sql — ${formatBytes(preview.applySqlBytes)}${preview.sqlRevision != null ? `, rev ${preview.sqlRevision}` : ''}` : 'no SQL'}
      </div>
      <div className="detail-label">Removed (trunk)</div>
      <div className="detail-value">
        {preview.removedFiles?.length ? preview.removedFiles.join(', ') : '—'}
        {preview.removedNote && (
          <div style={{ color: 'var(--warning, var(--danger))' }}>{preview.removedNote}</div>
        )}
        {preview.removedFiles?.length ? <div className="hint">Smoke does not touch the trunk mirror.</div> : null}
      </div>
      <div className="detail-label">Files</div>
      <div className="detail-value">{preview.handoverFiles.length ? preview.handoverFiles.join(', ') : '—'}</div>
      {preview.readme && (
        <>
          <div className="detail-label">README</div>
          <div className="detail-value">
            <details>
              <summary className="text-secondary" style={{ cursor: 'pointer' }}>ticket README (from origin)</summary>
              <pre className="console" style={{ maxHeight: 220, overflow: 'auto', whiteSpace: 'pre-wrap', marginTop: 6 }}>{preview.readme}</pre>
            </details>
          </div>
        </>
      )}
    </div>
  )
}

// Owns one console buffer so SSE output never re-renders the host list.
// Handover forwards lines through the imperative `append`/`replace`.
const HandoverConsole = forwardRef(function HandoverConsole(_props, ref) {
  const { text, append, replace } = useThrottledLog()
  useImperativeHandle(ref, () => ({ append, replace }), [append, replace])
  const taRef = useRef(null)

  useEffect(() => {
    if (taRef.current) taRef.current.scrollTop = taRef.current.scrollHeight
  }, [text])

  return <textarea ref={taRef} className="console" readOnly value={text} wrap="off" />
})

const SETTING_FIELDS = [
  ['mainBackendRepo', 'Backend repo', 'Main backend git repo. Ticket worktrees are created from it.'],
  ['backendWorktrees', 'Backend worktrees', 'Where per-ticket backend worktrees live.'],
  ['mainFrontendRepo', 'Frontend repo', 'Main frontend git repo. Ticket worktrees are created from it.'],
  ['frontendWorktrees', 'Frontend worktrees', 'Where per-ticket frontend worktrees live.'],
]

export default function Handover() {
  const [state, setState] = useState(null)
  const [selectedTicket, setSelectedTicket] = useState(null)
  const [busy, setBusy] = useState(false) // settings change: blocks the whole page
  const [busyTickets, setBusyTickets] = useState({}) // ticket -> true while an operation on that host runs
  const [statusByTicket, setStatusByTicket] = useState({})
  const [runOpen, setRunOpen] = useState(false)
  const [ticketDraft, setTicketDraft] = useState('')
  const [applySql, setApplySql] = useState(true)
  const [preview, setPreview] = useState(null)
  const [previewLoading, setPreviewLoading] = useState(false)
  const [previewError, setPreviewError] = useState(null)
  const [settingsOpen, setSettingsOpen] = useState(false)
  const [settingsDraft, setSettingsDraft] = useState(null)
  const [deleteTicket, setDeleteTicket] = useState(null)
  const [sqlTicket, setSqlTicket] = useState(null)
  const [receiveTicket, setReceiveTicket] = useState(null)
  const [ticketPreview, setTicketPreview] = useState(null)
  const [logPart, setLogPart] = useState('backend')
  const [logLoading, setLogLoading] = useState(false)
  const toast = useToast()
  const backendConsoleRef = useRef(null)
  const frontendConsoleRef = useRef(null)
  const receiveConsoleRef = useRef(null)
  const statusTimers = useRef({})
  // The SSE handler reads the current selection from here to avoid a stale closure.
  const selectionRef = useRef({ ticket: null })
  selectionRef.current.ticket = selectedTicket

  const refresh = useCallback(async () => {
    try {
      const data = await handoverApi.getState()
      // Keep the previous object when nothing changed, so an SSE state message does not re-render the page.
      setState((prev) => (prev && JSON.stringify(prev) === JSON.stringify(data) ? prev : data))
      setSelectedTicket((prev) => {
        if (prev && data.hosts.some((h) => h.ticket === prev)) return prev
        return data.hosts[0]?.ticket ?? null
      })
    } catch (e) {
      toast(e.message, 'error')
    }
  }, [toast])

  useEffect(() => { refresh() }, [refresh])

  // Load both consoles when the selected host changes.
  useEffect(() => {
    if (selectedTicket == null) {
      backendConsoleRef.current?.replace('')
      frontendConsoleRef.current?.replace('')
      receiveConsoleRef.current?.replace('')
      setLogLoading(false)
      return
    }
    let active = true
    setLogLoading(true)
    Promise.all([
      handoverApi.getLog(selectedTicket, 'backend'),
      handoverApi.getLog(selectedTicket, 'frontend'),
      handoverApi.getLog(selectedTicket, 'receive'),
    ])
      .then(([b, f, r]) => {
        if (!active) return
        backendConsoleRef.current?.replace(b.log || '')
        frontendConsoleRef.current?.replace(f.log || '')
        receiveConsoleRef.current?.replace(r.log || '')
      })
      .catch(() => {})
      .finally(() => { if (active) setLogLoading(false) })
    return () => { active = false }
  }, [selectedTicket])

  // Preview the ticket as it is typed: debounced and read-only, nothing is resolved or started.
  const ticketNormalized = ticketDraft.trim().toUpperCase()
  useEffect(() => {
    if (!/^[A-Z][A-Z0-9]*-\d+$/.test(ticketNormalized)) {
      setPreview(null)
      setPreviewError(null)
      setPreviewLoading(false)
      return
    }
    let active = true
    const timer = setTimeout(() => {
      setPreviewLoading(true)
      handoverApi.preview(ticketNormalized)
        .then((p) => { if (active) { setPreview(p); setPreviewError(null) } })
        .catch((e) => { if (active) { setPreview(null); setPreviewError(e.message) } })
        .finally(() => { if (active) setPreviewLoading(false) })
    }, 400)
    return () => { active = false; clearTimeout(timer) }
  }, [ticketNormalized])

  // The manifest preview belongs to one ticket; it dies with the selection.
  useEffect(() => { setTicketPreview(null) }, [selectedTicket])

  useEffect(() => {
    const es = new EventSource(handoverStreamPath())
    es.onmessage = (ev) => {
      try {
        const msg = JSON.parse(ev.data)
        if (msg.type === 'output') {
          // Buffer output for the selected host in both consoles, whatever tab is showing.
          if (msg.ticket === selectionRef.current.ticket) {
            backendConsoleRef.current?.append(msg.line)
            frontendConsoleRef.current?.append(msg.line)
            receiveConsoleRef.current?.append(msg.line)
          }
        } else if (msg.type === 'state') refresh()
      } catch { /* ignore malformed frames */ }
    }
    es.onerror = () => { /* auto-reconnects */ }
    return () => es.close()
  }, [refresh])

  // Per-host status shown on the row. Success messages fade after a few seconds;
  // errors stay until the next action on that host.
  function setTicketStatus(ticket, text, ok = true) {
    setStatusByTicket((prev) => ({ ...prev, [ticket]: { text, ok } }))
    clearTimeout(statusTimers.current[ticket])
    if (ok) {
      statusTimers.current[ticket] = setTimeout(() => {
        setStatusByTicket((prev) =>
          prev[ticket]?.text === text ? { ...prev, [ticket]: undefined } : prev,
        )
      }, 5000)
    }
  }

  // Clear pending status fades when the page unmounts.
  useEffect(() => {
    const timers = statusTimers.current
    return () => Object.values(timers).forEach(clearTimeout)
  }, [])

  // A host operation blocks only that host; a null ticket (settings) blocks the whole page.
  async function run(ticket, action, fn) {
    if (busy || (ticket != null && busyTickets[ticket])) return
    if (ticket == null) setBusy(true)
    else setBusyTickets((prev) => ({ ...prev, [ticket]: true }))
    if (ticket != null) setTicketStatus(ticket, `${action}…`)
    try {
      const data = await fn()
      if (data && data.hosts) setState(data)
      else await refresh()
      if (ticket != null) setTicketStatus(ticket, `${action} — done.`)
      else toast(`${action} — done.`)
    } catch (e) {
      if (ticket != null) setTicketStatus(ticket, `${action} — ${e.message}`, false)
      toast(e.message, 'error')
      throw e
    } finally {
      if (ticket == null) setBusy(false)
      else setBusyTickets((prev) => ({ ...prev, [ticket]: false }))
    }
  }

  const hosts = state?.hosts ?? []
  const selected = hosts.find((h) => h.ticket === selectedTicket) || null

  async function submitRun() {
    const ticket = ticketDraft.trim().toUpperCase()
    if (!ticket) return
    if (preview && !preview.handoverFound) return // the branch carries no handover for this key
    setRunOpen(false)
    try {
      await run(null, `Run ${ticket}`, () => handoverApi.run(ticket, { applySql }))
      setTicketDraft('')
      setSelectedTicket(ticket)
    } catch { /* status already set */ }
  }

  const handleStop = (ticket) => run(ticket, `Stop ${ticket}`, () => handoverApi.stop(ticket))
  const handleRepublish = (ticket) => run(ticket, `Republish ${ticket}`, () => handoverApi.republish(ticket))

  // Refresh re-reads the handover from origin for an existing ticket: worktrees and processes untouched.
  function handleRefresh(ticket) {
    return run(ticket, `Refresh ${ticket}`, async () => {
      const preview = await handoverApi.refresh(ticket)
      setTicketPreview(preview)
      return handoverApi.getState()
    })
  }

  async function confirmReceive() {
    const ticket = receiveTicket
    setReceiveTicket(null)
    try {
      await run(ticket, `Receive files ${ticket}`, () => handoverApi.receive(ticket))
    } catch { /* status already set */ }
  }

  async function answerQuestion(ticket, answer) {
    try {
      setState(await handoverApi.answerReceive(ticket, answer))
    } catch (error) {
      toast(error.message, 'error')
    }
  }

  // Cancelling kills the script — an abort, not an answer. Not routed through run(): the
  // receive run holds the per-ticket busy flag, and cancelling must work while it runs.
  async function handleCancelReceive(ticket) {
    try {
      setState(await handoverApi.cancelReceive(ticket))
    } catch (error) {
      toast(error.message, 'error')
    }
  }

  async function confirmApplySql() {
    const ticket = sqlTicket
    setSqlTicket(null)
    try {
      await run(ticket, `Apply SQL ${ticket}`, () => handoverApi.applySql(ticket))
    } catch { /* status already set */ }
  }

  async function confirmDelete() {
    const ticket = deleteTicket
    setDeleteTicket(null)
    try {
      await run(ticket, `Delete ${ticket}`, () => handoverApi.delete(ticket))
      if (selectedTicket === ticket) setSelectedTicket(null)
    } catch { /* status already set */ }
  }

  function openSettings() {
    setSettingsDraft(state?.settings ?? null)
    setSettingsOpen(true)
  }

  async function saveSettings() {
    if (!settingsDraft) { setSettingsOpen(false); return }
    try {
      await run(null, 'Save settings', () => handoverApi.saveSettings(settingsDraft))
      setSettingsOpen(false)
    } catch { /* status already set */ }
  }

  // Shared button set for a host row and the matching details header.
  function hostActions(host) {
    const hostBusy = busy || !!busyTickets[host.ticket]
    return [
      host.isRunning
        ? { key: 'stop', icon: Square, title: 'Stop', onClick: () => handleStop(host.ticket), disabled: hostBusy }
        : { key: 'start', icon: Play, title: 'Start (resolve and run)', onClick: () => handleRepublish(host.ticket), disabled: hostBusy },
      host.isRunning
        ? { key: 'republish', icon: RotateCw, title: 'Republish (pull the latest handover and restart)', onClick: () => handleRepublish(host.ticket), disabled: hostBusy }
        : null,
      {
        key: 'refresh',
        icon: RefreshCw,
        title: 'Refresh: re-read the handover from origin (no restart)',
        onClick: () => handleRefresh(host.ticket),
        disabled: hostBusy || host.receiveRunning,
      },
      {
        key: 'apply-sql',
        icon: Database,
        title: !host.handoverFound || !host.hasApplySql
          ? 'No apply.sql for this ticket'
          : host.isRunning
            ? 'Stop the host before applying SQL'
            : 'Apply apply.sql',
        onClick: () => setSqlTicket(host.ticket),
        disabled: hostBusy || !host.handoverFound || !host.hasApplySql || host.isRunning,
      },
      {
        key: 'receive',
        icon: Download,
        title: !state?.settings?.receiveScriptPath
          ? 'Receive files is disabled: set the Receive-Handover.ps1 path in Handover settings'
          : host.isRunning
            ? 'Stop the host before receiving files'
            : host.receiveRunning
              ? 'Receive is running'
              : 'Receive files: run your Receive-Handover.ps1 (trunk mirror + worktree sync)',
        onClick: () => setReceiveTicket(host.ticket),
        disabled: hostBusy || !state?.settings?.receiveScriptPath || host.isRunning || host.receiveRunning,
      },
      host.receiveRunning
        ? { key: 'cancel-receive', icon: Square, title: 'Cancel the receive run (kills the script — an abort, not an answer)', onClick: () => handleCancelReceive(host.ticket) }
        : null,
      { key: 'open', icon: ExternalLink, title: 'Open frontend in browser', onClick: () => window.open(host.frontendUrl, '_blank'), disabled: !host.frontendRunning },
      { key: 'delete', icon: Trash2, title: 'Delete', onClick: () => setDeleteTicket(host.ticket), disabled: hostBusy, variant: 'danger' },
    ]
  }

  if (!state) return <Loading label="handover" className="mt-16" />

  return (
    <PageShell
      title="Handover"
      subtitle="Run a Jira ticket's backend, frontend and SQL handover locally."
      fill
      actions={
        <>
          <button className="btn btn-secondary btn-icon" onClick={openSettings} title="Settings"><Settings /></button>
          <button className="btn btn-primary btn-icon" onClick={() => setRunOpen(true)} disabled={busy} title="Run ticket"><Plus /></button>
        </>
      }
    >
    <div className="hoster-page">

      <div className="hoster-list">
        <h2 className="pane-title">Tickets</h2>
        <div className="host-scroll">
          <div className="list">
            {hosts.length === 0 && (
              <div className="list-row"><span className="text-secondary">No hosts yet. Add a ticket to get started.</span></div>
            )}
            {hosts.map((h) => (
              <ListRow
                key={h.ticket}
                selected={h.ticket === selectedTicket}
                onClick={() => setSelectedTicket(h.ticket)}
                style={{ cursor: 'pointer', background: h.ticket === selectedTicket ? 'var(--accent-soft)' : undefined }}
                leading={
                  <div className="flex gap-8 items-center">
                    <StatusDot running={h.isRunning} />
                    <span>{h.ticket}</span>
                    <span className="text-secondary">
                      {h.isRunning ? 'running' : 'stopped'}
                      {h.backendRunning && !h.frontendRunning && ' (backend only)'}
                    </span>
                    {h.pendingReceiveQuestion && (
                      <span className="row-status" title={h.pendingReceiveQuestion}>answer needed</span>
                    )}
                    {statusByTicket[h.ticket] && (
                      <span className={`row-status${statusByTicket[h.ticket].ok ? '' : ' error'}`} title={statusByTicket[h.ticket].text}>
                        {statusByTicket[h.ticket].text.split('\n')[0]}
                      </span>
                    )}
                  </div>
                }
                actions={<ActionButtons bare items={hostActions(h)} />}
              />
            ))}
          </div>
        </div>
      </div>

      <div className="hoster-details">
        <div className="flex-between mb-16">
          <h2 className="pane-title" style={{ margin: 0 }}>
            {selected ? selected.ticket : 'Details'}
          </h2>
          {selected && <ActionButtons always items={hostActions(selected)} />}
        </div>

        {selected ? (
          <div className="details-body">
            {selected.warning && <div className="text-secondary mb-16" style={{ color: 'var(--warning, var(--danger))' }}>{selected.warning}</div>}
            {selected.pendingReceiveQuestion && (
              <div className="mb-16" style={{ border: '1px solid var(--warning, var(--danger))', borderRadius: 6, padding: '8px 10px' }}>
                <div className="mb-8">Receive-Handover.ps1 is asking: {selected.pendingReceiveQuestion}</div>
                <div className="flex gap-8">
                  <button className="btn btn-primary" onClick={() => answerQuestion(selected.ticket, 'y')}>Yes</button>
                  <button className="btn btn-secondary" onClick={() => answerQuestion(selected.ticket, 'n')}>No</button>
                </div>
              </div>
            )}
            <div className="detail-grid mb-16">
              <div className="detail-label">Backend</div>
              <div className="detail-value">
                {dash(selected.backendDirectory)}
                {(selected.backendBranch || selected.backendCommit) && (
                  <span className="text-secondary"> — {dash(selected.backendBranch)} @ {dash(selected.backendCommit)}</span>
                )}
              </div>
              <div className="detail-label">Frontend</div>
              <div className="detail-value">
                {dash(selected.frontendDirectory)}
                {(selected.frontendBranch || selected.frontendCommit) && (
                  <span className="text-secondary"> — {dash(selected.frontendBranch)} @ {dash(selected.frontendCommit)}</span>
                )}
              </div>
              <div className="detail-label">Addresses</div>
              <div className="detail-value">
                {selected.isRunning
                  ? <>backend {selected.backendUrl} · frontend <a href={selected.frontendUrl} target="_blank" rel="noreferrer">{selected.frontendUrl}</a></>
                  : '—'}
              </div>
              <div className="detail-label">Handover</div>
              <div className="detail-value">{selected.handoverFound ? 'found' : 'none — dev worktrees'}</div>
              <div className="detail-label">SQL</div>
              <div className="detail-value" style={selected.sqlChanged ? { color: 'var(--warning, var(--danger))' } : undefined}>
                {selected.sqlState}
                {!selected.sqlChanged && selected.sqlAppliedUtc ? ` — applied ${new Date(selected.sqlAppliedUtc).toLocaleString()}` : ''}
              </div>
              <div className="detail-label">Receive</div>
              <div className="detail-value">
                {selected.lastReceiveUtc
                  ? <>last {new Date(selected.lastReceiveUtc).toLocaleString()}{selected.lastReceiveCommit ? ` @ ${selected.lastReceiveCommit.slice(0, 10)}` : ''}{selected.lastReceiveSummary ? ` — ${selected.lastReceiveSummary}` : ''}</>
                  : 'never'}
              </div>
            </div>

            {ticketPreview && ticketPreview.ticket === selected.ticket && (
              <div className="mb-16">
                <h3 style={{ margin: '0 0 6px' }}>Manifest (from origin)</h3>
                <PreviewGrid preview={ticketPreview} />
              </div>
            )}

            <div className="flex gap-6 items-center mb-8">
              <Terminal className="icon-muted" />
              <button className="btn btn-secondary" onClick={() => setLogPart('backend')} disabled={logPart === 'backend'}>Backend</button>
              <button className="btn btn-secondary" onClick={() => setLogPart('frontend')} disabled={logPart === 'frontend'}>Frontend</button>
              <button className="btn btn-secondary" onClick={() => setLogPart('receive')} disabled={logPart === 'receive'}>Receive</button>
              {logLoading && <Loading label="log" />}
            </div>
            <div style={{ flex: '1 1 auto', minHeight: 0, display: logPart === 'backend' ? 'flex' : 'none' }}>
              <HandoverConsole ref={backendConsoleRef} />
            </div>
            <div style={{ flex: '1 1 auto', minHeight: 0, display: logPart === 'frontend' ? 'flex' : 'none' }}>
              <HandoverConsole ref={frontendConsoleRef} />
            </div>
            <div style={{ flex: '1 1 auto', minHeight: 0, display: logPart === 'receive' ? 'flex' : 'none' }}>
              <HandoverConsole ref={receiveConsoleRef} />
            </div>
          </div>
        ) : (
          <p className="text-secondary">Select a host to see its details.</p>
        )}
      </div>

      {runOpen && (
        <Dialog
          title="Run ticket"
          onClose={() => setRunOpen(false)}
          footer={
            <>
              <button className="btn btn-secondary" onClick={() => setRunOpen(false)}>Cancel</button>
              <button className="btn btn-primary" onClick={submitRun} disabled={!ticketDraft.trim() || busy || (preview && !preview.handoverFound)}>Run</button>
            </>
          }
        >
          <div className="field">
            <label className="flex gap-6 items-center"><Ticket className="icon-muted" /> Jira ticket</label>
            <input
              value={ticketDraft}
              onChange={(e) => setTicketDraft(e.target.value)}
              placeholder="SLWEB-13111"
              autoFocus
              onKeyDown={(e) => { if (e.key === 'Enter') submitRun() }}
            />
            <div className="hint">
              Creates a worktree for each layer — from the handover when the ticket lists it, from dev
              otherwise — copies appsettings into the backend tree and starts both apps on free ports.
            </div>
          </div>
          {(previewLoading || previewError || preview) && (
            <div className="field">
              <label>Preview</label>
              {previewLoading && <div className="hint">Looking…</div>}
              {previewError && <div className="hint" style={{ color: 'var(--danger)' }}>{previewError}</div>}
              {preview && !previewLoading && (
                <>
                  <PreviewGrid preview={preview} />
                  {!preview.handoverFound && (
                    <div className="hint" style={{ color: 'var(--warning, var(--danger))' }}>
                      The branch carries no handover for this key — pick one of the tickets listed above.
                    </div>
                  )}
                </>
              )}
            </div>
          )}
          <label className="flex gap-6 items-center">
            <input type="checkbox" checked={applySql} onChange={(e) => setApplySql(e.target.checked)} />
            Apply SQL: run the ticket's apply.sql against its database before starting
          </label>
        </Dialog>
      )}

      {settingsOpen && settingsDraft && (
        <Dialog
          title="Handover settings"
          onClose={() => setSettingsOpen(false)}
          footer={
            <>
              <button className="btn btn-secondary" onClick={() => setSettingsOpen(false)}>Cancel</button>
              <button className="btn btn-primary" onClick={saveSettings} disabled={busy}>Save</button>
            </>
          }
        >
          {SETTING_FIELDS.map(([key, label, hint]) => (
            <div className="field" key={key}>
              <label>{label}</label>
              <DirectoryPicker value={settingsDraft[key]} onChange={(v) => setSettingsDraft({ ...settingsDraft, [key]: v })} />
              <div className="hint">{hint}</div>
            </div>
          ))}
          <div className="field">
            <label>Handover branch</label>
            <input
              value={settingsDraft.handoverBranch}
              onChange={(e) => setSettingsDraft({ ...settingsDraft, handoverBranch: e.target.value })}
            />
            <div className="hint">Orphan branch in the backend repo carrying handover.json and apply.sql per ticket.</div>
          </div>
          <div className="field">
            <label>Receive-Handover.ps1</label>
            <input
              value={settingsDraft.receiveScriptPath ?? ''}
              onChange={(e) => setSettingsDraft({ ...settingsDraft, receiveScriptPath: e.target.value })}
              placeholder="D:\path\to\your\Receive-Handover.ps1"
            />
            <div className="hint">
              Your own configured copy of the script (the five variables filled in). Smoke runs this copy,
              never the one on the branch. While empty, Receive files is disabled.
            </div>
          </div>
          <label className="flex gap-6 items-center">
            <input
              type="checkbox"
              checked={!!settingsDraft.autoReceiveAfterResolve}
              onChange={(e) => setSettingsDraft({ ...settingsDraft, autoReceiveAfterResolve: e.target.checked })}
            />
            Run it automatically after a resolve lands a new handover commit (only while the host is stopped)
          </label>
        </Dialog>
      )}

      {sqlTicket != null && (
        <Dialog
          title={`Apply SQL for ${sqlTicket}`}
          onClose={() => setSqlTicket(null)}
          footer={
            <>
              <button className="btn btn-secondary" onClick={() => setSqlTicket(null)}>Cancel</button>
              <button className="btn btn-primary" onClick={confirmApplySql}>Apply</button>
            </>
          }
        >
          <p className="text-secondary">
            Runs the ticket's apply.sql against the database from appsettings.Development.json.
            The host must be stopped; restart it afterwards so the Setup cache is fresh. Any other
            host running against the same database must be stopped first.
          </p>
        </Dialog>
      )}

      {receiveTicket != null && (
        <Dialog
          title={`Receive files for ${receiveTicket}`}
          onClose={() => setReceiveTicket(null)}
          footer={
            <>
              <button className="btn btn-secondary" onClick={() => setReceiveTicket(null)}>Cancel</button>
              <button className="btn btn-primary" onClick={confirmReceive} disabled={busy}>Run</button>
            </>
          }
        >
          <p className="text-secondary">
            Runs your configured Receive-Handover.ps1 with <code>-Ticket {receiveTicket}</code>: it syncs the
            handover and feature worktrees and copies the ticket's SQL files into your trunk mirror, deleting
            the files under "removed". It never runs SQL and never counts as applying it. The host must be
            stopped; the script may ask questions — answer them with the Yes/No buttons, they are never
            answered for you.
          </p>
        </Dialog>
      )}

      {deleteTicket != null && (
        <Dialog
          title={`Delete ${deleteTicket}`}
          onClose={() => setDeleteTicket(null)}
          footer={
            <>
              <button className="btn btn-secondary" onClick={() => setDeleteTicket(null)}>Cancel</button>
              <button className="btn btn-danger" onClick={confirmDelete}>Delete</button>
            </>
          }
        >
          <p className="text-secondary">This stops the host and removes it from the list. Worktrees and repositories are not touched.</p>
        </Dialog>
      )}
    </div>
    </PageShell>
  )
}