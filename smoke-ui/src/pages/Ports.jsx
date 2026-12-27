import { useState } from 'react'
import { RefreshCw, Square } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ListRow from '../components/ListRow.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import PagePending from '../components/PagePending.jsx'
import SearchField from '../components/SearchField.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useResource } from '../lib/useResource.js'
import { portsApi } from '../api.js'
import { askConfirm } from '../lib/confirm.js'

export default function Ports() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [tab, setTab] = useState('ports') // 'ports' | 'processes'
  const [q, setQ] = useState('')

  const { data, error, reload } = useResource(async () => {
    const [ports, processes] = await Promise.all([portsApi.listPorts(), portsApi.listProcesses()])
    return { ports: ports.items, processes: processes.items }
  })

  const stop = async (pid, name) => {
    if (!(await askConfirm(`Stop "${name}" (PID ${pid})? Unsaved work in it will be lost.`, { action: 'Stop' }))) return
    run(async () => { await portsApi.stopProcess(pid); await reload() }, { onSuccess: () => toast(`"${name}" stopped`, 'success') })
  }

  if (!data) return <PagePending title="Ports & processes" label="ports" error={error} onRetry={reload} />
  const { ports, processes } = data

  const needle = q.trim().toLowerCase()
  const shownPorts = ports.filter((p) => !needle || `${p.port} ${p.process} ${p.pid} ${p.address}`.toLowerCase().includes(needle))
  const shownProcesses = processes.filter((p) => !needle || `${p.name} ${p.pid}`.toLowerCase().includes(needle))
  const stopButton = (pid, name, canStop) => (
    <button className="btn btn-ghost btn-sm btn-icon btn-danger" disabled={busy || !canStop}
      aria-label={`Stop ${name}`}
      title={canStop ? 'Stop process' : 'This process cannot be stopped'} onClick={() => stop(pid, name)}><Square /></button>
  )

  return (
    <PageShell
      title="Ports & processes"
      subtitle="Ports this PC is listening on, and the programs running on it. Stopping a program can lose its unsaved work."
      sections={[{ key: 'ports', label: `Listening ports (${ports.length})` }, { key: 'processes', label: `Processes (${processes.length})` }]}
      activeSection={tab}
      onSectionChange={setTab}
      actions={<button className="btn btn-secondary" disabled={busy} onClick={() => run(reload)}><RefreshCw /> Refresh</button>}
    >
      <ErrorText message={error} prefix="Not refreshed: " />
      <div className="toolbar"><SearchField value={q} onChange={setQ} label={tab === 'ports' ? 'Search ports' : 'Search processes'} /></div>

      {tab === 'ports' ? (
        <>
          <div className="list">
            {shownPorts.map((p) => (
              <ListRow
                key={`${p.protocol}:${p.address}:${p.port}:${p.pid}`}
                actionsAlways
                leading={
                  <div className="row-text">
                    <div>
                      <span className="list-title nums">:{p.port}</span> <span className="list-sub">{p.protocol} {p.address}</span>
                    </div>
                    <div className="list-sub">{p.process} · PID {p.pid}</div>
                  </div>
                }
                actions={stopButton(p.pid, p.process, p.canStop)}
              />
            ))}
          </div>
          {shownPorts.length === 0 && <EmptyState title={needle ? 'No matching ports' : 'No listening TCP ports'} />}
        </>
      ) : (
        <>
          <div className="list">
            {shownProcesses.map((p) => (
              <ListRow
                key={p.pid}
                actionsAlways
                leading={
                  <div className="row-text">
                    <div className="list-title">{p.name}</div>
                    <div className="list-sub">PID {p.pid} · {p.memoryMb} MB</div>
                  </div>
                }
                actions={stopButton(p.pid, p.name, p.canStop)}
              />
            ))}
          </div>
          {shownProcesses.length === 0 && <EmptyState title={needle ? 'No matching processes' : 'No processes'} />}
        </>
      )}
    </PageShell>
  )
}
