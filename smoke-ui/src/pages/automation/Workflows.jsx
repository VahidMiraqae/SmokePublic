import { useState, useEffect } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { GitBranch, Play, Plus, Power, PowerOff, Trash2 } from 'lucide-react'
import { managerApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import Loading from '../../components/Loading.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import ListRow from '../../components/ListRow.jsx'
import StatusDot from '../../components/StatusDot.jsx'
import ActionButtons from '../../components/ActionButtons.jsx'
import { fmtDateTime } from '../../lib/dateFmt.js'
import { useAsyncAction } from '../../lib/useAsyncAction.js'
import { flowLabel } from '../../lib/flow.js'
import { askConfirm } from '../../lib/confirm.js'

function resultLabel(status) {
  if (status === 'Success') return 'Succeeded'
  if (status === 'Failed' || status === 'Failure') return 'Failed'
  return status
}

// Workflows are jobs nobody schedules: they have no triggers, so they can only
// be started by hand. Same table, same runner, so starting one is starting a job.
// Both tabs read the same rows on purpose: the Jobs tab lists every job and its
// schedule, this one lists the same records as flows. Nothing is duplicated, and
// editing one is editing the other.
function isWorkflow(job) {
  return (job.triggerCount ?? 0) === 0
}

export default function Workflows() {
  const [workflows, setWorkflows] = useState([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(null)
  const toast = useToast()
  const navigate = useNavigate()
  const { busy, run } = useAsyncAction(toast)

  useEffect(() => { load() }, [])

  async function load() {
    try {
      setError(null)
      setWorkflows((await managerApi.getJobs()).filter(isWorkflow))
    } catch (e) {
      setError(e.message)
    } finally {
      setLoading(false)
    }
  }

  async function handleStart(id) {
    // The run endpoint only creates the session, so there is no outcome to report here.
    await run(() => managerApi.runJob(id), {
      onSuccess: () => { toast('Workflow started - follow it in the Sessions tab'); load() },
    })
  }

  async function handleToggle(workflow) {
    await run(() => (workflow.enabled ? managerApi.disableJob(workflow.id) : managerApi.enableJob(workflow.id)), {
      onSuccess: () => load(),
    })
  }

  async function handleDelete(id, name) {
    if (!(await askConfirm(`Delete workflow "${name}"? Its run history goes with it.`, { action: 'Delete workflow' }))) return
    await run(() => managerApi.deleteJob(id), {
      onSuccess: () => { toast('Workflow deleted'); load() },
    })
  }

  if (loading) return <Loading label="workflows" />
  if (error) return <ErrorText message={error} prefix="Failed to load: " onRetry={load} />

  return (
    <div>
      {busy && <Loading label="workflow" />}
      <div className="flex-between mb-16">
        <span className="text-secondary">{workflows.length} {workflows.length === 1 ? 'workflow' : 'workflows'}</span>
        <Link to="/automation/workflow/new" className="btn btn-primary">
          <Plus /> New workflow
        </Link>
      </div>

      {workflows.length === 0 ? (
        <p className="text-secondary">
          No workflows yet. <Link to="/automation/workflow/new">Design one</Link> and start it.
        </p>
      ) : (
        <div className="list">
          {workflows.map((workflow) => {
            const flow = flowSummary(workflow)
            return (
              <ListRow
                key={workflow.id}
                inactive={!workflow.enabled}
                leading={
                  <div>
                    <div className="flex gap-8 items-center">
                      <StatusDot running={workflow.enabled} title={workflow.enabled ? 'Enabled' : 'Disabled'} />
                      <Link to={`/automation/workflow/${workflow.id}`} style={{ fontWeight: 500, color: 'inherit' }}>{workflow.name}</Link>
                      {!workflow.enabled && <span className="text-secondary" style={{ fontSize: 13 }}>Disabled</span>}
                    </div>
                    <div className="text-secondary" style={{ fontSize: 13, marginTop: 2 }}>
                      {flow}
                      {flow ? ' · ' : ''}
                      {workflow.lastRunTime ? (
                        <span className={workflow.lastRunStatus === 'Failure' ? 'text-danger' : undefined}>
                          {'Last run '}{fmtDateTime(workflow.lastRunTime)}{workflow.lastRunStatus ? ` · ${resultLabel(workflow.lastRunStatus)}` : ''}
                        </span>
                      ) : 'Never run'}
                    </div>
                  </div>
                }
                trailing={
                  <button className="btn btn-secondary btn-sm" onClick={() => handleStart(workflow.id)} disabled={busy}>
                    <Play /> Start
                  </button>
                }
                actions={
                  <ActionButtons
                    bare
                    items={[
                      { key: 'design', icon: GitBranch, title: 'Design the flow', onClick: () => navigate(`/automation/workflow/${workflow.id}`) },
                      { key: 'toggle', icon: workflow.enabled ? PowerOff : Power, title: workflow.enabled ? 'Disable' : 'Enable', onClick: () => handleToggle(workflow), disabled: busy },
                      { key: 'delete', icon: Trash2, title: 'Delete', variant: 'danger', onClick: () => handleDelete(workflow.id, workflow.name), disabled: busy },
                    ]}
                  />
                }
              />
            )
          })}
        </div>
      )}
    </div>
  )
}

// The job list already carries the counts (JobRepository.GetAllJobs), so the flow summary
// needs no extra request: `taskCount` is the number of steps, `groupCount` the parallel
// branches the designer made. Older backends report neither, so the summary is left out.
function flowSummary(workflow) {
  if (workflow.taskCount == null) return ''
  return flowLabel({ stepCount: workflow.taskCount, groupCount: workflow.groupCount ?? 0 })
}
