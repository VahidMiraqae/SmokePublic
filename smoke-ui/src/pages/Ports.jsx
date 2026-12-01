import { useCallback, useEffect, useState } from 'react'
import { RefreshCw, Search, Square } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { portsApi } from '../api.js'

export default function Ports() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [tab, setTab] = useState('ports') // 'ports' | 'processes'
  const [ports, setPorts] = useState(null)
  const [processes, setProcesses] = useState(null)
  const [q, setQ] = useState('')

  const fetchAll = useCallback(() => Promise.all([portsApi.listPorts(), portsApi.listProcesses()])
    .then(([p, r]) => { setPorts(p.items); setProcesses(r.items) }), [])
  const load = useCallback(() => run(fetchAll), [run, fetchAll])
  useEffect(() => { load() }, [load])

  const stop = (pid, name) => {
    if (!confirm(`Stop "${name}" (PID ${pid})? Unsaved work in it will be lost.`)) return
    run(async () => { await portsApi.stopProcess(pid); await fetchAll() })
  }

  if (!ports || !processes) return <Loading label="ports" />

  const needle = q.trim().toLowerCase()
  const shownPorts = ports.filter((p) => !needle || `${p.port} ${p.process} ${p.pid} ${p.address}`.toLowerCase().includes(needle))
  const shownProcesses = processes.filter((p) => !needle || `${p.name} ${p.pid}`.toLowerCase().includes(needle))
  const tabButton = (id, label) => (
    <button className={`btn btn-sm ${tab === id ? 'btn-primary' : 'btn-ghost'}`} onClick={() => setTab(id)}>{label}</button>
  )
  const stopButton = (pid, name, canStop) => (
    <button className="btn btn-ghost btn-sm btn-icon btn-danger" disabled={busy || !canStop}
      title={canStop ? 'Stop process' : 'This process cannot be stopped'} onClick={() => stop(pid, name)}><Square /></button>
  )

  return (
    <>
      <PageHeader
        title="Ports & processes"
        subtitle="Ports this PC is listening on, and the programs running on it. Stopping a program can lose its unsaved work."
        actions={<button className="btn btn-ghost" disabled={busy} onClick={load}><RefreshCw /> Refresh</button>}
      />
      {busy && <Loading label="ports" />}
      <div className="flex gap-6 items-center" style={{ marginBottom: 12, flexWrap: 'wrap' }}>
        {tabButton('ports', `Listening ports (${ports.length})`)}
        {tabButton('processes', `Processes (${processes.length})`)}
        <div style={{ flex: 1 }} />
        <Search size={16} />
        <input className="input" style={{ width: 240 }} placeholder={tab === 'ports' ? 'Search ports' : 'Search processes'}
          value={q} onChange={(e) => setQ(e.target.value)} />
      </div>

      {tab === 'ports' ? (
        <>
          <div className="list">
            {shownPorts.map((p) => (
              <ListRow
                key={`${p.protocol}:${p.address}:${p.port}:${p.pid}`}
                actionsAlways
                leading={
                  <div style={{ minWidth: 0 }}>
                    <div style={{ fontWeight: 500 }}>
                      :{p.port} <span className="text-secondary" style={{ fontWeight: 400, fontSize: 12 }}>{p.protocol} {p.address}</span>
                    </div>
                    <div className="text-secondary" style={{ fontSize: 12 }}>{p.process} · PID {p.pid}</div>
                  </div>
                }
                actions={stopButton(p.pid, p.process, p.canStop)}
              />
            ))}
          </div>
          {shownPorts.length === 0 && <p className="text-secondary">{needle ? 'No matching ports.' : 'No listening TCP ports.'}</p>}
        </>
      ) : (
        <>
          <div className="list">
            {shownProcesses.map((p) => (
              <ListRow
                key={p.pid}
                actionsAlways
                leading={
                  <div style={{ minWidth: 0 }}>
                    <div style={{ fontWeight: 500 }}>{p.name}</div>
                    <div className="text-secondary" style={{ fontSize: 12 }}>PID {p.pid} · {p.memoryMb} MB</div>
                  </div>
                }
                actions={stopButton(p.pid, p.name, p.canStop)}
              />
            ))}
          </div>
          {shownProcesses.length === 0 && <p className="text-secondary">{needle ? 'No matching processes.' : 'No processes.'}</p>}
        </>
      )}
    </>
  )
}
