import { useCallback, useEffect, useRef, useState } from 'react'
import { Download as DownloadIcon, FolderOpen, Pause, Play, Plus, RotateCcw, X } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import PagePending from '../components/PagePending.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import Dialog from '../components/Dialog.jsx'
import DirectoryPicker from '../components/DirectoryPicker.jsx'
import Field from '../components/Field.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { askConfirm } from '../lib/confirm.js'
import { fmtUtc } from '../lib/dateFmt.js'
import { downloadsApi } from '../lib/downloads.js'
import { bytes, percent, speeds, timeLeft } from '../lib/downloadMath.js'

// The download manager. The queue runs in the backend, so it goes on with this page closed; this page only shows it.

const STATE = { Queued: 'Waiting', Downloading: 'Downloading', Paused: 'Paused', Completed: 'Finished', Failed: 'Failed' }

export default function Downloads() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [data, setData] = useState(null)
  const [error, setError] = useState('')
  const [form, setForm] = useState(null)
  const samples = useRef(new Map())
  const [speed, setSpeed] = useState({})

  const load = useCallback(() => downloadsApi.list().then((r) => {
    setSpeed(speeds(samples.current, r.items, Date.now()))
    setData(r)
    setError('')
  }).catch((e) => setError(e.message)), [])
  useEffect(() => { load() }, [load])
  usePollWhenVisible(load, 1000)

  if (!data) return <PagePending title="Downloads" label="the downloads" error={error} onRetry={load} />

  const act = (action, d) => run(async () => { await downloadsApi[action](d.id); await load() })
  const pause = async (d) => {
    if (!d.resumable && d.received > 0 && !(await askConfirm(`Pause "${d.fileName}"? This server cannot continue a file, so it starts over when you resume.`, { action: 'Pause' }))) return
    act('pause', d)
  }
  const remove = async (d) => {
    const question = d.state === 'Completed'
      ? null // only the entry goes, the file stays
      : `Remove "${d.fileName}"? What was downloaded so far is deleted.`
    if (question && !(await askConfirm(question, { action: 'Remove' }))) return
    act('remove', d)
  }
  const add = () => run(async () => {
    // One address per line; a line is taken out once it is on the list, so a bad one can be corrected and sent again.
    const urls = form.urls.split('\n').map((u) => u.trim()).filter(Boolean)
    for (let i = 0; i < urls.length; i++) {
      try { await downloadsApi.add({ url: urls[i], folder: form.folder, fileName: urls.length === 1 ? form.fileName : '' }) }
      catch (e) {
        setForm({ ...form, urls: urls.slice(i).join('\n') })
        await load()
        throw e
      }
    }
    setForm(null)
    await load()
  })
  const urlCount = form ? form.urls.split('\n').filter((u) => u.trim()).length : 0

  const icon = (d, label, Icon, onClick, danger) => (
    <button className={`btn btn-ghost btn-sm btn-icon${danger ? ' btn-danger' : ''}`} title={label} aria-label={`${label}: ${d.fileName}`} disabled={busy} onClick={onClick}><Icon /></button>
  )

  const status = (d) => {
    const pct = percent(d)
    const size = d.total ? `${bytes(d.received)} of ${bytes(d.total)}` : bytes(d.received)
    const parts = d.state === 'Completed' ? [bytes(d.total ?? 0), fmtUtc(d.completedUtc)]
      : d.state === 'Downloading' ? [size, pct === null ? '' : `${pct}%`, speed[d.id] !== undefined && `${bytes(Math.round(speed[d.id]))}/s`, timeLeft(d, speed[d.id]), d.connections > 1 && `${d.connections} connections`]
        : [d.received > 0 && size, d.received > 0 && pct !== null && `${pct}%`]
    return [STATE[d.state], ...parts].filter(Boolean).join(' · ')
  }

  const working = data.items.filter((d) => d.state === 'Downloading')
  const total = working.reduce((sum, d) => sum + (speed[d.id] ?? 0), 0)
  const newButton = <button className="btn btn-primary" onClick={() => setForm({ urls: '', folder: data.folder, fileName: '' })}><Plus /> New download</button>

  return (
    <PageShell
      title="Downloads"
      subtitle="Three files at a time, each over several connections when the server allows it. Closing Smoke keeps what is there; it goes on at the next start."
      status={working.length > 0 && `${working.length} active${total > 0 ? ` · ${bytes(Math.round(total))}/s` : ''}`}
      actions={data.items.length > 0 && <>
        {data.items.some((d) => d.state === 'Completed') && (
          <button className="btn btn-secondary" title="Takes the finished ones off the list; the files stay" disabled={busy}
            onClick={() => run(async () => { await downloadsApi.clearCompleted(); await load() })}>Clear finished</button>
        )}
        {newButton}
      </>}
    >
      <ErrorText message={error} prefix="Not up to date: " className="mb-16" onRetry={load} />
      <div className="tiles">
        {data.items.map((d) => {
          const pct = percent(d)
          const done = d.state === 'Completed'
          return (
            <div key={d.id} className="list-row stacks">
              <div className="row-text" title={d.url}>
                <div className="list-title">{d.fileName}</div>
                <div className={`list-sub nums${d.state === 'Failed' ? ' text-danger' : ''}`}>{status(d)}</div>
              </div>
              {(d.state === 'Downloading' || d.state === 'Queued') && icon(d, 'Pause', Pause, () => pause(d))}
              {d.state === 'Paused' && icon(d, 'Resume', Play, () => act('resume', d))}
              {d.state === 'Failed' && icon(d, 'Try again', RotateCcw, () => act('resume', d))}
              {icon(d, 'Show in folder', FolderOpen, () => act('reveal', d))}
              {icon(d, done ? 'Remove from list' : 'Remove', X, () => remove(d), !done)}
              {!done && pct !== null && (
                <div className="upload-bar row-full" role="progressbar" aria-label={d.fileName} aria-valuenow={pct} aria-valuemin={0} aria-valuemax={100}><div style={{ width: `${pct}%` }} /></div>
              )}
              <ErrorText message={d.error} className="row-full" />
            </div>
          )
        })}
      </div>
      {data.items.length === 0 && <EmptyState icon={DownloadIcon} title="No downloads yet" action={newButton}>Paste one or more addresses and Smoke fetches them in the background.</EmptyState>}

      {form && (
        <Dialog title="New download" guard onClose={() => setForm(null)} footer={<>
          <button className="btn btn-secondary" onClick={() => setForm(null)}>Cancel</button>
          <button className="btn btn-primary" disabled={busy || urlCount === 0 || !form.folder.trim()} onClick={add}>{urlCount > 1 ? `Download ${urlCount} files` : 'Download'}</button>
        </>}>
          <Field label="Address" hint="One per line for several files.">
            <textarea rows={3} spellCheck={false} data-autofocus placeholder="https://" value={form.urls} onChange={(e) => setForm({ ...form, urls: e.target.value })} />
          </Field>
          <Field label="Save in">
            <DirectoryPicker value={form.folder} onChange={(folder) => setForm((f) => ({ ...f, folder }))} />
          </Field>
          {urlCount <= 1 && (
            <Field label="File name" hint="Leave empty to use the name the server gives.">
              <input value={form.fileName} onChange={(e) => setForm({ ...form, fileName: e.target.value })} />
            </Field>
          )}
        </Dialog>
      )}
    </PageShell>
  )
}
