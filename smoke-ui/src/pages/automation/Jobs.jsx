import { useState, useEffect } from 'react'
import { Link } from 'react-router-dom'
import { Plus, Play, Power, PowerOff, Download, Upload, Trash2 } from 'lucide-react'
import { managerApi, backends, absoluteUrl } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import Loading from '../../components/Loading.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import ListRow from '../../components/ListRow.jsx'
import StatusDot from '../../components/StatusDot.jsx'
import ActionButtons from '../../components/ActionButtons.jsx'
import { fmtDateTime } from '../../lib/dateFmt.js'
import { useAsyncAction } from '../../lib/useAsyncAction.js'
import { askConfirm } from '../../lib/confirm.js'

function resultLabel(status) {
  if (status === 'Success') return 'Succeeded'
  if (status === 'Failure') return 'Failed'
  return status
}

export default function Jobs() {
  const [jobs, setJobs] = useState([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(null)
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  useEffect(() => { loadJobs() }, [])

  async function loadJobs() {
    try {
      setError(null)
      setJobs(await managerApi.getJobs())
    } catch (e) {
      setError(e.message)
    } finally {
      setLoading(false)
    }
  }

  async function handleDelete(id, name) {
    if (!(await askConfirm(`Delete job "${name}"?`, { action: 'Delete job' }))) return
    await run(() => managerApi.deleteJob(id), {
      onSuccess: () => { toast('Job deleted'); loadJobs() },
    })
  }

  async function handleToggle(job) {
    await run(() => (job.enabled ? managerApi.disableJob(job.id) : managerApi.enableJob(job.id)), {
      onSuccess: () => loadJobs(),
    })
  }

  function handleExportJob(id) {
    window.open(absoluteUrl(backends.manager, `/jobs/${id}/export`), '_blank')
  }

  function handleImportJob() {
    const input = document.createElement('input')
    input.type = 'file'
    input.accept = '.json'
    input.onchange = async (e) => {
      const file = e.target.files[0]
      if (!file) return
      await run(async () => {
        const job = JSON.parse(await file.text())
        await managerApi.importJob(job)
      }, {
        onSuccess: () => { toast('Job imported'); loadJobs() },
      })
    }
    input.click()
  }

  async function handleRun(id) {
    await run(() => managerApi.runJob(id), {
      onSuccess: () => { toast('Job started'); loadJobs() },
    })
  }

  if (loading) return <Loading label="jobs" />
  if (error) return <ErrorText message={error} prefix="Failed to load: " onRetry={loadJobs} />

  return (
    <div>
      {busy && <Loading label="job" />}
      <div className="flex-between mb-16">
        <span className="text-secondary">{jobs.length} {jobs.length === 1 ? 'job' : 'jobs'}</span>
        <div className="flex gap-8">
          <button className="btn btn-ghost" onClick={handleImportJob} disabled={busy}>
            <Download /> Import
          </button>
          <Link to="/automation/job/new" className="btn btn-primary">
            <Plus /> New job
          </Link>
        </div>
      </div>

      {jobs.length === 0 ? (
        <p className="text-secondary">
          No jobs yet. <Link to="/automation/job/new">Create a job</Link> or import one.
        </p>
      ) : (
        <div className="list">
          {jobs.map((job) => (
            <ListRow
              key={job.id}
              inactive={!job.enabled}
              leading={
                <div>
                  <div className="flex gap-8 items-center">
                    <StatusDot running={job.enabled} title={job.enabled ? 'Enabled' : 'Disabled'} />
                    <Link to={`/automation/job/${job.id}`} style={{ fontWeight: 500, color: 'inherit' }}>{job.name}</Link>
                    {!job.enabled && <span className="text-secondary" style={{ fontSize: 13 }}>Disabled</span>}
                  </div>
                  <div className="text-secondary" style={{ fontSize: 13, marginTop: 2 }}>
                    {job.lastRunTime ? (
                      <span className={job.lastRunStatus === 'Failure' ? 'text-danger' : undefined}>
                        Last run {fmtDateTime(job.lastRunTime)}{job.lastRunStatus ? ` · ${resultLabel(job.lastRunStatus)}` : ''}
                      </span>
                    ) : 'Never run'}
                    {job.enabled && job.nextRunTime ? ` · Next ${fmtDateTime(job.nextRunTime)}` : ''}
                  </div>
                </div>
              }
              trailing={
                <button className="btn btn-secondary btn-sm" onClick={() => handleRun(job.id)} disabled={busy}>
                  <Play /> Run
                </button>
              }
              actions={
                <ActionButtons
                  bare
                  items={[
                    { key: 'toggle', icon: job.enabled ? PowerOff : Power, title: job.enabled ? 'Disable' : 'Enable', onClick: () => handleToggle(job), disabled: busy },
                    { key: 'export', icon: Upload, title: 'Export', onClick: () => handleExportJob(job.id) },
                    { key: 'delete', icon: Trash2, title: 'Delete', onClick: () => handleDelete(job.id, job.name), variant: 'danger', disabled: busy },
                  ]}
                />
              }
            />
          ))}
        </div>
      )}
    </div>
  )
}
