import { useState, useEffect } from 'react'
import { Link } from 'react-router-dom'
import { Plus, Play, Power, PowerOff, Download, Upload, Trash2 } from 'lucide-react'
import { managerApi, backends, absoluteUrl } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'

export default function Jobs() {
  const [jobs, setJobs] = useState([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(null)
  const toast = useToast()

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
    if (!confirm(`Delete job "${name}"?`)) return
    try {
      await managerApi.deleteJob(id)
      toast('Job deleted')
      loadJobs()
    } catch (e) {
      toast(e.message, 'error')
    }
  }

  async function handleToggle(job) {
    try {
      if (job.enabled) await managerApi.disableJob(job.id)
      else await managerApi.enableJob(job.id)
      loadJobs()
    } catch (e) {
      toast(e.message, 'error')
    }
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
      try {
        const job = JSON.parse(await file.text())
        await managerApi.importJob(job)
        toast('Job imported')
        loadJobs()
      } catch (err) {
        toast(err.message, 'error')
      }
    }
    input.click()
  }

  async function handleRun(id) {
    try {
      await managerApi.runJob(id)
      toast('Job started')
      loadJobs()
    } catch (e) {
      toast(e.message, 'error')
    }
  }

  if (loading) return <p className="text-secondary">Loading jobs…</p>
  if (error) return <p className="text-error">Failed to load: {error}</p>

  return (
    <div>
      <div className="flex-between mb-16">
        <span className="text-secondary">{jobs.length} {jobs.length === 1 ? 'job' : 'jobs'}</span>
        <div className="flex gap-6">
          <button className="btn btn-secondary btn-icon" onClick={handleImportJob} title="Import job"><Download /></button>
          <Link to="/automation/job/new" className="btn btn-primary btn-icon" title="New job"><Plus /></Link>
        </div>
      </div>

      {jobs.length === 0 ? (
        <p className="text-secondary">No jobs yet. Create one to get started.</p>
      ) : (
        <div className="list">
          {jobs.map((job) => (
            <div className={`list-row${job.enabled ? '' : ' inactive'}`} key={job.id}>
              <div>
                <div className="flex gap-8 items-center">
                  <span
                    className={`dot${job.enabled ? ' running' : ''}`}
                    title={job.enabled ? 'Enabled' : 'Disabled'}
                  />
                  <Link to={`/automation/job/${job.id}`} style={{ fontWeight: 500, color: 'inherit' }}>{job.name}</Link>
                </div>
                <div className="text-secondary">
                  Last: {job.lastRunTime ? new Date(job.lastRunTime).toLocaleString() : 'never'}
                  {job.lastRunStatus ? ` · ${job.lastRunStatus}` : ''}
                  {job.nextRunTime ? ` · Next: ${new Date(job.nextRunTime).toLocaleString()}` : ''}
                </div>
              </div>
              <div className="row-actions">
                <button className="btn btn-ghost btn-icon" onClick={() => handleRun(job.id)} title="Run"><Play /></button>
                <button className="btn btn-ghost btn-icon" onClick={() => handleToggle(job)} title={job.enabled ? 'Disable' : 'Enable'}>{job.enabled ? <PowerOff /> : <Power />}</button>
                <button className="btn btn-ghost btn-icon" onClick={() => handleExportJob(job.id)} title="Export"><Upload /></button>
                <button className="btn btn-danger btn-icon" onClick={() => handleDelete(job.id, job.name)} title="Delete"><Trash2 /></button>
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
