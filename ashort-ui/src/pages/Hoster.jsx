import { useEffect, useRef, useState, useCallback } from 'react'
import { Rocket, ExternalLink, Play, Square, Plus, Trash2, Settings, Terminal, Folder } from 'lucide-react'
import { hosterApi, hosterStreamPath } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import DirectoryPicker from '../components/DirectoryPicker.jsx'
import Dialog from '../components/Dialog.jsx'
import HostDialog from '../components/HostDialog.jsx'

function dash(v) {
  return v && String(v).trim() ? v : '\u2014'
}

export default function Hoster() {
  const [state, setState] = useState(null)
  const [selectedPort, setSelectedPort] = useState(null)
  const [logText, setLogText] = useState('')
  const [statusByPort, setStatusByPort] = useState({})
  const [busy, setBusy] = useState(false)
  const [dialog, setDialog] = useState(null) // null | { mode: 'new' } | { mode: 'edit', host }
  const [hostsFolderOpen, setHostsFolderOpen] = useState(false)
  const [hostRootDraft, setHostRootDraft] = useState('')
  const toast = useToast()
  const consoleRef = useRef(null)

  const refresh = useCallback(async () => {
    try {
      const data = await hosterApi.getState()
      setState(data.state)
      setSelectedPort((prev) => {
        if (prev && data.state.ports.some((p) => p.port === prev)) return prev
        return data.state.ports[0]?.port ?? null
      })
    } catch (e) {
      toast(e.message, 'error')
    }
  }, [toast])

  useEffect(() => { refresh() }, [refresh])

  useEffect(() => {
    if (selectedPort == null) { setLogText(''); return }
    let active = true
    hosterApi.getLog(selectedPort).then((d) => { if (active) setLogText(d.log || '') }).catch(() => {})
    return () => { active = false }
  }, [selectedPort])

  useEffect(() => {
    const es = new EventSource(hosterStreamPath())
    es.onmessage = (ev) => {
      try {
        const msg = JSON.parse(ev.data)
        if (msg.type === 'output') setLogText((prev) => (prev + msg.line + '\n').slice(-200000))
        else if (msg.type === 'state') refresh()
      } catch { /* ignore malformed frames */ }
    }
    es.onerror = () => { /* auto-reconnects */ }
    return () => es.close()
  }, [refresh])

  useEffect(() => {
    if (consoleRef.current) consoleRef.current.scrollTop = consoleRef.current.scrollHeight
  }, [logText])

  // Per-host status shown on the row. Success messages fade after a few seconds;
  // errors stay until the next action on that host.
  function setPortStatus(port, text, ok = true) {
    setStatusByPort((prev) => ({ ...prev, [port]: { text, ok } }))
    if (ok) {
      setTimeout(() => {
        setStatusByPort((prev) =>
          prev[port]?.text === text ? { ...prev, [port]: undefined } : prev,
        )
      }, 5000)
    }
  }

  async function run(port, action, fn) {
    if (busy) return
    setBusy(true)
    if (port != null) setPortStatus(port, `${action}\u2026`)
    try {
      const data = await fn()
      if (data && data.ports) setState(data)
      else await refresh()
      if (port != null) setPortStatus(port, `${action} \u2014 done.`)
      else toast(`${action} \u2014 done.`)
    } catch (e) {
      if (port != null) setPortStatus(port, `${action} \u2014 ${e.message}`, false)
      toast(e.message, 'error')
      throw e
    } finally {
      setBusy(false)
    }
  }

  const ports = state?.ports ?? []
  const selected = ports.find((p) => p.port === selectedPort) || null

  async function handleCreate({ port, projectDirectory }) {
    try {
      await run(port, `Create host ${port}`, () => hosterApi.addPort(port, projectDirectory))
      setSelectedPort(port)
      setDialog(null)
    } catch { /* status already set */ }
  }

  async function handleEdit({ projectDirectory }) {
    try {
      await run(selectedPort, 'Save host settings', () => hosterApi.setPortProjectDirectory(selectedPort, projectDirectory))
      setDialog(null)
    } catch { /* status already set */ }
  }

  const handlePublishStart = (port) => run(port, `Publish & Start (port ${port})`, () => hosterApi.start(port, { publish: true }))
  const handleStart = (port) => run(port, `Start (port ${port})`, () => hosterApi.start(port))
  const handleStop = (port) => run(port, `Stop (port ${port})`, () => hosterApi.stop(port))

  async function handleDelete(port) {
    if (!confirm(`Delete port ${port}? This stops the host and permanently deletes its folder.`)) return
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

  function Actions({ host }) {
    return (
      <div className="row-actions" onClick={(e) => e.stopPropagation()}>
        <button className="btn btn-ghost btn-icon" onClick={() => handlePublishStart(host.port)} disabled={busy} title="Publish & Start"><Rocket /></button>
        {host.isRunning
          ? <button className="btn btn-ghost btn-icon" onClick={() => handleStop(host.port)} disabled={busy} title="Stop"><Square /></button>
          : <button className="btn btn-ghost btn-icon" onClick={() => handleStart(host.port)} disabled={busy} title="Start"><Play /></button>}
        <button className="btn btn-ghost btn-icon" onClick={() => openInBrowser(host.port, host.isRunning)} disabled={!host.isRunning} title="Open in browser"><ExternalLink /></button>
        <button className="btn btn-ghost btn-icon" onClick={() => setDialog({ mode: 'edit', host })} disabled={busy} title="Settings"><Settings /></button>
        <button className="btn btn-danger btn-icon" onClick={() => handleDelete(host.port)} disabled={busy} title="Delete"><Trash2 /></button>
      </div>
    )
  }

  if (!state) return <p className="text-secondary mt-16">Loading hoster\u2026</p>

  return (
    <div className="hoster-page">
      <div className="page-header">
        <div>
          <h1>Hoster</h1>
          <div className="subtitle">Publish and run app instances on local ports.</div>
        </div>
        <div className="flex gap-6">
          <button className="btn btn-secondary btn-icon" onClick={openHostsFolder} title="Hosts folder"><Settings /></button>
          <button className="btn btn-primary btn-icon" onClick={() => setDialog({ mode: 'new' })} disabled={busy} title="Add host"><Plus /></button>
        </div>
      </div>

      <div className="hoster-list">
        <h2 className="pane-title">Hosts</h2>
        <div className="host-scroll">
          <div className="list">
            {ports.length === 0 && <div className="list-row"><span className="text-secondary">No hosts yet. Add one to get started.</span></div>}
            {ports.map((p) => (
              <div
                key={p.port}
                className={`list-row${p.port === selectedPort ? ' selected' : ''}`}
                style={{ cursor: 'pointer', background: p.port === selectedPort ? 'var(--accent-soft)' : undefined }}
                onClick={() => setSelectedPort(p.port)}
              >
                <div className="flex gap-8 items-center">
                  <span className={`dot${p.isRunning ? ' running' : ''}`} />
                  <span>Port {p.port}</span>
                  <span className="text-secondary">{p.isRunning ? 'running' : 'stopped'}</span>
                  {statusByPort[p.port] && (
                    <span className={`row-status${statusByPort[p.port].ok ? '' : ' error'}`}>
                      {statusByPort[p.port].text}
                    </span>
                  )}
                </div>
                <Actions host={p} />
              </div>
            ))}
          </div>
        </div>
      </div>

      <div className="hoster-details">
        <div className="flex-between mb-16">
          <h2 className="pane-title" style={{ margin: 0 }}>
            {selected ? `Port ${selected.port}` : 'Details'}
          </h2>
          {selected && (
            <div className="row-actions always">
              <button className="btn btn-ghost btn-icon" onClick={() => handlePublishStart(selected.port)} disabled={busy} title="Publish & Start"><Rocket /></button>
              {selected.isRunning
                ? <button className="btn btn-ghost btn-icon" onClick={() => handleStop(selected.port)} disabled={busy} title="Stop"><Square /></button>
                : <button className="btn btn-ghost btn-icon" onClick={() => handleStart(selected.port)} disabled={busy} title="Start"><Play /></button>}
              <button className="btn btn-ghost btn-icon" onClick={() => openInBrowser(selected.port, selected.isRunning)} disabled={!selected.isRunning} title="Open in browser"><ExternalLink /></button>
              <button className="btn btn-ghost btn-icon" onClick={() => setDialog({ mode: 'edit', host: selected })} disabled={busy} title="Settings"><Settings /></button>
              <button className="btn btn-danger btn-icon" onClick={() => handleDelete(selected.port)} disabled={busy} title="Delete"><Trash2 /></button>
            </div>
          )}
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
              <div className="detail-label">Comment</div>
              <div className="detail-value">{dash(selected.gitMessage)}</div>
            </div>

            <div className="flex gap-6 items-center mb-8"><Terminal className="icon-muted" /><span className="text-secondary">Console</span></div>
            <textarea ref={consoleRef} className="console" readOnly value={logText} wrap="off" />
          </div>
        ) : (
          <p className="text-secondary">Select a host to see its details.</p>
        )}
      </div>

      {dialog?.mode === 'new' && (
        <HostDialog
          host={null}
          onSave={handleCreate}
          onClose={() => setDialog(null)}
          busy={busy}
        />
      )}
      {dialog?.mode === 'edit' && (
        <HostDialog
          host={dialog.host}
          onSave={handleEdit}
          onClose={() => setDialog(null)}
          busy={busy}
        />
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
  )
}
