import { useState, useEffect } from 'react'
import { useParams, useNavigate } from 'react-router-dom'
import { Save, Plus, Trash2, X } from 'lucide-react'
import { managerApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import Loading from '../../components/Loading.jsx'
import cronstrue from 'cronstrue'

function describeCron(expr) {
  if (!expr || !expr.trim()) return 'Enter a cron expression (seconds minutes hours day month day-of-week)'
  const parts = expr.trim().split(/\s+/)
  if (parts.length < 6) return 'Invalid: need 6 fields (seconds minutes hours day month day-of-week)'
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
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    if (!isNew) {
      managerApi.getJob(id).then(data => {
        setJob(data)
        setLoading(false)
      }).catch(e => {
        toast(e.message, 'error')
        setLoading(false)
      })
    }
  }, [id])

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

  if (loading) return <Loading label="job" className="mt-16" />

  return (
    <>
      <div className="page-header">
        <div>
          <h1>{isNew ? 'New Job' : `Edit: ${job.name}`}</h1>
          <div className="subtitle">Tasks and triggers for this job.</div>
        </div>
        <div className="flex gap-8">
          <button className="btn btn-secondary btn-icon" onClick={() => navigate('/automation')} title="Cancel"><X /></button>
          <button className="btn btn-primary btn-icon" onClick={handleSave} disabled={saving} title="Save">
            <Save />
          </button>
        </div>
      </div>

      <div className="section">
        <div className="section-title">General</div>
        {isNew && (
          <div className="field">
            <label>Start from template</label>
            <select value="" onChange={e => applyTemplate(TEMPLATES.find(t => t.id === e.target.value))}>
              <option value="">{'Choose a template…'}</option>
              {TEMPLATES.map(t => <option key={t.id} value={t.id}>{t.label}</option>)}
            </select>
          </div>
        )}
        <div className="field">
          <label>Job Name</label>
          <input value={job.name} onChange={e => updateField('name', e.target.value)} placeholder="e.g. Nightly Backup" />
        </div>
        <div className="field">
          <label>
            <input type="checkbox" checked={job.enabled} onChange={e => updateField('enabled', e.target.checked)} style={{ width: 'auto', marginRight: 8 }} />
            Enabled
          </label>
        </div>
        <div className="field">
          <label>
            <input type="checkbox" checked={!!job.deleteAfterRun} onChange={e => updateField('deleteAfterRun', e.target.checked)} style={{ width: 'auto', marginRight: 8 }} />
            Delete this job after it runs
          </label>
        </div>
      </div>

      <div className="section">
        <div className="section-title">
          Tasks
          <button className="btn btn-secondary btn-icon" onClick={addTask} title="Add task"><Plus /></button>
        </div>
        {job.tasks.map((task, i) => (
          <div key={i} className="subsection">
            <div className="flex-between mb-16">
              <strong>Task {i + 1}</strong>
              <button className="btn btn-danger btn-icon" onClick={() => removeTask(i)} title="Remove task"><Trash2 /></button>
            </div>
            <div className="field">
              <label>Display Name</label>
              <input value={task.name} onChange={e => updateTask(i, 'name', e.target.value)} />
            </div>
            <div className="field">
              <label>Type</label>
              <select value={task.type} onChange={e => updateTask(i, 'type', e.target.value)}>
                <option value="RunCommand">Run Command</option>
                <option value="RunPowerShellScript">Run PowerShell Script</option>
              </select>
            </div>
            {task.type === 'RunCommand' && (
              <div className="field">
                <label>Command</label>
                <input value={task.config.command || ''} onChange={e => updateTaskConfig(i, 'command', e.target.value)} placeholder="e.g. net stop MyService" />
              </div>
            )}
            {task.type === 'RunPowerShellScript' && (
              <>
                <div className="field">
                  <label>Script Type</label>
                  <select value={task.config.scriptType || 'Inline'} onChange={e => updateTaskConfig(i, 'scriptType', e.target.value)}>
                    <option value="Inline">Inline</option>
                    <option value="File">File</option>
                  </select>
                </div>
                {(task.config.scriptType || 'Inline') === 'Inline' ? (
                  <div className="field">
                    <label>Script</label>
                    <textarea value={task.config.script || ''} onChange={e => updateTaskConfig(i, 'script', e.target.value)} />
                  </div>
                ) : (
                  <div className="field">
                    <label>Script File Path</label>
                    <input value={task.config.scriptFilePath || ''} onChange={e => updateTaskConfig(i, 'scriptFilePath', e.target.value)} placeholder="C:\Scripts\backup.ps1" />
                  </div>
                )}
                <div className="field">
                  <label>Arguments</label>
                  <input value={task.config.arguments || ''} onChange={e => updateTaskConfig(i, 'arguments', e.target.value)} />
                </div>
                <div className="field">
                  <label>Working Directory</label>
                  <input value={task.config.workingDirectory || ''} onChange={e => updateTaskConfig(i, 'workingDirectory', e.target.value)} />
                </div>
              </>
            )}
            <div className="field">
              <label>Success Exit Codes</label>
              <input
                value={task.config.successExitCodes || ''}
                onChange={e => updateTaskConfig(i, 'successExitCodes', e.target.value)}
                placeholder="Comma-separated numbers, e.g. 0,1,2,3,4,5,6,7 (default: 0)"
              />
            </div>
            <div className="field">
              <label>Outputs (comma-separated JSON names)</label>
              <input
                value={(task.config.outputs || []).map(o => o.name).join(', ')}
                onChange={e => updateTaskOutputs(i, e.target.value)}
                placeholder="e.g. resultId, status"
              />
              <span className="text-secondary">Task stdout must be JSON. One output = any JSON value. Multiple = JSON object with these keys.</span>
            </div>
            <div className="flex gap-8">
              <div className="field" style={{ flex: 1 }}>
                <label>Timeout (seconds, 0 = none)</label>
                <input type="number" value={task.timeoutSeconds} onChange={e => updateTask(i, 'timeoutSeconds', parseInt(e.target.value) || 0)} />
              </div>
              <div className="field" style={{ flex: 1 }}>
                <label>
                  <input type="checkbox" checked={task.critical} onChange={e => updateTask(i, 'critical', e.target.checked)} style={{ width: 'auto', marginRight: 8 }} />
                  Critical
                </label>
              </div>
            </div>
          </div>
        ))}
      </div>

      <div className="section">
        <div className="section-title">
          Triggers
          <button className="btn btn-secondary btn-icon" onClick={addTrigger} title="Add trigger"><Plus /></button>
        </div>
        {job.triggers.length === 0 && (
          <p className="text-secondary">No triggers yet. Add one to schedule this job.</p>
        )}
        {job.triggers.map((trigger, i) => (
          <div key={i} className="subsection">
            <div className="flex-between mb-16">
              <strong>Trigger {i + 1}</strong>
              <button className="btn btn-danger btn-icon" onClick={() => removeTrigger(i)} title="Remove trigger"><Trash2 /></button>
            </div>
            <div className="field">
              <label>Type</label>
              <select value={trigger.type} onChange={e => updateTrigger(i, 'type', e.target.value)}>
                <option value="Periodic">Periodic (Cron)</option>
                <option value="OneTime">One-Time</option>
                <option value="EventFileSystem">File System Watcher</option>
                <option value="Chained">Job Chaining</option>
              </select>
            </div>
            {trigger.type === 'Periodic' && (
              <>
                <div className="field">
                  <label>Cron Expression</label>
                  <input
                    value={trigger.config.cronExpression || ''}
                    onChange={e => updateTriggerConfig(i, 'cronExpression', e.target.value)}
                    placeholder="0 * * * * ?"
                  />
                  <span className="text-secondary">{describeCron(trigger.config.cronExpression)}</span>
                </div>
                <div className="field">
                  <label>Overlap Handling</label>
                  <select value={trigger.config.overlap || 'Skip'} onChange={e => updateTriggerConfig(i, 'overlap', e.target.value)}>
                    <option value="Skip">Skip</option>
                    <option value="Queue">Queue</option>
                    <option value="AllowConcurrent">Allow Concurrent</option>
                  </select>
                </div>
              </>
            )}
            {trigger.type === 'OneTime' && (
              <>
                <div className="field">
                  <label>Run At (ISO 8601)</label>
                  <input
                    value={trigger.config.runAt || ''}
                    onChange={e => updateTriggerConfig(i, 'runAt', e.target.value)}
                    placeholder="2026-12-31T23:59:00Z"
                  />
                </div>
                <div className="field">
                  <label>Missed Run Policy</label>
                  <select value={trigger.config.missedRunPolicy || 'Skip'} onChange={e => updateTriggerConfig(i, 'missedRunPolicy', e.target.value)}>
                    <option value="Skip">Skip</option>
                    <option value="FireOnRestart">Fire on Restart</option>
                  </select>
                </div>
              </>
            )}
            {trigger.type === 'EventFileSystem' && (
              <>
                <div className="field">
                  <label>Folder Path</label>
                  <input value={trigger.config.path || ''} onChange={e => updateTriggerConfig(i, 'path', e.target.value)} placeholder="C:\Drop" />
                </div>
                <div className="field">
                  <label>File Filter</label>
                  <input value={trigger.config.filter || ''} onChange={e => updateTriggerConfig(i, 'filter', e.target.value)} placeholder="*.csv" />
                </div>
                <div className="field">
                  <label>Cooldown (seconds)</label>
                  <input type="number" value={trigger.config.cooldownSeconds || 10} onChange={e => updateTriggerConfig(i, 'cooldownSeconds', parseInt(e.target.value) || 0)} />
                </div>
              </>
            )}
            {trigger.type === 'Chained' && (
              <>
                <div className="field">
                  <label>Chained Job ID</label>
                  <input value={trigger.config.chainedJobId || ''} onChange={e => updateTriggerConfig(i, 'chainedJobId', e.target.value)} />
                </div>
                <div className="field">
                  <label>Trigger On</label>
                  <select value={trigger.config.chainedOnResult || 'Success'} onChange={e => updateTriggerConfig(i, 'chainedOnResult', e.target.value)}>
                    <option value="Success">Success</option>
                    <option value="Failure">Failure</option>
                  </select>
                </div>
              </>
            )}
          </div>
        ))}
      </div>

      <div className="section">
        <div className="section-title">Notifications</div>
        <div className="field">
          <label>
            <input type="checkbox" checked={job.notifications.onSuccess} onChange={e => updateNotifications('onSuccess', e.target.checked)} style={{ width: 'auto', marginRight: 8 }} />
            On Success
          </label>
        </div>
        <div className="field">
          <label>
            <input type="checkbox" checked={job.notifications.onFailure} onChange={e => updateNotifications('onFailure', e.target.checked)} style={{ width: 'auto', marginRight: 8 }} />
            On Failure
          </label>
        </div>
        <div className="field">
          <label>
            <input type="checkbox" checked={job.notifications.eventLog} onChange={e => updateNotifications('eventLog', e.target.checked)} style={{ width: 'auto', marginRight: 8 }} />
            Write to Windows Event Log
          </label>
        </div>
        <div className="field">
          <label>Success Notification Text</label>
          <textarea value={job.notifications.successText || ''} onChange={e => updateNotifications('successText', e.target.value)} placeholder="e.g. Job {{session.jobName}} succeeded" />
        </div>
        <div className="field">
          <label>Failure Notification Text</label>
          <textarea value={job.notifications.failureText || ''} onChange={e => updateNotifications('failureText', e.target.value)} placeholder="e.g. Job {{session.jobName}} failed. Trigger: {{trigger.type}}" />
        </div>
        <div className="field">
          <label>Throttle (seconds)</label>
          <input type="number" value={job.notifications.throttleSeconds} onChange={e => updateNotifications('throttleSeconds', parseInt(e.target.value) || 0)} />
        </div>
      </div>

    </>
  )
}
