import { useState, useEffect, useCallback, useRef } from 'react'
import { useParams, useNavigate } from 'react-router-dom'
import { Plus, Trash2 } from 'lucide-react'
import { managerApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import PagePending from '../../components/PagePending.jsx'
import { askConfirm } from '../../lib/confirm.js'
import PageShell from '../../components/PageShell.jsx'
import Panel from '../../components/Panel.jsx'
import cronstrue from 'cronstrue'
import Field from '../../components/Field.jsx'
import { useResource } from '../../lib/useResource.js'
import { fromLocalInput, toLocalInput } from '../../lib/localInput.js'

function describeCron(expr) {
  if (!expr || !expr.trim()) return 'Seconds, minutes, hours, day, month, day of the week'
  const parts = expr.trim().split(/\s+/)
  if (parts.length < 6) return 'Six fields are needed: seconds, minutes, hours, day, month, day of the week'
  if (parts.length > 6) return `Cron: ${expr}`
  try {
    return cronstrue.toString(expr, { use24HourTimeFormat: true, trimHoursLeadingZero: false, verbose: false, throwExceptionOnParseError: true })
  } catch {
    return `Cron: ${expr}`
  }
}

// One-off jobs that remove themselves after they run. The time is set on the trigger.
const TEMPLATES = [
  { id: 'shutdown', label: 'Shut down PC at a time', name: 'Shut down PC', command: 'shutdown /s /t 0' },
  { id: 'restart', label: 'Restart PC at a time', name: 'Restart PC', command: 'shutdown /r /t 0' },
  { id: 'lock', label: 'Lock PC at a time', name: 'Lock PC', command: 'rundll32.exe user32.dll,LockWorkStation' },
]

// The names of a task's outputs, typed as one line. The text is kept as typed: rebuilding it from the names on every key
// would swallow each comma.
function OutputNames({ outputs, onChange, ...rest }) {
  const [text, setText] = useState(() => (outputs || []).map((o) => o.name).join(', '))
  return <input {...rest} value={text} placeholder="e.g. resultId, status" onChange={(e) => { setText(e.target.value); onChange(e.target.value) }} />
}

export default function JobEditor() {
  const { id } = useParams()
  const isNew = !id
  const navigate = useNavigate()
  const toast = useToast()

  const [job, setJob] = useState({
    name: '',
    enabled: true,
    tasks: [{ name: 'Task 1', type: 'RunCommand', config: { command: '', outputs: [] }, critical: true, timeoutSeconds: 0, order: 1 }],
    groups: [],
    triggers: [],
    notifications: { onSuccess: false, onFailure: true, throttleSeconds: 300, eventLog: false, successText: '', failureText: '' }
  })
  const [loading, setLoading] = useState(!isNew)
  const [loadError, setLoadError] = useState('')
  const savedRef = useRef(job) // the job as last loaded; anything else is unsaved
  const [saving, setSaving] = useState(false)
  const { data: jobs } = useResource(() => managerApi.getJobs()) // the jobs one can wait for

  // A job that could not be read shows no form: saving the empty one would replace the real job.
  const load = useCallback(() => {
    if (!id) return
    managerApi.getJob(id).then(data => {
      savedRef.current = data
      setJob(data)
      setLoadError('')
      setLoading(false)
    }).catch(e => setLoadError(e.message))
  }, [id])
  useEffect(() => { load() }, [load])

  async function cancel() {
    if (job !== savedRef.current && !(await askConfirm('Discard your changes to this job?', { action: 'Discard' }))) return
    navigate('/automation')
  }

  function applyTemplate(template) {
    if (!template) return
    setJob(prev => ({
      ...prev,
      name: template.name,
      deleteAfterRun: true,
      tasks: [{ name: template.name, type: 'RunCommand', config: { command: template.command, outputs: [] }, critical: true, timeoutSeconds: 0, order: 1 }],
      triggers: [{ type: 'OneTime', config: { runAt: '', missedRunPolicy: 'Skip' } }]
    }))
  }

  function updateField(field, value) {
    setJob(prev => ({ ...prev, [field]: value }))
  }

  function updateNotifications(field, value) {
    setJob(prev => ({ ...prev, notifications: { ...prev.notifications, [field]: value } }))
  }

  function addTask() {
    const order = job.tasks.length + 1
    setJob(prev => ({
      ...prev,
      tasks: [...prev.tasks, {
        name: `Task ${order}`,
        type: 'RunCommand',
        config: { command: '', outputs: [] },
        critical: true,
        timeoutSeconds: 0,
        order
      }]
    }))
  }

  function updateTask(index, field, value) {
    setJob(prev => {
      const tasks = [...prev.tasks]
      tasks[index] = { ...tasks[index], [field]: value }
      return { ...prev, tasks }
    })
  }

  function updateTaskConfig(index, field, value) {
    setJob(prev => {
      const tasks = [...prev.tasks]
      tasks[index] = { ...tasks[index], config: { ...tasks[index].config, [field]: value } }
      return { ...prev, tasks }
    })
  }

  function updateTaskOutputs(index, value) {
    const names = value.split(',').map(s => s.trim()).filter(Boolean)
    setJob(prev => {
      const tasks = [...prev.tasks]
      tasks[index] = {
        ...tasks[index],
        config: { ...tasks[index].config, outputs: names.map(name => ({ name, mode: 'json' })) }
      }
      return { ...prev, tasks }
    })
  }

  function removeTask(index) {
    if (job.tasks.length <= 1) {
      toast('A job must have at least one task', 'error')
      return
    }
    setJob(prev => ({
      ...prev,
      tasks: prev.tasks.filter((_, i) => i !== index).map((t, i) => ({ ...t, order: i + 1 }))
    }))
  }

  function addTrigger() {
    setJob(prev => ({
      ...prev,
      triggers: [...prev.triggers, { type: 'Periodic', config: { cronExpression: '', overlap: 'Skip' } }]
    }))
  }

  function removeTrigger(index) {
    setJob(prev => ({
      ...prev,
      triggers: prev.triggers.filter((_, i) => i !== index)
    }))
  }

  function updateTrigger(index, field, value) {
    setJob(prev => {
      const triggers = [...prev.triggers]
      triggers[index] = { ...triggers[index], [field]: value, config: { ...triggers[index].config } }
      return { ...prev, triggers }
    })
  }

  function updateTriggerConfig(index, field, value) {
    setJob(prev => {
      const triggers = [...prev.triggers]
      triggers[index] = { ...triggers[index], config: { ...triggers[index].config, [field]: value } }
      return { ...prev, triggers }
    })
  }

  async function handleSave() {
    if (!job.name.trim()) {
      toast('Job name is required', 'error')
      return
    }
    setSaving(true)
    try {
      const payload = {
        ...job,
        tasks: job.tasks.map(t => ({
          ...t,
          config: t.config
        }))
      }
      if (isNew) {
        await managerApi.createJob(payload)
        toast('Job created')
      } else {
        await managerApi.updateJob(id, payload)
        toast('Job updated')
      }
      navigate('/automation')
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setSaving(false)
    }
  }

  if (loading) return <PagePending title="Edit job" label="this job" error={loadError} onRetry={load} />

  return (
    <PageShell
      title={isNew ? 'New job' : job.name || 'Untitled'}
      onBack={cancel}
      status={job !== savedRef.current && 'Not saved'}
      actions={
        <>
          {isNew && (
            <select className="select-sm" aria-label="Start from a template" value="" onChange={e => applyTemplate(TEMPLATES.find(t => t.id === e.target.value))}>
              <option value="">Template…</option>
              {TEMPLATES.map(t => <option key={t.id} value={t.id}>{t.label}</option>)}
            </select>
          )}
          <button className="btn btn-secondary" onClick={cancel}>Cancel</button>
          <button className="btn btn-primary" onClick={handleSave} disabled={saving}>Save</button>
        </>
      }
    >
      <div className="board wide">
        <div className="stack">
          <Panel title="General">
            <div>
              <Field label="Name">
                <input value={job.name} onChange={e => updateField('name', e.target.value)} placeholder="e.g. Nightly backup" />
              </Field>
              <div className="form-checks">
                <label><input type="checkbox" checked={job.enabled} onChange={e => updateField('enabled', e.target.checked)} /> Enabled</label>
                <label><input type="checkbox" checked={!!job.deleteAfterRun} onChange={e => updateField('deleteAfterRun', e.target.checked)} /> Delete after it runs</label>
              </div>
            </div>
          </Panel>
          <TriggersPanel jobs={(jobs ?? []).filter(j => String(j.id) !== String(id))} triggers={job.triggers}
            onAdd={addTrigger} onRemove={removeTrigger} onChange={updateTrigger} onConfig={updateTriggerConfig} />
          <Panel title="Notifications">
            <div>
              <div className="form-checks">
                <label><input type="checkbox" checked={job.notifications.onSuccess} onChange={e => updateNotifications('onSuccess', e.target.checked)} /> On success</label>
                <label><input type="checkbox" checked={job.notifications.onFailure} onChange={e => updateNotifications('onFailure', e.target.checked)} /> On failure</label>
                <label><input type="checkbox" checked={job.notifications.eventLog} onChange={e => updateNotifications('eventLog', e.target.checked)} /> Windows event log</label>
              </div>
              <div className="form-grid">
                <Field label="Text on success">
                  <textarea rows={3} value={job.notifications.successText || ''} onChange={e => updateNotifications('successText', e.target.value)} placeholder="e.g. Job {{session.jobName}} succeeded" />
                </Field>
                <Field label="Text on failure">
                  <textarea rows={3} value={job.notifications.failureText || ''} onChange={e => updateNotifications('failureText', e.target.value)} placeholder="e.g. Job {{session.jobName}} failed. Trigger: {{trigger.type}}" />
                </Field>
                <Field label="Pause between two (seconds)">
                  <input type="number" value={job.notifications.throttleSeconds} onChange={e => updateNotifications('throttleSeconds', parseInt(e.target.value) || 0)} />
                </Field>
              </div>
            </div>
          </Panel>
        </div>

        <Panel title={<>Tasks<span className="panel-count">{job.tasks.length}</span></>} info="Tasks run in this order."
          actions={<button className="btn btn-ghost btn-sm btn-icon" onClick={addTask} title="Add task" aria-label="Add task"><Plus /></button>}>
          {job.tasks.map((task, i) => (
            <div key={i} className="form-part">
              <div className="form-part-head">
                <strong>Task {i + 1}</strong>
                <button className="btn btn-ghost btn-sm btn-icon" onClick={() => removeTask(i)} title="Remove task" aria-label="Remove task"><Trash2 /></button>
              </div>
              <div className="form-grid">
                <Field label="Name">
                  <input value={task.name} onChange={e => updateTask(i, 'name', e.target.value)} />
                </Field>
                <Field label="Type">
                  <select value={task.type} onChange={e => updateTask(i, 'type', e.target.value)}>
                    <option value="RunCommand">Command</option>
                    <option value="RunPowerShellScript">PowerShell script</option>
                  </select>
                </Field>
              </div>
              {task.type === 'RunCommand' && (
                <Field label="Command">
                  <input className="mono" value={task.config.command || ''} onChange={e => updateTaskConfig(i, 'command', e.target.value)} placeholder="e.g. net stop MyService" />
                </Field>
              )}
              {task.type === 'RunPowerShellScript' && (
                <>
                  <div className="form-grid">
                    <Field label="Script source">
                      <select value={task.config.scriptType || 'Inline'} onChange={e => updateTaskConfig(i, 'scriptType', e.target.value)}>
                        <option value="Inline">Typed here</option>
                        <option value="File">File</option>
                      </select>
                    </Field>
                    <Field label="Arguments">
                      <input value={task.config.arguments || ''} onChange={e => updateTaskConfig(i, 'arguments', e.target.value)} />
                    </Field>
                  </div>
                  {(task.config.scriptType || 'Inline') === 'Inline' ? (
                    <Field label="Script">
                      <textarea className="mono" rows={6} value={task.config.script || ''} onChange={e => updateTaskConfig(i, 'script', e.target.value)} />
                    </Field>
                  ) : (
                    <Field label="Script file">
                      <input value={task.config.scriptFilePath || ''} onChange={e => updateTaskConfig(i, 'scriptFilePath', e.target.value)} placeholder="C:\Scripts\backup.ps1" />
                    </Field>
                  )}
                  <Field label="Working directory">
                    <input value={task.config.workingDirectory || ''} onChange={e => updateTaskConfig(i, 'workingDirectory', e.target.value)} />
                  </Field>
                </>
              )}
              <div className="form-grid">
                <Field label="Success exit codes" hint="Numbers separated by commas. Empty means 0.">
                  <input value={task.config.successExitCodes || ''} onChange={e => updateTaskConfig(i, 'successExitCodes', e.target.value)} placeholder="0" />
                </Field>
                <Field label="Timeout (seconds)" hint="0 means no timeout.">
                  <input type="number" value={task.timeoutSeconds} onChange={e => updateTask(i, 'timeoutSeconds', parseInt(e.target.value) || 0)} />
                </Field>
              </div>
              <Field label="Output names" hint="Separated by commas. The task has to print JSON: one name takes the whole value, several take the keys of that name.">
                <OutputNames key={`${i}/${job.tasks.length}`} outputs={task.config.outputs} onChange={value => updateTaskOutputs(i, value)} />
              </Field>
              <div className="form-checks">
                <label title="The job stops when this task fails"><input type="checkbox" checked={task.critical} onChange={e => updateTask(i, 'critical', e.target.checked)} /> Critical</label>
              </div>
            </div>
          ))}
        </Panel>
      </div>
    </PageShell>
  )
}

const TRIGGER_TYPES = [
  { value: 'Periodic', label: 'Repeats (cron)' },
  { value: 'OneTime', label: 'Once' },
  { value: 'EventFileSystem', label: 'A file changes' },
  { value: 'Chained', label: 'Another job ends' },
]

// When the job runs. Without a trigger it is a workflow: it runs only when it is started.
function TriggersPanel({ jobs, triggers, onAdd, onRemove, onChange, onConfig }) {
  return (
    <Panel title={<>Triggers<span className="panel-count">{triggers.length || ''}</span></>} info="When the job runs. Without a trigger it runs only when you start it."
      actions={<button className="btn btn-ghost btn-sm btn-icon" onClick={onAdd} title="Add trigger" aria-label="Add trigger"><Plus /></button>}>
      {triggers.length === 0 && <span className="text-secondary">None</span>}
      {triggers.map((trigger, i) => {
        const config = trigger.config
        const badTime = trigger.type === 'OneTime' && config.runAt && !toLocalInput(config.runAt)
        return (
          <div key={i} className="form-part">
            <div className="form-part-head">
              <strong>Trigger {i + 1}</strong>
              <button className="btn btn-ghost btn-sm btn-icon" onClick={() => onRemove(i)} title="Remove trigger" aria-label="Remove trigger"><Trash2 /></button>
            </div>
            <div className="form-grid">
              <Field label="Type">
                <select value={trigger.type} onChange={e => onChange(i, 'type', e.target.value)}>
                  {TRIGGER_TYPES.map(t => <option key={t.value} value={t.value}>{t.label}</option>)}
                </select>
              </Field>
              {trigger.type === 'Periodic' && (
                <>
                  <Field label="If it is still running">
                    <select value={config.overlap || 'Skip'} onChange={e => onConfig(i, 'overlap', e.target.value)}>
                      <option value="Skip">Skip this run</option>
                      <option value="Queue">Wait, then run</option>
                      <option value="AllowConcurrent">Run at the same time</option>
                    </select>
                  </Field>
                  <Field label="Cron expression" note={describeCron(config.cronExpression)}>
                    <input className="mono" value={config.cronExpression || ''} onChange={e => onConfig(i, 'cronExpression', e.target.value)} placeholder="0 * * * * ?" />
                  </Field>
                </>
              )}
              {trigger.type === 'OneTime' && (
                <>
                  <Field label="Run at" note={badTime ? `Not a time: ${config.runAt}` : undefined}>
                    <input type="datetime-local" value={toLocalInput(config.runAt)} onChange={e => onConfig(i, 'runAt', fromLocalInput(e.target.value))} />
                  </Field>
                  <Field label="If the PC was off then">
                    <select value={config.missedRunPolicy || 'Skip'} onChange={e => onConfig(i, 'missedRunPolicy', e.target.value)}>
                      <option value="Skip">Skip it</option>
                      <option value="FireOnRestart">Run at the next start</option>
                    </select>
                  </Field>
                </>
              )}
              {trigger.type === 'EventFileSystem' && (
                <>
                  <Field label="Pause between two (seconds)">
                    <input type="number" value={config.cooldownSeconds ?? 10} onChange={e => onConfig(i, 'cooldownSeconds', parseInt(e.target.value) || 0)} />
                  </Field>
                  <Field label="Folder">
                    <input value={config.path || ''} onChange={e => onConfig(i, 'path', e.target.value)} placeholder="C:\Drop" />
                  </Field>
                  <Field label="File filter">
                    <input value={config.filter || ''} onChange={e => onConfig(i, 'filter', e.target.value)} placeholder="*.csv" />
                  </Field>
                </>
              )}
              {trigger.type === 'Chained' && (
                <>
                  <Field label="Result">
                    <select value={config.chainedOnResult || 'Success'} onChange={e => onConfig(i, 'chainedOnResult', e.target.value)}>
                      <option value="Success">Succeeded</option>
                      <option value="Failure">Failed</option>
                    </select>
                  </Field>
                  <Field label="Job">
                    <select value={config.chainedJobId || ''} onChange={e => onConfig(i, 'chainedJobId', e.target.value)}>
                      <option value="">Choose a job…</option>
                      {config.chainedJobId && !jobs.some(j => String(j.id) === String(config.chainedJobId)) && <option value={config.chainedJobId}>{config.chainedJobId}</option>}
                      {jobs.map(j => <option key={j.id} value={j.id}>{j.name}</option>)}
                    </select>
                  </Field>
                </>
              )}
            </div>
          </div>
        )
      })}
    </Panel>
  )
}
