import { forwardRef, useCallback, useEffect, useImperativeHandle, useRef, useState } from 'react'
import { Rocket, Package, RotateCw, ExternalLink, Play, Square, Plus, Trash2, Settings, Terminal, Folder } from 'lucide-react'
import { hosterApi, hosterStreamPath } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useThrottledLog } from '../lib/useThrottledLog.js'
import DirectoryPicker from '../components/DirectoryPicker.jsx'
import Dialog from '../components/Dialog.jsx'
import HostDialog from '../components/HostDialog.jsx'
import PageShell from '../components/PageShell.jsx'
import StatusDot from '../components/StatusDot.jsx'
import ListRow from '../components/ListRow.jsx'
import ActionButtons from '../components/ActionButtons.jsx'
import Loading from '../components/Loading.jsx'
import PagePending from '../components/PagePending.jsx'

function dash(v) {
  return v && String(v).trim() ? v : '—'
}

// Owns the console buffer so SSE output never re-renders the host list or
// details. Hoster forwards lines through the imperative `append`/`replace`.
const HosterConsole = forwardRef(function HosterConsole(_props, ref) {
  const { text, append, replace } = useThrottledLog()
  useImperativeHandle(ref, () => ({ append, replace }), [append, replace])
  const taRef = useRef(null)

  useEffect(() => {
    if (taRef.current) taRef.current.scrollTop = taRef.current.scrollHeight
  }, [text])

  return <textarea ref={taRef} className="console" readOnly value={text} wrap="off" />
})

export default function Hoster() {
  const [state, setState] = useState(null)
  const [loadError, setLoadError] = useState('')
  const [selectedPort, setSelectedPort] = useState(null)
  const [statusByPort, setStatusByPort] = useState({})
  const [busy, setBusy] = useState(false) // hosts-folder change: blocks the whole page
  const [busyPorts, setBusyPorts] = useState({}) // port -> true while an operation on that host runs
  const [creating, setCreating] = useState(false)
  const [deletePort, setDeletePort] = useState(null) // port awaiting delete confirmation
  const [logLoading, setLogLoading] = useState(false)
  const [dialog, setDialog] = useState(null) // null | { mode: 'new' } | { mode: 'edit', host }
  const [hostsFolderOpen, setHostsFolderOpen] = useState(false)
  const [hostRootDraft, setHostRootDraft] = useState('')
  const toast = useToast()
  const consoleRef = useRef(null)
  const statusTimers = useRef({})

  const refresh = useCallback(async () => {
    try {
      const data = await hosterApi.getState()
      // Keep the previous object when nothing changed, so an SSE state message does not re-render the page.
      setState((prev) => (prev && JSON.stringify(prev) === JSON.stringify(data.state) ? prev : data.state))
      setSelectedPort((prev) => {
        if (prev && data.state.ports.some((p) => p.port === prev)) return prev
        return data.state.ports[0]?.port ?? null
      })
      setLoadError('')
    } catch (e) {
      setLoadError(e.message)
    }
  }, [])

  useEffect(() => { refresh() }, [refresh])

  useEffect(() => {
    if (selectedPort == null) { consoleRef.current?.replace(''); setLogLoading(false); return }
    let active = true
    setLogLoading(true)
    hosterApi.getLog(selectedPort)
      .then((d) => { if (active) consoleRef.current?.replace(d.log || '') })
      .catch(() => {})
      .finally(() => { if (active) setLogLoading(false) })
    return () => { active = false }
  }, [selectedPort])

  useEffect(() => {
    const es = new EventSource(hosterStreamPath())
    es.onmessage = (ev) => {
      try {
        const msg = JSON.parse(ev.data)
        if (msg.type === 'output') consoleRef.current?.append(msg.line)
        else if (msg.type === 'state') refresh()
      } catch { /* ignore malformed frames */ }
    }
    es.onerror = () => { /* auto-reconnects */ }
    return () => es.close()
  }, [refresh])

  // Per-host status shown on the row. Success messages fade after a few seconds;
  // errors stay until the next action on that host.
  function setPortStatus(port, text, ok = true) {
    setStatusByPort((prev) => ({ ...prev, [port]: { text, ok } }))
    clearTimeout(statusTimers.current[port])
    if (ok) {
      statusTimers.current[port] = setTimeout(() => {
        setStatusByPort((prev) =>
          prev[port]?.text === text ? { ...prev, [port]: undefined } : prev,
        )
      }, 5000)
    }
  }

  // Clear pending status fades when the page unmounts.
  useEffect(() => {
    const timers = statusTimers.current
    return () => Object.values(timers).forEach(clearTimeout)
  }, [])

  // A host operation blocks only that host; a null port (hosts folder) blocks the whole page.
  async function run(port, action, fn) {
    if (busy || (port != null && busyPorts[port])) return
    if (port == null) setBusy(true)
    else setBusyPorts((prev) => ({ ...prev, [port]: true }))
    if (port != null) setPortStatus(port, `${action}…`)
    try {
      const data = await fn()
      if (data && data.ports) setState(data)
      else await refresh()
      if (port != null) setPortStatus(port, `${action} — done.`)
      else toast(`${action} — done.`)
    } catch (e) {
      if (port != null) setPortStatus(port, `${action} — ${e.message}`, false)
      toast(e.message, 'error')
      throw e
    } finally {
      if (port == null) setBusy(false)
      else setBusyPorts((prev) => ({ ...prev, [port]: false }))
    }
  }

  const ports = state?.ports ?? []
  const selected = ports.find((p) => p.port === selectedPort) || null

  async function handleCreate({ port, projectDirectory }) {
    setCreating(true)
    try {
      await run(port, `Create host ${port}`, () => hosterApi.addPort(port, projectDirectory))
      setSelectedPort(port)
      setDialog(null)
    } catch { /* status already set */ } finally { setCreating(false) }
  }

  async function handleEdit({ projectDirectory }) {
    const port = dialog.host.port
    try {
      await run(port, 'Save host settings', () => hosterApi.setPortProjectDirectory(port, projectDirectory))
      setDialog(null)
    } catch { /* status already set */ }
  }

  const handlePublish = (port) => run(port, `Publish (port ${port})`, () => hosterApi.publish(port))
  const handlePublishStart = (port) => run(port, `Publish & Start (port ${port})`, () => hosterApi.start(port, { publish: true }))
  const handleStart = (port) => run(port, `Start (port ${port})`, () => hosterApi.start(port))
  const handleRestart = (port) => run(port, `Restart (port ${port})`, () => hosterApi.start(port))
  const handleStop = (port) => run(port, `Stop (port ${port})`, () => hosterApi.stop(port))

  async function confirmDelete() {
    const port = deletePort
    setDeletePort(null)
    try {
      await run(port, `Delete port ${port}`, () => hosterApi.deletePort(port))
    } catch { /* status already set */ }
  }

  function openHostsFolder() {
    setHostRootDraft(state?.hostRoot ?? '')
    setHostsFolderOpen(true)
  }

  async function saveHostRoot() {
    const value = hostRootDraft.trim()
    if (!value || value === state.hostRoot) { setHostsFolderOpen(false); return }
    try {
      await run(null, 'Set hosts folder', () => hosterApi.setHostRoot(value))
      setHostsFolderOpen(false)
    } catch { /* status already set */ }
  }

  function openInBrowser(port, isRunning) {
    if (isRunning) window.open(`http://localhost:${port}`, '_blank')
  }

  // Shared button set for a host row and the matching details header.
  function hostActions(host) {
    const hostBusy = busy || !!busyPorts[host.port]
    return [
      { key: 'publish-start', icon: Rocket, title: 'Publish & Start', onClick: () => handlePublishStart(host.port), disabled: hostBusy },
      { key: 'publish', icon: Package, title: 'Publish only', onClick: () => handlePublish(host.port), disabled: hostBusy },
      host.isRunning
        ? { key: 'restart', icon: RotateCw, title: 'Restart', onClick: () => handleRestart(host.port), disabled: hostBusy }
        : null,
      host.isRunning
        ? { key: 'stop', icon: Square, title: 'Stop', onClick: () => handleStop(host.port), disabled: hostBusy }
        : { key: 'start', icon: Play, title: 'Start', onClick: () => handleStart(host.port), disabled: hostBusy },
      { key: 'open', icon: ExternalLink, title: 'Open in browser', onClick: () => openInBrowser(host.port, host.isRunning), disabled: !host.isRunning },
      { key: 'settings', icon: Settings, title: 'Settings', onClick: () => setDialog({ mode: 'edit', host }), disabled: hostBusy },
      { key: 'delete', icon: Trash2, title: 'Delete', onClick: () => setDeletePort(host.port), disabled: hostBusy, variant: 'danger' },
    ]
  }

  if (!state) return <PagePending title="Hoster" label="the hosts" error={loadError} onRetry={refresh} />

  return (
    <PageShell
      title="Hoster"
      subtitle="Publish and run app instances on local ports."
      fill
      actions={
        <>
          <button className="btn btn-secondary btn-icon" onClick={openHostsFolder} title="Hosts folder"><Settings /></button>
          <button className="btn btn-primary btn-icon" onClick={() => setDialog({ mode: 'new' })} disabled={busy} title="Add host"><Plus /></button>
        </>
      }
    >
    <div className="hoster-page">

      {state.hostRootWarning && (
        <div className="text-secondary mb-16" style={{ color: 'var(--danger)' }}>{state.hostRootWarning}</div>
      )}

      <div className="hoster-list">
        <h2 className="pane-title">Hosts</h2>
        <div className="host-scroll">
          <div className="list">
            {ports.length === 0 && (
              <div className="list-row"><span className="text-secondary">No hosts yet. Add one to get started.</span></div>
            )}
            {ports.map((p) => (
              <ListRow
                key={p.port}
                selected={p.port === selectedPort}
                onClick={() => setSelectedPort(p.port)}
                style={{ cursor: 'pointer', background: p.port === selectedPort ? 'var(--accent-soft)' : undefined }}
                leading={
                  <div className="flex gap-8 items-center">
                    <StatusDot running={p.isRunning} />
                    <span>Port {p.port}</span>
                    <span className="text-secondary">{p.isRunning ? 'running' : 'stopped'}</span>
                    {statusByPort[p.port] && (
                      <span className={`row-status${statusByPort[p.port].ok ? '' : ' error'}`} title={statusByPort[p.port].text}>
                        {statusByPort[p.port].text.split('\n')[0]}
                      </span>
                    )}
                  </div>
                }
                actions={<ActionButtons bare items={hostActions(p)} />}
              />
            ))}
          </div>
        </div>
      </div>

      <div className="hoster-details">
        <div className="flex-between mb-16">
          <h2 className="pane-title" style={{ margin: 0 }}>
            {selected ? `Port ${selected.port}` : 'Details'}
          </h2>
          {selected && <ActionButtons always items={hostActions(selected)} />}
        </div>

        {selected ? (
          <div className="details-body">
            {selected.warning && <div className="text-secondary mb-16" style={{ color: 'var(--danger)' }}>{selected.warning}</div>}
            <div className="detail-grid mb-16">
              <div className="detail-label">Project</div>
              <div className="detail-value">{dash(selected.projectDirectory)}</div>
              <div className="detail-label">Git</div>
              <div className="detail-value">
                {dash(selected.gitBranch && selected.gitCommit ? `${selected.gitBranch} @ ${selected.gitCommit}` : selected.gitBranch || selected.gitCommit)}
              </div>
              <div className="detail-label">Address</div>
              <div className="detail-value">{selected.isRunning ? `http://localhost:${selected.port}` : '—'}</div>
              <div className="detail-label">Comment</div>
              <div className="detail-value">{dash(selected.gitMessage)}</div>
            </div>

            <div className="flex gap-6 items-center mb-8"><Terminal className="icon-muted" /><span className="text-secondary">Console</span></div>
            {logLoading && <Loading label="log" />}
            <HosterConsole ref={consoleRef} />
          </div>
        ) : (
          <p className="text-secondary">Select a host to see its details.</p>
        )}
      </div>

      {dialog?.mode === 'new' && (
        <HostDialog host={null} onSave={handleCreate} onClose={() => setDialog(null)} busy={creating} />
      )}
      {dialog?.mode === 'edit' && (
        <HostDialog host={dialog.host} onSave={handleEdit} onClose={() => setDialog(null)} busy={!!busyPorts[dialog.host.port]} />
      )}

      {deletePort != null && (
        <Dialog
          title={`Delete port ${deletePort}`}
          onClose={() => setDeletePort(null)}
          footer={
            <>
              <button className="btn btn-secondary" onClick={() => setDeletePort(null)}>Cancel</button>
              <button className="btn btn-danger" onClick={confirmDelete}>Delete</button>
            </>
          }
        >
          <p className="text-secondary">This stops the host and permanently deletes its folder.</p>
        </Dialog>
      )}

      {hostsFolderOpen && (
        <Dialog
          title="Hosts folder"
          onClose={() => setHostsFolderOpen(false)}
          footer={
            <>
              <button className="btn btn-secondary" onClick={() => setHostsFolderOpen(false)}>Cancel</button>
              <button className="btn btn-primary" onClick={saveHostRoot} disabled={busy}>Save</button>
            </>
          }
        >
          <div className="field">
            <label className="flex gap-6 items-center"><Folder className="icon-muted" /> Hosts folder</label>
            <DirectoryPicker value={hostRootDraft} onChange={setHostRootDraft} />
            <div className="hint">Where published hosts are stored, one subfolder per port.</div>
          </div>
        </Dialog>
      )}
    </div>
    </PageShell>
  )
}
