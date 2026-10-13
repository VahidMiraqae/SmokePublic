import { useState, useEffect } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { managerApi, backends, absoluteUrl } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'

export default function Dashboard() {
  const [jobs, setJobs] = useState([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(null)
  const toast = useToast()
  const navigate = useNavigate()

  useEffect(() => { loadJobs() }, [])

  async function loadJobs() {
    try {
      setError(null)
      const data = await managerApi.getJobs()
      setJobs(data)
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
      toast(`Job ${job.enabled ? 'disabled' : 'enabled'}`)
      loadJobs()
    } catch (e) {
      toast(e.message, 'error')
    }
  }

  async function handleExportJob(id) {
    try {
      window.open(absoluteUrl(backends.manager, `/jobs/${id}/export`), '_blank')
      toast('Job exported')
    } catch (e) {
      toast(e.message, 'error')
    }
  }

  async function handleImportJob() {
    const input = document.createElement('input')
    input.type = 'file'
    input.accept = '.json'
    input.onchange = async (e) => {
      const file = e.target.files[0]
      if (!file) return
      try {
        const text = await file.text()
        const job = JSON.parse(text)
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

  function statusBadge(status) {
    if (!status) return <span className="badge badge-neutral">Never run</span>
    if (status === 'Success') return <span className="badge badge-success">Success</span>
    if (status === 'Failure') return <span className="badge badge-danger">Failure</span>
    return <span className="badge badge-warning">{status}</span>
  }

  if (loading) return <p className="text-center text-secondary mt-16">Loading jobs...</p>
  if (error) return <p className="text-center mt-16">Failed to load: {error}</p>

  return (
    <>
      <div className="flex-between mb-16">
        <h1>Jobs</h1>
        <div className="flex gap-8">
          <button className="btn btn-outline btn-sm" onClick={handleImportJob}>Import Job</button>
          <Link to="/automation/job/new" className="btn btn-primary">+ New Job</Link>
        </div>
      </div>

      {jobs.length === 0 && (
        <p className="text-secondary text-center mt-16">No jobs yet. Create one to get started.</p>
      )}

      {jobs.map(job => (
        <div className="card" key={job.id}>
          <div className="flex-between">
            <div>
              <Link to={`/automation/job/${job.id}`} style={{ fontSize: 16, fontWeight: 600 }}>{job.name}</Link>
              <div className="text-secondary mt-8">
                Last run: {job.lastRunTime ? new Date(job.lastRunTime).toLocaleString() : '—'}
                {job.lastRunStatus && ' · '}{statusBadge(job.lastRunStatus)}
              </div>
              {job.nextRunTime && (
                <div className="text-secondary" style={{ fontSize: 12 }}>
                  Next run: {new Date(job.nextRunTime).toLocaleString()}
                </div>
              )}
            </div>
            <div className="flex gap-8">
              <button className="btn btn-primary btn-sm" onClick={() => navigate(`/automation/job/${job.id}`)}>Edit</button>
              <button className="btn btn-outline btn-sm" onClick={() => handleExportJob(job.id)}>Export</button>
              <button className="btn btn-success btn-sm" onClick={() => handleRun(job.id)}>Run</button>
              <button className="btn btn-outline btn-sm" onClick={() => handleToggle(job)}>
                {job.enabled ? 'Disable' : 'Enable'}
              </button>
              <button className="btn btn-danger btn-sm" onClick={() => handleDelete(job.id, job.name)}>Delete</button>
            </div>
          </div>
        </div>
      ))}
    </>
  )
}
