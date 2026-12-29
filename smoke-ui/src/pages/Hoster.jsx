import { forwardRef, useCallback, useEffect, useImperativeHandle, useRef, useState } from 'react'
import { Rocket, RotateCw, ExternalLink, Play, Square, Plus, Settings, Server } from 'lucide-react'
import { hosterApi, hosterStreamPath } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useThrottledLog } from '../lib/useThrottledLog.js'
import DirectoryPicker from '../components/DirectoryPicker.jsx'
import Dialog from '../components/Dialog.jsx'
import HostDialog from '../components/HostDialog.jsx'
import PageShell from '../components/PageShell.jsx'
import StatusDot from '../components/StatusDot.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import Field from '../components/Field.jsx'
import Loading from '../components/Loading.jsx'
import PagePending from '../components/PagePending.jsx'
import { askConfirm } from '../lib/confirm.js'
import { clickable } from '../lib/clickable.js'

const folderName = (path) => path.split(/[\\/]/).filter(Boolean).pop() ?? path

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

  return <textarea ref={taRef} className="console" readOnly value={text} wrap="off" aria-label="Console" />
})

export default function Hoster() {
  const [state, setState] = useState(null)
  const [loadError, setLoadError] = useState('')
  const [selectedPort, setSelectedPort] = useState(null)
  const [statusByPort, setStatusByPort] = useState({})
  const [busy, setBusy] = useState(false) // hosts-folder change: blocks the whole page
  const [busyPorts, setBusyPorts] = useState({}) // port -> true while an operation on that host runs
  const [creating, setCreating] = useState(false)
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
      .catch((e) => { if (active) consoleRef.current?.replace(`Could not load the log: ${e.message}`) })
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

  // The failure is already shown on the row and as a message.
  const act = (port, action, fn) => run(port, action, fn).catch(() => {})
  const handlePublish = (port) => act(port, 'Publish', () => hosterApi.publish(port))
  const handlePublishStart = (port) => act(port, 'Publish and start', () => hosterApi.start(port, { publish: true }))
  const handleStart = (port) => act(port, 'Start', () => hosterApi.start(port))
  const handleRestart = (port) => act(port, 'Restart', () => hosterApi.start(port))
  const handleStop = (port) => act(port, 'Stop', () => hosterApi.stop(port))

  async function remove(port) {
    if (!(await askConfirm(`Delete port ${port}? This stops the host and permanently deletes its folder.`, { action: 'Delete host' }))) return
    act(port, 'Delete', () => hosterApi.deletePort(port))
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

  // What is done all day is a button; the rest is in the menu of the host.
  function menuFor(host) {
    const hostBusy = busy || !!busyPorts[host.port]
    return [
      { label: 'Publish and start', onClick: () => handlePublishStart(host.port), disabled: hostBusy },
      { label: 'Publish only', onClick: () => handlePublish(host.port), disabled: hostBusy },
      host.isRunning
        ? { label: 'Restart', onClick: () => handleRestart(host.port), disabled: hostBusy }
        : { label: 'Start', onClick: () => handleStart(host.port), disabled: hostBusy },
      host.isRunning && { label: 'Stop', onClick: () => handleStop(host.port), disabled: hostBusy },
      host.isRunning && { label: 'Open in browser', onClick: () => openInBrowser(host.port) },
      { label: 'Settings...', onClick: () => setDialog({ mode: 'edit', host }), disabled: hostBusy },
      { label: 'Delete...', danger: true, onClick: () => remove(host.port), disabled: hostBusy },
    ].filter(Boolean)
  }

  const openInBrowser = (port) => window.open(`http://localhost:${port}`, '_blank')

  if (!state) return <PagePending title="Hoster" label="the hosts" error={loadError} onRetry={refresh} />

  const running = ports.filter((p) => p.isRunning).length
  const selectedBusy = selected && (busy || !!busyPorts[selected.port])
  const commit = selected && (selected.gitBranch && selected.gitCommit ? `${selected.gitBranch} @ ${selected.gitCommit}` : selected.gitBranch || selected.gitCommit)

  return (
    <PageShell
      title="Hoster"
      subtitle="Publish and run app instances on local ports."
      status={ports.length > 0 && `${running} of ${ports.length} running`}
      fill
      actions={
        <>
          <button className="btn btn-ghost btn-icon" onClick={openHostsFolder} title="Hosts folder" aria-label="Hosts folder"><Settings /></button>
          <button className="btn btn-primary" onClick={() => setDialog({ mode: 'new' })} disabled={busy}><Plus /> Add host</button>
        </>
      }
    >
      <ErrorText message={loadError} className="mb-8" onRetry={refresh} />
      <ErrorText message={state.hostRootWarning} className="mb-8" />

      {ports.length === 0 ? (
        <EmptyState icon={Server} title="No hosts yet" action={<button className="btn btn-primary" onClick={() => setDialog({ mode: 'new' })}>Add host</button>} />
      ) : (
        <div className="duo-frame">
          <div className="duo">
            <section className="pane" aria-label="Hosts">
              <div className="pane-scroll lines one cards">
                {ports.map((p) => {
                  const status = statusByPort[p.port]
                  return (
                    <div key={p.port} data-item className={`line clickable${p.port === selectedPort ? ' selected' : ''}`} {...clickable(() => setSelectedPort(p.port))}>
                      <StatusDot running={p.isRunning} title={p.isRunning ? 'Running' : 'Stopped'} />
                      <span className="row-text">
                        <div>{p.port}{p.projectDirectory && <span className="muted"> · {folderName(p.projectDirectory)}</span>}</div>
                        {status
                          ? <div className={`row-status${status.ok ? '' : ' error'}`} title={status.text}>{status.text.split('\n')[0]}</div>
                          : p.gitBranch && <div className="list-sub">{p.gitBranch}</div>}
                      </span>
                      <button className="btn btn-ghost btn-sm btn-icon" disabled={busy || !!busyPorts[p.port]} title={p.isRunning ? 'Stop' : 'Start'} aria-label={p.isRunning ? 'Stop' : 'Start'}
                        onClick={(e) => { e.stopPropagation(); (p.isRunning ? handleStop : handleStart)(p.port) }}>
                        {p.isRunning ? <Square /> : <Play />}
                      </button>
                      <ItemMenu item={{ kind: 'host', id: p.port, title: String(p.port) }} extra={menuFor(p)} />
                    </div>
                  )
                })}
              </div>
            </section>

            <section className="pane" aria-label="Details">
              {selected && (
                <div className="pane-head">
                  <StatusDot running={selected.isRunning} title={selected.isRunning ? 'Running' : 'Stopped'} />
                  <h2>Port {selected.port}</h2>
                  <div className="pane-end">
                    {selected.isRunning && (
                      <>
                        <button className="btn btn-ghost btn-sm btn-icon" onClick={() => openInBrowser(selected.port)} title="Open in browser" aria-label="Open in browser"><ExternalLink /></button>
                        <button className="btn btn-ghost btn-sm btn-icon" onClick={() => handleRestart(selected.port)} disabled={selectedBusy} title="Restart" aria-label="Restart"><RotateCw /></button>
                      </>
                    )}
                    {selected.isRunning
                      ? <button className="btn btn-secondary btn-sm" onClick={() => handleStop(selected.port)} disabled={selectedBusy}><Square /> Stop</button>
                      : <button className="btn btn-secondary btn-sm" onClick={() => handleStart(selected.port)} disabled={selectedBusy}><Play /> Start</button>}
                    <button className="btn btn-secondary btn-sm" onClick={() => handlePublishStart(selected.port)} disabled={selectedBusy} title="Publish, then start"><Rocket /> Publish</button>
                    <ItemMenu item={{ kind: 'host', id: selected.port, title: String(selected.port) }} extra={menuFor(selected)} />
                  </div>
                </div>
              )}
              <div className="pane-body">
                {selected && (
                  <>
                    <ErrorText message={selected.warning} />
                    <dl className="facts">
                      <div><dt>Project</dt><dd>{dash(selected.projectDirectory)}</dd></div>
                      <div><dt>Git</dt><dd>{dash(commit)}</dd></div>
                      {selected.gitMessage && <div><dt>Commit</dt><dd>{selected.gitMessage}</dd></div>}
                    </dl>
                  </>
                )}
                {logLoading && <Loading label="log" />}
                <HosterConsole ref={consoleRef} />
              </div>
            </section>
          </div>
        </div>
      )}

      {dialog?.mode === 'new' && (
        <HostDialog host={null} onSave={handleCreate} onClose={() => setDialog(null)} busy={creating} />
      )}
      {dialog?.mode === 'edit' && (
        <HostDialog host={dialog.host} onSave={handleEdit} onClose={() => setDialog(null)} busy={!!busyPorts[dialog.host.port]} />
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
          <Field label="Folder" hint="Where published hosts are stored, one subfolder per port.">
            <DirectoryPicker value={hostRootDraft} onChange={setHostRootDraft} />
          </Field>
        </Dialog>
      )}
    </PageShell>
  )
}
