import { useCallback, useEffect, useState } from 'react'
import { ChevronLeft, FolderOpen, RefreshCw, Trash2 } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useVisibilityRefresh } from '../lib/useVisibilityRefresh.js'
import { fmtDateTime } from '../lib/dateFmt.js'
import { storageApi } from '../api.js'

// What is using the disk, in the folders that grow without anyone noticing, with a button for the ones that are
// safe to empty and an honest size for the ones that are not. The size a folder shows is measured sharing-aware:
// C:\Windows\WinSxS and the sandbox layers describe the same bytes many times over, so a folder listed as
// "shared" is not using the space it appears to.

export function size(value) {
  if (!value || value < 0) return '0 B'
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  let amount = value
  let unit = 0
  while (amount >= 1024 && unit < units.length - 1) { amount /= 1024; unit += 1 }
  return `${amount >= 100 || unit === 0 ? Math.round(amount) : amount.toFixed(1)} ${units[unit]}`
}

function Bar({ used, total }) {
  const percent = total > 0 ? Math.min(100, Math.round((used / total) * 100)) : 0
  const tone = percent > 92 ? 'var(--danger)' : 'var(--accent)'
  return (
    <div style={{ height: 6, background: 'var(--border)', borderRadius: 3, overflow: 'hidden', marginTop: 6 }}>
      <div style={{ width: `${percent}%`, height: '100%', background: tone }} />
    </div>
  )
}

export default function Disk() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [view, setView] = useState(null)
  const [error, setError] = useState('')
  const [browse, setBrowse] = useState(null)
  const [browsePath, setBrowsePath] = useState('C:\\')

  const load = useCallback(() => storageApi.overview()
    .then((result) => { setView(result); setError('') })
    .catch((e) => setError(e.message)), [])

  useEffect(() => { load() }, [load])
  useVisibilityRefresh(load)

  const measure = () => run(async () => {
    setView(await storageApi.refresh())
    toast('Sizes measured again.', 'success')
  })

  const empty = (target) => {
    if (!confirm(`Empty ${target.title}?\n\n${target.path}\n\nIt holds ${size(target.bytes)}. Anything Windows or a program still needs it downloads again.`)) return
    run(async () => {
      const result = await storageApi.empty(target.key)
      toast(`${target.title}: ${size(result.freedBytes)} freed.`, result.freedBytes > 0 ? 'success' : 'info')
      await load()
    })
  }

  const open = (path) => run(async () => {
    setBrowsePath(path)
    setBrowse(null)
    setBrowse(await storageApi.folders(path))
  })

  if (!view && !error) return <Loading label="disk" />

  return (
    <PageShell
      title="Disk"
      subtitle="What is using the space on this PC, per folder, with an honest size and an emptying button only where one is safe."
      actions={
        <button className="btn btn-ghost" disabled={busy} onClick={measure}>
          <RefreshCw /> {busy ? 'Measuring…' : 'Measure again'}
        </button>
      }
    >
      {error && <p className="text-error">{error}</p>}
      {view && (
        <>
          <section className="section">
            <h2 className="section-title">
              Space
              <span className="text-secondary" style={{ fontSize: 12, fontWeight: 400 }}>
                measured {fmtDateTime(view.measuredAt)}
              </span>
            </h2>
            {/* A card reader or an optical drive reports 0 free of 8 MB and would read as a full disk. */}
            {view.volumes.filter((v) => v.kind === 'fixed' || (v.kind === 'removable' && v.totalBytes > 1e9)).map((volume) => (
              <div key={volume.name} style={{ marginBottom: 12 }}>
                <div className="flex gap-6 items-center" style={{ justifyContent: 'space-between' }}>
                  <span>
                    <strong>{volume.name}</strong>{' '}
                    <span className="text-secondary">{volume.label || volume.kind}{volume.fileSystem ? ` · ${volume.fileSystem}` : ''}</span>
                  </span>
                  <span className="text-secondary" style={{ fontSize: 12 }}>
                    {size(volume.freeBytes)} free of {size(volume.totalBytes)}
                  </span>
                </div>
                <Bar used={volume.totalBytes - volume.freeBytes} total={volume.totalBytes} />
              </div>
            ))}
          </section>

          <section className="section">
            <h2 className="section-title">Folders that grow</h2>
            <div className="list">
              {view.targets.map((target) => (
                <ListRow
                  key={target.key}
                  actionsAlways
                  leading={
                    <div style={{ minWidth: 0 }}>
                      <div style={{ fontWeight: 500 }}>
                        {target.title}{' '}
                        <span className="text-secondary" style={{ fontWeight: 400 }}>{size(target.bytes)}</span>
                        {target.shared && <span className="text-secondary" style={{ fontSize: 12 }}> · shared, not real space</span>}
                        {!target.complete && <span className="text-secondary" style={{ fontSize: 12 }}> · still counting</span>}
                      </div>
                      <div className="text-secondary" style={{ fontSize: 12 }}>{target.path}</div>
                      <div className="text-secondary" style={{ fontSize: 12 }}>
                        {target.what}{target.note ? ` ${target.note}` : ''}
                      </div>
                    </div>
                  }
                  actions={target.clearable ? (
                    <button className="btn btn-ghost btn-sm" disabled={busy || target.bytes === 0} onClick={() => empty(target)}>
                      <Trash2 /> Empty
                    </button>
                  ) : (
                    <span className="text-secondary" style={{ fontSize: 12 }}>Windows owns it</span>
                  )}
                />
              ))}
            </div>
          </section>

          <section className="section">
            <h2 className="section-title">Look inside a folder</h2>
            <div className="flex gap-6 items-center" style={{ marginBottom: 8 }}>
              <button className="btn btn-ghost btn-sm" disabled={busy || !browse?.parent}
                onClick={() => open(browse?.parent ?? 'C:\\')}>
                <ChevronLeft /> Up
              </button>
              <span className="text-secondary" style={{ fontSize: 12 }}>{browse?.path ?? browsePath}</span>
            </div>
            {!browse && <p className="text-secondary">Pick a folder to see which of its subfolders is taking the room.</p>}
            {browse && browse.items.length === 0 && <p className="text-secondary">Nothing but files here.</p>}
            {browse && browse.items.length > 0 && (
              <div className="list">
                {browse.items.map((item) => (
                  <ListRow
                    key={item.path}
                    actionsAlways
                    onClick={() => open(item.path)}
                    leading={
                      <div style={{ minWidth: 0, flex: 1 }}>
                        <div className="flex gap-6 items-center" style={{ justifyContent: 'space-between' }}>
                          <span style={{ fontWeight: 500 }}>{item.name}</span>
                          <span className="text-secondary" style={{ fontSize: 12 }}>
                            {size(item.bytes)}{item.shared ? ' · shared' : ''}{!item.complete ? ' · still counting' : ''}
                          </span>
                        </div>
                        <Bar used={item.bytes} total={browse.items[0].bytes} />
                      </div>
                    }
                    actions={<button className="btn btn-ghost btn-sm btn-icon" onClick={(e) => { e.stopPropagation(); open(item.path) }}><FolderOpen /></button>}
                  />
                ))}
              </div>
            )}
            <p className="text-secondary" style={{ fontSize: 12, marginTop: 8 }}>
              Sizes here are file lengths inside each folder. A folder marked shared describes bytes that are
              already on the disk somewhere else, so it costs nothing extra.
            </p>
          </section>

          {view.changes.length > 0 && (
            <section className="section">
              <h2 className="section-title">What this page emptied</h2>
              <div className="list">
                {view.changes.map((change) => (
                  <ListRow
                    key={change.id}
                    leading={
                      <div style={{ minWidth: 0 }}>
                        <div>{change.what}</div>
                        <div className="text-secondary" style={{ fontSize: 12 }}>{fmtDateTime(change.at)} · {change.detail}</div>
                      </div>
                    }
                  />
                ))}
              </div>
            </section>
          )}
        </>
      )}
    </PageShell>
  )
}
