import { useCallback, useEffect, useState } from 'react'
import { ArrowRight, FolderSync, Pause, Play, Plus, Square, X } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import PagePending from '../components/PagePending.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import DirectoryPicker from '../components/DirectoryPicker.jsx'
import Field from '../components/Field.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import Segmented from '../components/Segmented.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { filesApi } from '../api.js'
import { askConfirm } from '../lib/confirm.js'
import { clickable } from '../lib/clickable.js'

// File plans: a named list of copy and move steps that run one after another. The use it was built for is a big
// folder going out to an external drive and something else coming in when that is finished, so the run shows where
// it has got to and can be paused, cancelled and started again - a copy that is already there is skipped, and a move
// that was stopped between its copy and its source is finished off, so neither costs anything to restart.

const BUSY = new Set(['running', 'paused'])

const STATE_LABEL = {
  running: 'Running',
  paused: 'Paused',
  done: 'Finished',
  failed: 'Failed',
  cancelled: 'Cancelled',
}

const STATE_TONE = { running: 'blue', paused: 'amber', done: 'green', failed: 'red', cancelled: 'amber' }
const MODES = [{ value: 'copy', label: 'Copy' }, { value: 'move', label: 'Move' }]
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
  const [editing, setEditing] = useState(null) // { id, name, steps } of the plan in the form
  const [touched, setTouched] = useState(false)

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
    setTouched(false)
    setSelected(saved.plan.id)
    await load()
    toast('Plan saved', 'success')
  })

  const remove = async (target) => {
    if (!(await askConfirm(`Delete "${target.name}"? Its files are not touched.`, { action: 'Delete plan' }))) return
    run(async () => {
      await filesApi.remove(target.id)
      if (selected === target.id) setSelected('')
      await load()
    }, { onSuccess: () => toast('Plan deleted', 'success') })
  }

  const start = (target) => run(async () => {
    const started = await filesApi.start(target.id)
    setCurrent(started.run)
    await load()
    toast(`"${target.name}" started`, 'success')
  })

  const act = (action, label) => run(async () => {
    const result = await filesApi[action]()
    setCurrent(result.run)
    toast(label, 'success')
  })

  const change = (patch) => { setTouched(true); setEditing((e) => ({ ...e, ...patch })) }
  const changeStep = (index, patch) => { setTouched(true); setEditing((e) => ({ ...e, steps: e.steps.map((s, i) => (i === index ? { ...s, ...patch } : s)) })) }
  // Leaving the form for another plan asks first when something was typed.
  const leave = async (then) => {
    if (editing && touched && !(await askConfirm('Discard the changes to this plan?', { action: 'Discard' }))) return
    setEditing(null)
    setTouched(false)
    then?.()
  }
  const edit = (target) => leave(() => setEditing(draftPlan(target)))

  if (plans === null) return <PagePending title="File plans" label="the file plans" error={loadError} onRetry={load} />

  const finished = current && !running && current.state !== 'idle'

  return (
    <PageShell
      title="File plans"
      fill
      subtitle="Copies or moves files and folders in the order you choose. A run can be paused, cancelled and started again: a file already at its destination is left alone, and a move that was interrupted finishes by taking its source away."
      actions={<button className="btn btn-secondary" disabled={busy} onClick={() => edit(null)}><Plus /> New plan</button>}
    >
      <ErrorText message={loadError} prefix="Not up to date: " className="mb-16" onRetry={load} />
      <div className="duo-frame">
        <div className="duo">
          <section className="pane" aria-label="Plans">
            <div className="pane-head"><h2>Plans<span className="panel-count">{plans.length || ''}</span></h2></div>
            <div className="pane-scroll lines one cards">
              {plans.length === 0 && <span className="text-secondary">None</span>}
              {plans.map((p) => (
                <div key={p.id} data-item className={`line clickable${p.id === (editing ? editing.id : plan?.id) ? ' selected' : ''}`}
                  {...clickable(() => leave(() => setSelected(p.id)))}>
                  <span className="row-text"><div title={p.name}>{p.name}</div></span>
                  {running && current.planName === p.name && <span className="status-line blue">{STATE_LABEL[current.state]}</span>}
                  <span className="line-note">{p.steps.length} step{p.steps.length === 1 ? '' : 's'}</span>
                  <ItemMenu item={{ kind: 'filePlan', id: p.id, title: p.name }} onDelete={busy || running ? undefined : () => remove(p)}
                    extra={[{ label: 'Edit', onClick: () => edit(p), disabled: busy || running }]} />
                </div>
              ))}
            </div>
          </section>

          <div className="files-main">
            {(running || finished) && (
              <Run current={current} running={running} busy={busy} act={act} />
            )}
            {editing ? (
              <section className="pane" aria-label="Edit plan">
                <div className="pane-head">
                  <input className="pane-name" autoFocus value={editing.name} placeholder="Name of the plan" aria-label="Name of the plan" onChange={(e) => change({ name: e.target.value })} />
                  <button className="btn btn-ghost btn-sm" onClick={() => leave()}>Cancel</button>
                  <button className="btn btn-primary btn-sm" disabled={busy || !editing.name.trim() || !editing.steps.every((s) => s.source.trim() && s.destination.trim())} onClick={save}>Save</button>
                </div>
                <div className="pane-body scrolls">
                  {editing.steps.map((step, i) => (
                    <div key={step.key} className="form-part">
                      <div className="form-part-head">
                        <span className="input-row"><strong>{i + 1}</strong> <Segmented label={`Step ${i + 1}`} options={MODES} value={step.mode} onChange={(mode) => changeStep(i, { mode })} /></span>
                        <button className="btn btn-ghost btn-sm btn-icon" title="Remove this step" aria-label={`Remove step ${i + 1}`} disabled={editing.steps.length === 1}
                          onClick={() => change({ steps: editing.steps.filter((_, k) => k !== i) })}><X /></button>
                      </div>
                      <div className="form-grid">
                        <Field label="From"><DirectoryPicker value={step.source} placeholder="File or folder" onChange={(source) => changeStep(i, { source })} /></Field>
                        <Field label="To"><DirectoryPicker value={step.destination} placeholder="Folder" onChange={(destination) => changeStep(i, { destination })} /></Field>
                      </div>
                      <div className="form-checks">
                        <label><input type="checkbox" checked={!!step.overwrite} onChange={(e) => changeStep(i, { overwrite: e.target.checked })} /> Replace files that are already there</label>
                      </div>
                    </div>
                  ))}
                  <div><button className="btn btn-secondary btn-sm" onClick={() => change({ steps: [...editing.steps, draftStep()] })}><Plus /> Add step</button></div>
                </div>
              </section>
            ) : (
              <section className="pane" aria-label="Plan">
                {plan ? (
                  <>
                    <div className="pane-head">
                      <h2>{plan.name}</h2>
                      <div className="pane-end">
                        <button className="btn btn-ghost btn-sm" disabled={busy || running} onClick={() => edit(plan)}>Edit</button>
                        <button className="btn btn-primary btn-sm" disabled={busy || running} title={running ? 'A plan is running' : undefined} onClick={() => start(plan)}><Play /> Start</button>
                      </div>
                    </div>
                    <div className="pane-scroll">
                      <div className="panel-list">
                        {plan.steps.map((step, i) => (
                          <div key={step.id ?? i} className="panel-item">
                            <span className="tag">{step.mode === 'move' ? 'Move' : 'Copy'}</span>
                            <Route step={step} />
                            {step.overwrite && <span className="status-line amber" title="A file that is already there is replaced">Replaces</span>}
                          </div>
                        ))}
                      </div>
                    </div>
                  </>
                ) : (
                  <EmptyState icon={FolderSync} title="No plans yet" action={<button className="btn btn-primary" onClick={() => edit(null)}><Plus /> New plan</button>}>
                    A plan copies or moves files and folders, one step after another.
                  </EmptyState>
                )}
              </section>
            )}
          </div>
        </div>
      </div>
    </PageShell>
  )
}

const Route = ({ step }) => (
  <span className="file-route">
    <span title={step.source}>{step.source}</span>
    <ArrowRight className="line-icon" aria-label="to" />
    <span title={step.destination}>{step.destination}</span>
  </span>
)

// Where the run has got to: the step being worked on, its share of the bytes, and what it costs so far.
function Run({ current, running, busy, act }) {
  const facts = [
    ['Step', `${Math.max(current.stepIndex, 0) + 1} of ${current.stepCount}`],
    ['Files', `${current.filesDone}${current.filesTotal ? ` of ${current.filesTotal}` : ''}`],
    current.bytesTotal && ['Size', `${bytes(current.bytesDone)} of ${bytes(current.bytesTotal)}`],
    current.bytesPerSecond > 0 && ['Speed', `${bytes(current.bytesPerSecond)}/s`],
    current.etaSeconds && ['Left', duration(current.etaSeconds)],
    current.skipped && ['Already there', current.skipped],
  ].filter(Boolean)
  return (
    <section className="pane" aria-label="Run">
      <div className="pane-head">
        <h2>{current.planName || 'Run'}</h2>
        <span className={`status-line ${STATE_TONE[current.state] ?? ''}`} role="status">
          {running && current.pauseRequested && current.state !== 'paused' ? 'Stops after this file' : STATE_LABEL[current.state] ?? current.state}
        </span>
        {running && (
          <div className="pane-end">
            {current.pauseRequested
              ? <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => act('resume', 'Running again')}><Play /> Resume</button>
              : <button className="btn btn-secondary btn-sm" title="Stops after the file it is at" disabled={busy} onClick={() => act('pause', 'Stopping after this file')}><Pause /> Pause</button>}
            <button className="btn btn-ghost btn-sm btn-danger" disabled={busy} onClick={() => act('cancel', 'Run cancelled')}><Square /> Cancel</button>
          </div>
        )}
      </div>
      <div className="pane-body scrolls">
        <dl className="facts">{facts.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v}</dd></div>)}</dl>
        {current.currentFile && <div className="hint mono file-now">{current.currentFile}</div>}
        <ErrorText message={current.error && `${current.error}${current.failedPath ? ` (${current.failedPath})` : ''} The run stopped here; the steps after it did not run.`} />
        <div className="panel-list">
          {current.steps.map((step, i) => (
            <div key={step.id ?? i} className="file-step">
              <div className="panel-item">
                <span className={`status-line ${STATE_TONE[step.state] ?? ''}`}>{STEP_LABEL[step.state] ?? step.state}</span>
                <Route step={step} />
                <span className="line-note nums">
                  {step.filesDone}{step.filesTotal ? `/${step.filesTotal}` : ''} files{step.bytesTotal ? ` · ${bytes(step.bytesDone)} of ${bytes(step.bytesTotal)}` : ''}
                </span>
              </div>
              {share(step) !== null && <div className="upload-bar"><div style={{ width: `${share(step)}%` }} /></div>}
              {step.note && <div className="hint">{step.note}</div>}
              <ErrorText message={step.error} />
            </div>
          ))}
        </div>
      </div>
    </section>
  )
}
