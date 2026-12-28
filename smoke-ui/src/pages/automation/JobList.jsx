import { useNavigate } from 'react-router-dom'
import { GitBranch, ListChecks, Play, Plus, Upload } from 'lucide-react'
import { managerApi, backends, absoluteUrl } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import PageShell from '../../components/PageShell.jsx'
import Loading from '../../components/Loading.jsx'
import EmptyState from '../../components/EmptyState.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import ItemMenu from '../../components/ItemMenu.jsx'
import StatusDot from '../../components/StatusDot.jsx'
import { clickable } from '../../lib/clickable.js'
import { fmtDateTime } from '../../lib/dateFmt.js'
import { useAsyncAction } from '../../lib/useAsyncAction.js'
import { useResource } from '../../lib/useResource.js'
import { flowLabel } from '../../lib/flow.js'
import { askConfirm } from '../../lib/confirm.js'
import { resultLabel } from './results.js'

// Workflows are jobs nobody schedules: they have no triggers, so they can only be started by hand. Same table, same
// runner, so starting one is starting a job. Both tabs read the same rows on purpose: the Jobs tab lists every job and
// its schedule, the other one lists the same records as flows. Nothing is duplicated, and editing one is editing the other.
const isWorkflow = (job) => (job.triggerCount ?? 0) === 0

const KINDS = {
  job: { icon: ListChecks, one: 'job', many: 'jobs', path: '/automation/job', shown: () => true },
  workflow: { icon: GitBranch, one: 'workflow', many: 'workflows', path: '/automation/workflow', shown: isWorkflow },
}

// The job list already carries the counts (JobRepository.GetAllJobs): `taskCount` is the number of steps, `groupCount`
// the parallel branches. Older backends report neither, so the summary is left out.
const flowOf = (job) => (job.taskCount == null ? '' : flowLabel({ stepCount: job.taskCount, groupCount: job.groupCount ?? 0 }))

export default function JobList({ frame, kind, onShowRuns }) {
  const k = KINDS[kind]
  const { data, error, reload } = useResource(() => managerApi.getJobs())
  const toast = useToast()
  const navigate = useNavigate()
  const { busy, run } = useAsyncAction(toast)
  const jobs = data?.filter(k.shown)

  // The run endpoint only creates the run, so there is no outcome to report here.
  const start = (job) => run(() => managerApi.runJob(job.id), {
    onSuccess: () => { toast(`"${job.name}" started`, 'success', { label: 'Show runs', onClick: onShowRuns }); reload() },
  })
  const toggle = (job) => run(() => (job.enabled ? managerApi.disableJob(job.id) : managerApi.enableJob(job.id)), { onSuccess: reload })
  const remove = async (job) => {
    if (!(await askConfirm(`Delete ${k.one} "${job.name}"? Its run history goes with it.`, { action: `Delete ${k.one}` }))) return
    await run(() => managerApi.deleteJob(job.id), { onSuccess: reload })
  }
  const exportJob = (job) => window.open(absoluteUrl(backends.manager, `/jobs/${job.id}/export`), '_blank')

  function importJob() {
    const input = document.createElement('input')
    input.type = 'file'
    input.accept = '.json'
    input.onchange = async (e) => {
      const file = e.target.files[0]
      if (!file) return
      await run(async () => { await managerApi.importJob(JSON.parse(await file.text())); return true }, {
        onSuccess: () => { toast('Imported', 'success'); reload() },
      })
    }
    input.click()
  }

  const create = () => navigate(`${k.path}/new`)

  return (
    <PageShell {...frame} actions={
      <>
        {kind === 'job' && <button className="btn btn-ghost btn-icon" onClick={importJob} disabled={busy} title="Import a job file" aria-label="Import a job file"><Upload /></button>}
        <button className="btn btn-primary" onClick={create}><Plus /> New {k.one}</button>
      </>
    }>
      <ErrorText message={error} prefix={jobs ? '' : `Could not load the ${k.many}: `} className="mb-8" onRetry={reload} />
      {!jobs && !error && <Loading label={k.many} />}
      {jobs?.length === 0 && <EmptyState icon={k.icon} title={`No ${k.many} yet`} action={<button className="btn btn-primary" onClick={create}>New {k.one}</button>} />}
      <div className="tiles">
        {jobs?.map((job) => (
          <div key={job.id} data-item className={`list-row clickable${job.enabled ? '' : ' inactive'}`} {...clickable(() => navigate(`${k.path}/${job.id}`))}>
            <StatusDot running={job.enabled} title={job.enabled ? 'Enabled' : 'Disabled'} />
            <div className="row-text">
              <div className="list-title" title={job.name}>{job.name}</div>
              <div className="list-sub">
                {job.lastRunTime ? (
                  <span className={job.lastRunStatus === 'Failure' ? 'text-danger' : undefined} title="Last run">
                    {job.lastRunStatus ? `${resultLabel(job.lastRunStatus)} ` : ''}{fmtDateTime(job.lastRunTime)}
                  </span>
                ) : 'Never run'}
                {kind === 'job' && job.enabled && job.nextRunTime ? ` · Next ${fmtDateTime(job.nextRunTime)}` : ''}
                {kind === 'workflow' && flowOf(job) ? ` · ${flowOf(job)}` : ''}
              </div>
            </div>
            <button className="btn btn-ghost btn-sm btn-icon" onClick={(e) => { e.stopPropagation(); start(job) }} disabled={busy} title="Run now" aria-label="Run now"><Play /></button>
            <ItemMenu item={{ kind: 'job', id: job.id, title: job.name }} onDelete={() => remove(job)}
              extra={[
                { label: 'Edit', onClick: () => navigate(`${k.path}/${job.id}`) },
                { label: job.enabled ? 'Disable' : 'Enable', onClick: () => toggle(job), disabled: busy },
                { label: 'Export', onClick: () => exportJob(job) },
              ]} />
          </div>
        ))}
      </div>
    </PageShell>
  )
}
