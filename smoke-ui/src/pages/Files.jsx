import { useCallback, useEffect, useState } from 'react'
import { Pause, Pencil, Play, Plus, RefreshCw, Square, Trash2, X } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'
import ErrorText from '../components/ErrorText.jsx'
import DirectoryPicker from '../components/DirectoryPicker.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { filesApi } from '../api.js'
import { askConfirm } from '../lib/confirm.js'
import Field from '../components/Field.jsx'

// File plans: a named list of copy and move steps that run one after another. The use it was built for is a big
// folder going out to an external drive and something else coming in when that is finished, so the run shows where
// it has got to and can be paused, cancelled and started again - a copy that is already there is skipped, and a move
// that was stopped between its copy and its source is finished off, so neither costs anything to restart.

const BUSY = new Set(['running', 'paused'])

const STATE_LABEL = {
  idle: 'Not running',
  running: 'Running',
  paused: 'Paused',
  done: 'Finished',
  failed: 'Failed',
  cancelled: 'Cancelled',
}

const STEP_LABEL = { pending: 'Waiting', running: 'Working', done: 'Done', failed: 'Failed', cancelled: 'Cancelled' }

function bytes(value) {
  if (value === null || value === undefined) return ''
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  let n = value
  let i = 0
  while (n >= 1024 && i < units.length - 1) { n /= 1024; i++ }
  return (i === 0 ? n : n.toFixed(n >= 10 ? 0 : 1)) + ' ' + units[i]
}

function duration(seconds) {
  if (!seconds || seconds < 0) return ''
  if (seconds < 60) return `${Math.round(seconds)}s`
  if (seconds < 3600) return `${Math.floor(seconds / 60)}m ${Math.round(seconds % 60)}s`
  return `${Math.floor(seconds / 3600)}h ${Math.floor((seconds % 3600) / 60)}m`
}

// A step of a plan as the page holds it. A new step has no id yet; the backend gives it one when the plan is saved.
let draftKey = 0
const draftStep = (source = '', destination = '', mode = 'copy', overwrite = false, id = '') =>
  ({ key: `draft-${draftKey++}`, id, source, destination, mode, overwrite })

const draftPlan = (plan) => ({
  id: plan?.id ?? null,
  name: plan?.name ?? '',
  steps: (plan?.steps?.length ? plan.steps : [draftStep()]).map((s) =>
    draftStep(s.source, s.destination, s.mode, s.overwrite, s.id)),
})

// The share of the work a step has done, or null while its source has not been walked yet.
function share(step) {
  const total = step?.bytesTotal ?? 0
  if (!total) return null
  return Math.min(100, Math.round(((step.bytesDone ?? 0) / total) * 100))
}

export default function Files() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [plans, setPlans] = useState(null)
  const [current, setCurrent] = useState(null)
  const [loadError, setLoadError] = useState('')
  const [selected, setSelected] = useState('')
  const [editing, setEditing] = useState(null)

  const load = useCallback(async () => {
    try {
      const [list, status] = await Promise.all([filesApi.list(), filesApi.run()])
      setPlans(list.plans)
      setCurrent(status.run)
      setLoadError('')
    } catch (e) {
      setLoadError(e.message)
    }
  }, [])

  useEffect(() => { load() }, [load])
  // Faster while a run is going, so the bars move; slower when nothing is happening.
  usePollWhenVisible(load, BUSY.has(current?.state) ? 1000 : 5000)

  const plan = plans?.find((p) => p.id === selected) ?? plans?.[0] ?? null
  const running = BUSY.has(current?.state)

  const save = () => run(async () => {
    const body = { name: editing.name, steps: editing.steps.map(({ source, destination, mode, overwrite, id }) => ({ id, source, destination, mode, overwrite })) }
    const saved = editing.id ? await filesApi.update(editing.id, body) : await filesApi.save(body)
    setEditing(null)
    setSelected(saved.plan.id)
    await load()
    toast('Plan saved.', 'success')
  })

  const remove = async (target) => {
    if (!(await askConfirm(`Delete "${target.name}"? The files it moves are not touched.`, { action: 'Delete' }))) return
    run(async () => {
      await filesApi.remove(target.id)
      if (selected === target.id) setSelected('')
      await load()
    }, { onSuccess: () => toast('Plan deleted.', 'success') })
  }

  const start = (target) => run(async () => {
    const started = await filesApi.start(target.id)
    setCurrent(started.run)
    await load()
    toast(`"${target.name}" started.`, 'success')
  })

  const act = (action, label) => run(async () => {
    const result = await filesApi[action]()
    setCurrent(result.run)
    toast(label, 'success')
  })

  const stepRow = (step, index) => (
    <div key={step.key ?? step.id ?? index} className="file-step">
      <div className="flex gap-8 items-center" style={{ marginBottom: 8 }}>
        <select
          className="input"
          style={{ width: 110 }}
          value={step.mode}
          onChange={(e) => setEditing({ ...editing, steps: editing.steps.map((s, i) => (i === index ? { ...s, mode: e.target.value } : s)) })}
        >
          <option value="copy">Copy</option>
          <option value="move">Move</option>
        </select>
        <span className="text-secondary" style={{ fontSize: 12 }}>{STEP_LABEL[step.state] ?? ''}</span>
        <button
          className="btn btn-ghost btn-sm btn-icon"
          title="Remove this step"
          disabled={editing.steps.length === 1}
          onClick={() => setEditing({ ...editing, steps: editing.steps.filter((_, i) => i !== index) })}
        >
          <Trash2 />
        </button>
      </div>
      <div className="field">
        <label>From</label>
        <DirectoryPicker value={step.source} placeholder="C:\Users\…\Videos"
          onChange={(value) => setEditing({ ...editing, steps: editing.steps.map((s, i) => (i === index ? { ...s, source: value } : s)) })} />
      </div>
      <div className="field">
        <label>To</label>
        <DirectoryPicker value={step.destination} placeholder="E:\Backup\Videos"
          onChange={(value) => setEditing({ ...editing, steps: editing.steps.map((s, i) => (i === index ? { ...s, destination: value } : s)) })} />
      </div>
      <label className="flex gap-6 items-center" style={{ fontSize: 13 }}>
        <input
          type="checkbox"
          checked={!!step.overwrite}
          onChange={(e) => setEditing({ ...editing, steps: editing.steps.map((s, i) => (i === index ? { ...s, overwrite: e.target.checked } : s)) })}
        />
        Replace a file that is already there
      </label>
    </div>
  )

  // Where the run has got to: the step being worked on, its share of the bytes, and what it costs so far.
  const runBlock = (
    <div className="file-run">
      <div className="flex gap-8 items-center">
        <strong>{STATE_LABEL[current?.state] ?? current?.state}</strong>
        {current?.planName && <span className="text-secondary">{current.planName}</span>}
        {running && current?.pauseRequested && <span className="text-secondary">stopping after this file…</span>}
        <span style={{ flex: 1 }} />
        {running && !current?.pauseRequested && (
          <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => act('pause', 'Stopping after this file.')}>
            <Pause /> Pause
          </button>
        )}
        {running && current?.pauseRequested && (
          <button className="btn btn-primary btn-sm" disabled={busy} onClick={() => act('resume', 'Running again.')}>
            <Play /> Resume
          </button>
        )}
        {running && (
          <button className="btn btn-ghost btn-sm btn-danger" disabled={busy} onClick={() => act('cancel', 'Run cancelled.')}>
            <Square /> Cancel
          </button>
        )}
      </div>

      {current?.state === 'idle' && <p className="text-secondary">Nothing is running. Start a plan to copy or move its files.</p>}

      {current && current.state !== 'idle' && (
        <>
          <p className="text-secondary" style={{ fontSize: 13, margin: '8px 0 0' }}>
            Step {Math.max(current.stepIndex, 0) + 1} of {current.stepCount} · {current.filesDone}
            {current.filesTotal ? ` of ${current.filesTotal}` : ''} files
            {current.bytesTotal ? ` · ${bytes(current.bytesDone)} of ${bytes(current.bytesTotal)}` : ''}
            {current.bytesPerSecond > 0 ? ` · ${bytes(current.bytesPerSecond)}/s` : ''}
            {current.etaSeconds ? ` · ${duration(current.etaSeconds)} left` : ''}
            {current.skipped ? ` · ${current.skipped} already there` : ''}
          </p>

          {current.currentFile && (
            <p style={{ fontSize: 12, margin: '4px 0 0', wordBreak: 'break-all' }} className="text-secondary">{current.currentFile}</p>
          )}

          {current.error && (
            <p className="text-error" style={{ fontSize: 13, marginTop: 8 }}>
              {current.error}
              {current.failedPath ? ` (${current.failedPath})` : ''}
              {' '}The run stopped here; the steps after it did not run.
            </p>
          )}

          <div style={{ marginTop: 10 }}>
            {current.steps.map((step, i) => (
              <div key={step.id ?? i} style={{ marginBottom: 10 }}>
                <div className="flex gap-8 items-center" style={{ fontSize: 12 }}>
                  <span className="text-secondary" style={{ minWidth: 52 }}>{STEP_LABEL[step.state] ?? step.state}</span>
                  <span style={{ minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }} title={step.source}>
                    {step.source}
                  </span>
                  <span className="text-secondary">→</span>
                  <span style={{ minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }} title={step.destination}>
                    {step.destination}
                  </span>
                  <span style={{ flex: 1 }} />
                  <span className="text-secondary" style={{ fontVariantNumeric: 'tabular-nums' }}>
                    {step.filesDone}{step.filesTotal ? `/${step.filesTotal}` : ''}
                    {step.bytesTotal ? ` · ${bytes(step.bytesDone)} of ${bytes(step.bytesTotal)}` : ''}
                  </span>
                </div>
                {share(step) !== null && (
                  <div className="upload-bar" style={{ margin: '4px 0 0' }}>
                    <div style={{ width: `${share(step)}%` }} />
                  </div>
                )}
                {step.note && <p className="text-secondary" style={{ fontSize: 12, margin: '2px 0 0' }}>{step.note}</p>}
                {step.error && <p className="text-error" style={{ fontSize: 12, margin: '2px 0 0' }}>{step.error}</p>}
              </div>
            ))}
          </div>
        </>
      )}
    </div>
  )

  if (plans === null) {
    return loadError
      ? <PageShell title="File plans"><ErrorText message={loadError} /></PageShell>
      : <Loading label="file plans" />
  }

  return (
    <PageShell
      title="File plans"
      subtitle="Copy or move files and folders in the order you choose, and start the whole plan. A run can be paused, cancelled and started again: a file already at its destination is left alone, and a move that was interrupted finishes by taking its source away."
      actions={<>
        <button className="btn btn-primary" disabled={busy || !!editing} onClick={() => setEditing(draftPlan(null))}>
          <Plus /> New plan
        </button>
        <button className="btn btn-ghost" disabled={busy} onClick={load}><RefreshCw /> Refresh</button>
      </>}
    >
      <ErrorText message={loadError} />

      <div className="file-layout">
        <div className="list">
          {plans.map((p) => (
            <ListRow
              key={p.id}
              selected={p.id === plan?.id && !editing}
              onClick={() => { setSelected(p.id); setEditing(null) }}
              leading={
                <div style={{ minWidth: 0 }}>
                  <div style={{ fontWeight: 500, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{p.name}</div>
                  <div className="text-secondary" style={{ fontSize: 12 }}>
                    {p.steps.length} step{p.steps.length === 1 ? '' : 's'} ·{' '}
                    {p.steps.filter((s) => s.mode === 'move').length} move{p.steps.filter((s) => s.mode === 'move').length === 1 ? '' : 's'}
                  </div>
                </div>
              }
              actionsAlways
              actions={<>
                <button className="btn btn-ghost btn-sm btn-icon" disabled={busy || running || !!editing}
                  title="Start this plan" onClick={() => start(p)}><Play /></button>
                <button className="btn btn-ghost btn-sm btn-icon" disabled={busy || running}
                  title="Edit this plan" onClick={() => setEditing(draftPlan(p))}><Pencil /></button>
                <button className="btn btn-ghost btn-sm btn-icon btn-danger" disabled={busy || running}
                  title="Delete this plan" onClick={() => remove(p)}><Trash2 /></button>
              </>}
            />
          ))}
          {plans.length === 0 && <p className="text-secondary">No plans yet. Make one to copy or move a folder.</p>}
        </div>

        <div style={{ minWidth: 0 }}>
          {editing ? (
            <>
              <Field label="Plan name">
                <input className="input" autoFocus value={editing.name} placeholder="Big folder to the drive"
                  onChange={(e) => setEditing({ ...editing, name: e.target.value })} />
              </Field>
              {editing.steps.map(stepRow)}
              <div className="flex gap-8 items-center" style={{ marginTop: 12 }}>
                <button className="btn btn-secondary btn-sm" onClick={() => setEditing({ ...editing, steps: [...editing.steps, draftStep()] })}>
                  <Plus /> Add step
                </button>
                <span style={{ flex: 1 }} />
                <button className="btn btn-ghost btn-sm" onClick={() => setEditing(null)}><X /> Discard</button>
                <button className="btn btn-primary btn-sm" disabled={busy || !editing.name.trim() || !editing.steps.every((s) => s.source.trim() && s.destination.trim())}
                  onClick={save}>Save plan</button>
              </div>
            </>
          ) : (
            <>
              {runBlock}
              {plan ? (
                <div style={{ marginTop: 16 }}>
                  {plan.steps.map((step, i) => (
                    <div key={step.id ?? i} className="file-step">
                      <div className="flex gap-8 items-center" style={{ fontSize: 13 }}>
                        <span className="text-secondary" style={{ minWidth: 44 }}>{step.mode === 'move' ? 'Move' : 'Copy'}</span>
                        <span style={{ minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }} title={step.source}>{step.source}</span>
                        <span className="text-secondary">→</span>
                        <span style={{ minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }} title={step.destination}>{step.destination}</span>
                        {step.overwrite && <span className="text-secondary" style={{ fontSize: 12 }}>overwrite</span>}
                      </div>
                    </div>
                  ))}
                  <div className="flex gap-8 items-center" style={{ marginTop: 12 }}>
                    <button className="btn btn-primary" disabled={busy || running} onClick={() => start(plan)}>
                      <Play /> {current?.state === 'done' || current?.state === 'failed' || current?.state === 'cancelled' ? 'Run again' : 'Start'}
                    </button>
                    <button className="btn btn-secondary" disabled={busy || running} onClick={() => setEditing(draftPlan(plan))}>
                      <Pencil /> Edit
                    </button>
                  </div>
                </div>
              ) : (
                <p className="text-secondary" style={{ marginTop: 16 }}>No plan selected.</p>
              )}
            </>
          )}
        </div>
      </div>
    </PageShell>
  )
}
