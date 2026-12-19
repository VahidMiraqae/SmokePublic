import { useEffect, useMemo, useRef, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { ChevronDown, ChevronUp, Copy, GitBranch, Play, Plus, Save, Trash2, X } from 'lucide-react'
import { managerApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import Loading from '../../components/Loading.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import ResizablePage from '../../components/ResizablePage.jsx'
import PageShell from '../../components/PageShell.jsx'
import { useAsyncEffect } from '../../lib/useAsyncEffect.js'
import { useAsyncAction } from '../../lib/useAsyncAction.js'
import { formatDuration } from '../../lib/duration.js'
import {
  SCRIPT_TYPES,
  TASK_TYPES,
  buildFlow,
  flowLabel,
  makeStep,
  moveStep,
  removeStep,
  setStepParallel,
  stepsFromJob,
  summarizeSession,
  toJobPayload,
  validateFlow,
} from '../../lib/flow.js'

const BLANK = { name: '', description: '', enabled: true }

const RESULT_LABELS = { success: 'Succeeded', failed: 'Failed', skipped: 'Skipped', pending: 'Not reached' }

// Session verdicts use the backend's own words; the Sessions and Jobs pages label them the same way.
const SESSION_LABELS = { Success: 'Succeeded', Failure: 'Failed', Interrupted: 'Interrupted', Running: 'Running' }

const POLL_INTERVAL_MS = 1500
const POLL_ATTEMPTS = 80

function sleep(ms) {
  return new Promise((resolve) => { setTimeout(resolve, ms) })
}

// The run endpoint answers with the session id as soon as the session row exists, so results
// are read back from the progress endpoint while the run is still in flight. That endpoint
// reports `status: "Running"` until the session has a result, and its task rows appear as each
// step finishes, so polling fills the panel step by step. Bounded so a long or stuck flow stops
// the loop; the session stays openable from the panel.
async function waitForRun(sessionId, payload, onPartial, isAlive) {
  let summary = null
  for (let attempt = 0; attempt < POLL_ATTEMPTS; attempt += 1) {
    if (isAlive && !isAlive()) return summary
    summary = summarizeSession(await managerApi.getSessionProgress(sessionId), payload)
    if (summary.result && summary.result !== 'Running') return summary
    if (onPartial) onPartial(summary)
    await sleep(POLL_INTERVAL_MS)
  }
  return summary
}

// Visual editor for a workflow: a flat list of steps that runs in order, where a step
// flagged "parallel" runs at the same time as the one above it. It saves as an ordinary
// job with no triggers (see lib/flow.js), so it reuses the automation backend.
export default function FlowDesigner() {
  const { id } = useParams()
  const isNew = !id
  const navigate = useNavigate()
  const toast = useToast()
  const { busy: saving, run: saveRun } = useAsyncAction(toast)
  const { busy: running, run: startRun } = useAsyncAction(toast)

  const [meta, setMeta] = useState(BLANK)
  const [steps, setSteps] = useState(() => [makeStep()])
  const [prevJob, setPrevJob] = useState(null)
  const [workflowId, setWorkflowId] = useState(id || null)
  const [loaded, setLoaded] = useState(isNew)
  const [loadError, setLoadError] = useState(null)
  const [open, setOpen] = useState(() => new Set())
  const [dirty, setDirty] = useState(false)
  const [runResult, setRunResult] = useState(null)
  const stepRefs = useRef({})
  const aliveRef = useRef(true)
  useEffect(() => {
    aliveRef.current = true
    return () => { aliveRef.current = false }
  }, [])

  useAsyncEffect(async (isLive) => {
    if (isNew) return
    try {
      const job = await managerApi.getJob(id)
      if (!isLive()) return
      setMeta({ name: job?.name || '', description: job?.description || '', enabled: job?.enabled !== false })
      setSteps(stepsFromJob(job))
      setPrevJob(job)
      setWorkflowId(job?.id ?? id)
    } catch (err) {
      if (isLive()) setLoadError(err)
    } finally {
      if (isLive()) setLoaded(true)
    }
  }, [id, isNew])

  const flow = useMemo(() => buildFlow(steps), [steps])
  const errors = useMemo(() => validateFlow({ name: meta.name, steps }), [meta.name, steps])
  const allOpen = steps.length > 0 && steps.every((step) => open.has(step.id))

  // Both canvas layouts, single step and branch, edit through the same handlers.
  function cardProps(item) {
    return {
      item,
      step: steps[item.index],
      total: steps.length,
      open: open.has(item.step.id),
      registerRef: (el) => {
        if (el) stepRefs.current[item.step.id] = el
        else delete stepRefs.current[item.step.id]
      },
      onToggle: () => toggleStep(item.step.id),
      onField: (field, value) => patchStep(item.index, { [field]: value }),
      onParallel: (value) => mutate(setStepParallel(steps, item.index, value)),
      onMove: (direction) => mutate(moveStep(steps, item.index, direction)),
      onDuplicate: () => duplicateStep(item.index),
      onDelete: () => deleteStep(item.index),
    }
  }

  function mutate(next) {
    setSteps(next)
    setDirty(true)
    setRunResult(null)
  }

  function setMetaField(field, value) {
    setMeta((prev) => ({ ...prev, [field]: value }))
    setDirty(true)
  }

  function patchStep(index, patch) {
    mutate(steps.map((step, i) => (i === index ? { ...step, ...patch } : step)))
  }

  function addStep(parallel = false) {
    const step = makeStep(TASK_TYPES.RUN_COMMAND, parallel)
    mutate([...steps, step])
    setOpen((prev) => new Set(prev).add(step.id))
    requestAnimationFrame(() => stepRefs.current[step.id]?.scrollIntoView({ block: 'nearest' }))
  }

  function duplicateStep(index) {
    // Only the card id is new: the copy inherits every setting, and a save rewrites the
    // whole task list, so the duplicate needs no id of its own.
    const copy = { ...steps[index], id: makeStep().id }
    mutate([...steps.slice(0, index + 1), copy, ...steps.slice(index + 1)])
    setOpen((prev) => new Set(prev).add(copy.id))
  }

  function deleteStep(index) {
    if (steps.length === 1) {
      toast('A workflow needs at least one step', 'error')
      return
    }
    mutate(removeStep(steps, index))
  }

  function toggleStep(stepId) {
    setOpen((prev) => {
      const next = new Set(prev)
      if (next.has(stepId)) next.delete(stepId)
      else next.add(stepId)
      return next
    })
  }

  function toggleAll() {
    setOpen(allOpen ? new Set() : new Set(steps.map((step) => step.id)))
  }

  // Returns the saved id, or null when validation or the request failed. `prebuilt` lets Start
  // reuse the payload it matched its results against.
  async function save(prebuilt) {
    const problems = validateFlow({ name: meta.name, steps })
    if (problems.length > 0) {
      toast(problems[0], 'error')
      return null
    }
    const payload = prebuilt || toJobPayload({ ...meta, prevJob, steps })
    const saved = await saveRun(async () => {
      if (workflowId) return managerApi.updateJob(workflowId, { ...payload, id: workflowId })
      return managerApi.createJob(payload)
    }, {
      onSuccess: (created) => {
        if (!workflowId && created?.id != null) setWorkflowId(created.id)
        setDirty(false)
        toast('Workflow saved')
      },
      // Pass the backend's reason through (ERR_VALIDATION, ERR_JOB_NOT_FOUND, a rejected
      // request): a generic failure here hides why the save was refused.
      onError: (e) => toast(`Could not save the workflow: ${e?.message || 'unknown error'}`, 'error'),
    })
    if (!saved) return null
    return workflowId ?? saved?.id ?? null
  }

  // Start saves first: the run endpoint works from the stored definition. It hands back the
  // session id up front, and the progress endpoint is where the per-step results appear.
  async function start() {
    const payload = toJobPayload({ ...meta, prevJob, steps })
    const savedId = await save(payload)
    if (!savedId) return

    await startRun(async () => {
      const started = await managerApi.runJob(savedId)
      const sessionId = started?.sessionId ?? started?.id
      if (!sessionId) throw new Error('The backend did not return a session id.')
      return await waitForRun(sessionId, payload, (summary) => {
        if (aliveRef.current) setRunResult(summary)
      }, () => aliveRef.current)
    }, {
      onSuccess: (summary) => {
        if (!aliveRef.current) return
        setRunResult(summary)
        if (summary?.failed) toast('Workflow failed', 'error')
        else if (summary?.failedCount > 0) toast(`Workflow finished with ${summary.failedCount} failed step${summary.failedCount === 1 ? '' : 's'}`, 'error')
        else if (summary?.pendingCount > 0) toast('Workflow is still running - follow it on the Sessions tab')
        else if (summary?.ok) toast('Workflow finished')
      },
      onError: (e) => toast(`Could not run the workflow: ${e?.message || 'unknown error'}`, 'error'),
    })
  }

  async function close() {
    if (dirty && !window.confirm('Discard unsaved changes?')) return
    navigate('/automation?tab=workflows')
  }

  if (!loaded) return <Loading label="workflow" />
  if (loadError) return <ErrorText message={loadError?.message} prefix="Could not load the workflow: " />

  return (
    <ResizablePage storageKey="pages.width.flowDesigner" defaultWidth={760}>
      <PageShell
        title={isNew ? 'New workflow' : `Edit workflow: ${meta.name || 'Untitled'}`}
        subtitle="Steps run in order. A step that runs with the one above it is a parallel branch."
        actions={
          <>
            <button type="button" className="btn btn-secondary btn-icon" onClick={close} title="Close">
              <X />
            </button>
            <button type="button" className="btn btn-secondary btn-icon" onClick={() => save()} disabled={saving} title="Save">
              <Save />
            </button>
            <button
              type="button"
              className="btn btn-primary btn-icon"
              onClick={start}
              disabled={saving || running}
              title={running ? 'Starting...' : 'Save and start'}
            >
              <Play />
            </button>
          </>
        }
      >
        <div className="section">
          <div className="section-title">General</div>
          <div className="form-grid">
            <div className="field">
              <label htmlFor="wf-name">Name</label>
              <input
                id="wf-name"
                value={meta.name}
                onChange={(e) => setMetaField('name', e.target.value)}
                placeholder="Nightly release flow"
              />
            </div>
            <div className="field">
              <label htmlFor="wf-description">Description</label>
              <input
                id="wf-description"
                value={meta.description}
                onChange={(e) => setMetaField('description', e.target.value)}
                placeholder="What this flow does"
              />
            </div>
          </div>
          <div className="form-checks">
            <label title="Only decides whether the schedule and manual triggers fire it. The Play button runs the workflow whether it is enabled or not.">
              <input
                type="checkbox"
                checked={meta.enabled}
                onChange={(e) => setMetaField('enabled', e.target.checked)}
              />
              Enabled
            </label>
            {/* Manual runs ignore Enabled, so say so here rather than blocking the Play button. */}
            <span className="hint-text">Enabled gates the triggers; Play always runs it</span>
            <span className="text-secondary">
              {flowLabel(flow)}
              {dirty ? ' · unsaved changes' : ''}
            </span>
          </div>
          {errors.length > 0 && (
            <div className="text-error">
              {/* Two steps can fail the same check, so the messages are not unique keys. */}
              {errors.map((error, index) => (
                <div key={`${error}-${index}`}>{error}</div>
              ))}
            </div>
          )}
        </div>

        <div className="section">
          <div className="section-title">
            <span>Steps</span>
            <div className="flex gap-6">
              <button type="button" className="btn btn-ghost btn-sm" onClick={toggleAll}>
                {allOpen ? 'Collapse all' : 'Expand all'}
              </button>
              <button type="button" className="btn btn-secondary btn-sm" onClick={() => addStep(true)} title="Runs at the same time as the step above it">
                <GitBranch /> Parallel step
              </button>
              <button type="button" className="btn btn-primary btn-sm" onClick={() => addStep(false)}>
                <Plus /> Step
              </button>
            </div>
          </div>

          <div className="flow-canvas">
            <div className="flow-endpoint">Start</div>
            {flow.segments.map((segment) => (
              <div key={segment.id} className="flow-segment">
                <div className="flow-connector" />
                {segment.parallel ? (
                  <div className="flow-branch">
                    <div className="flow-branch-label">
                      <GitBranch />
                      <span>{segment.label}</span>
                    </div>
                    <div className="flow-branch-body">
                      {segment.items.map((item) => (
                        <StepCard key={item.step.id} {...cardProps(item)} />
                      ))}
                    </div>
                  </div>
                ) : (
                  <StepCard {...cardProps(segment.items[0])} />
                )}
              </div>
            ))}
            <div className="flow-connector" />
            <div className="flow-endpoint">End</div>
          </div>

          {/* The canvas only ever writes Parallel groups, which is what it draws: a branch is a block
              that starts with the step above it and finishes before the next one. The backend also has
              Sequential groups, which start together but chain one after another inside the block, and
              that shape needs its own control here, so the designer does not produce it. */}
          <div className="flow-note">
            Flagged steps start with the one above and all finish before the next step starts.
          </div>
        </div>

        {runResult && <RunResult summary={runResult} onOpen={() => navigate(`/automation?tab=sessions&session=${runResult.sessionId}`)} />}
      </PageShell>
    </ResizablePage>
  )
}

function StepCard({ item, step, total, open, registerRef, onToggle, onField, onParallel, onMove, onDuplicate, onDelete }) {
  const isScript = step.type === TASK_TYPES.POWERSHELL_SCRIPT
  return (
    <div ref={registerRef} className={`flow-step${open ? ' open' : ''}`}>
      <div className="flow-step-head">
        <span className="flow-step-number">{item.index + 1}</span>
        <button type="button" className="flow-step-title" onClick={onToggle}>
          <span>{item.label}</span>
          <ChevronDown className={open ? 'flip' : ''} />
        </button>
        {step.parallel && <span className="flow-tag">with previous</span>}
        <span className="flow-tag">{isScript ? 'script' : 'command'}</span>
        <div className="row-actions always">
          <button
            type="button"
            className="btn btn-ghost btn-icon btn-sm"
            onClick={() => onParallel(!step.parallel)}
            disabled={item.index === 0}
            title="Run at the same time as the step above it"
          >
            <GitBranch />
          </button>
          <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={() => onMove('up')} disabled={item.index === 0} title="Move up">
            <ChevronUp />
          </button>
          <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={() => onMove('down')} disabled={item.index === total - 1} title="Move down">
            <ChevronDown />
          </button>
          <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={onDuplicate} title="Duplicate">
            <Copy />
          </button>
          <button type="button" className="btn btn-danger btn-icon btn-sm" onClick={onDelete} title="Remove step">
            <Trash2 />
          </button>
        </div>
      </div>
      {!open && <div className="flow-step-summary">{stepSummary(step)}</div>}
      {open && (
        <div className="flow-step-body">
          <div className="form-grid">
            <div className="field">
              <label>Name</label>
              <input value={step.name} onChange={(e) => onField('name', e.target.value)} placeholder={item.label} />
            </div>
            <div className="field">
              <label>Type</label>
              <select value={step.type} onChange={(e) => onField('type', e.target.value)}>
                <option value={TASK_TYPES.RUN_COMMAND}>Run Command</option>
                <option value={TASK_TYPES.POWERSHELL_SCRIPT}>Run PowerShell Script</option>
              </select>
            </div>
          </div>
          {isScript ? (
            <>
              <div className="form-grid">
                <div className="field">
                  <label>Script source</label>
                  <select value={step.scriptType} onChange={(e) => onField('scriptType', e.target.value)}>
                    <option value={SCRIPT_TYPES.INLINE}>Inline</option>
                    <option value={SCRIPT_TYPES.FILE}>File</option>
                  </select>
                </div>
                {step.scriptType === SCRIPT_TYPES.FILE && (
                  <div className="field">
                    <label>Script file</label>
                    <input
                      value={step.scriptFilePath}
                      onChange={(e) => onField('scriptFilePath', e.target.value)}
                      placeholder="C:\scripts\build.ps1"
                    />
                  </div>
                )}
              </div>
              {step.scriptType !== SCRIPT_TYPES.FILE && (
                <div className="field">
                  <label>Script</label>
                  <textarea
                    rows={6}
                    value={step.script}
                    onChange={(e) => onField('script', e.target.value)}
                    placeholder={'$text = "hello"'}
                  />
                </div>
              )}
            </>
          ) : (
            <div className="field">
              <label>Command</label>
              <textarea
                rows={2}
                value={step.command}
                onChange={(e) => onField('command', e.target.value)}
                placeholder="dotnet build"
              />
              <div className="hint">Runs as a command line: cmd /c &lt;command&gt;.</div>
            </div>
          )}
          <div className="form-grid">
            <div className="field">
              <label>Arguments</label>
              <input value={step.arguments} onChange={(e) => onField('arguments', e.target.value)} placeholder="--configuration Release" />
              <div className="hint">Only appended to PowerShell scripts.</div>
            </div>
            <div className="field">
              <label>Working directory</label>
              <input value={step.workingDirectory} onChange={(e) => onField('workingDirectory', e.target.value)} placeholder="C:\app" />
            </div>
            <div className="field">
              <label>Success exit codes</label>
              <input value={step.successExitCodes} onChange={(e) => onField('successExitCodes', e.target.value)} placeholder="0" />
            </div>
            <div className="field">
              <label>Timeout (seconds)</label>
              <input
                type="number"
                min="0"
                value={step.timeoutSeconds}
                onChange={(e) => onField('timeoutSeconds', e.target.value)}
                placeholder="300"
              />
              <div className="hint">Clearing the field keeps the default 300; only 0 means no timeout.</div>
            </div>
            <div className="field">
              <label>Retries</label>
              <input
                type="number"
                min="0"
                max="10"
                value={step.retries}
                onChange={(e) => onField('retries', e.target.value)}
                placeholder="0"
              />
              <div className="hint">Extra tries after a failure.</div>
            </div>
            <div className="field">
              <label>Retry delay (seconds)</label>
              <input
                type="number"
                min="0"
                value={step.retryDelay}
                onChange={(e) => onField('retryDelay', e.target.value)}
                placeholder="0"
              />
            </div>
            <div className="field">
              <label>Output names</label>
              <input value={step.outputNames} onChange={(e) => onField('outputNames', e.target.value)} placeholder="version, buildLog" />
              <div className="hint">Read by later steps, as JSON.</div>
            </div>
          </div>
          <div className="form-checks">
            <label>
              <input type="checkbox" checked={step.critical} onChange={(e) => onField('critical', e.target.checked)} />
              Critical (stops the flow when it fails)
            </label>
          </div>
        </div>
      )}
    </div>
  )
}

function RunResult({ summary, onOpen }) {
  const counts = [
    summary.failedCount > 0 && `${summary.failedCount} failed`,
    summary.skippedCount > 0 && `${summary.skippedCount} skipped`,
    summary.pendingCount > 0 && `${summary.pendingCount} not reached`,
  ].filter(Boolean)

  return (
    <div className="section">
      <div className="section-title">
        <span className={summary.failed ? 'text-danger' : undefined}>
          Last run: {SESSION_LABELS[summary.result] || summary.result || 'Finished'}
        </span>
        <div className="flex gap-6 items-center">
          <span className="text-secondary">
            {summary.rows.filter((row) => row.ok).length}/{summary.rows.length} steps
            {counts.length > 0 ? ` · ${counts.join(' · ')}` : ''}
          </span>
          {summary.sessionId && (
            // The Sessions tab opens the run named in ?session=, so this lands on the row
            // for this run instead of a list where you have to find it.
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={onOpen}
              title="Open this run in the automation Sessions tab"
            >
              Open in Sessions
            </button>
          )}
        </div>
      </div>
      {summary.rows.map((row, index) => (
        <div key={`${row.name}-${index}`} className="flow-result">
          <div className="flow-result-head">
            <span className="flow-step-number">{index + 1}</span>
            <strong>{row.name}</strong>
            <span className="flow-tag">{RESULT_LABELS[row.status] || row.status}</span>
            {row.parallel && <span className="flow-tag">parallel</span>}
            <span className="text-secondary">exit {row.exitCode ?? '-'}</span>
            {row.durationMs != null && <span className="text-secondary">{formatDuration(row.durationMs / 1000)}</span>}
          </div>
          {row.error && (
            <div className="flow-result-output">
              <pre>{row.error}</pre>
            </div>
          )}
          {row.output && (
            <div className="flow-result-output">
              <pre>{row.output}</pre>
            </div>
          )}
        </div>
      ))}
    </div>
  )
}

function stepSummary(step) {
  if (step.type === TASK_TYPES.POWERSHELL_SCRIPT) {
    if (step.scriptType === SCRIPT_TYPES.FILE) return step.scriptFilePath?.trim() || 'no script file'
    const text = (step.script || '').trim()
    return text ? text.split(/\r?\n/)[0] : 'no script'
  }
  // RunCommand is launched as `cmd /c <command>`, so arguments are not part of it.
  return step.command?.trim() || 'no command'
}
