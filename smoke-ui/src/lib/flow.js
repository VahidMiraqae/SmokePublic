// Workflow flow logic.
//
// A workflow is a plain automation job (see pages/automation/JobEditor.jsx), so the
// payload built here matches the job API exactly:
//   - task types are 'RunCommand' | 'RunPowerShellScript'
//   - script config is flat on task.config (command / script / scriptFilePath / arguments /
//     workingDirectory / successExitCodes / outputs)
//   - retries are a nested object: retry: { maxAttempts, delaySeconds } where maxAttempts
//     counts extra tries after a failure (JobRunner.cs: `maxAttempts = Retry.MaxAttempts + 1`)
//   - a step that runs alongside the previous one becomes a job group, and the backend only
//     runs a group when its tasks are adjacent in the 1-based order sequence
//     (JobRunner.cs walks tasks with `i += groupTasks.Count`).
//
// Task and group ids are assigned by the server, so a payload only ever carries structure.
//
// The designer keeps a flat list of steps, each with a `parallel` flag meaning "run with the
// previous step". This module is the single source of truth for turning that list into
// blocks (used by both the designer and the workflow list) and for the order/group payload.

export const TASK_TYPES = {
  RUN_COMMAND: 'RunCommand',
  POWERSHELL_SCRIPT: 'RunPowerShellScript',
}

export const SCRIPT_TYPES = {
  INLINE: 'Inline',
  FILE: 'File',
}

// Guards the designer only. The backend checks the job name and that it has at least one
// task, and puts no ceiling on the step count or on these timeout/retry ranges.
const MAX_STEPS = 50

// What a step starts with, and what an emptied Timeout field falls back to. Only an explicit
// 0 means "no timeout" (JobRunner.cs treats 0 that way), so clearing the field must not
// silently turn the timeout off.
const DEFAULT_TIMEOUT_SECONDS = 300

let nextStepId = 1

// The timeout input is a number field, so clearing it leaves an empty string, and Number('')
// is 0, which would mean no timeout. Empty or unusable values keep the default.
function timeoutSecondsOf(value) {
  if (value === '' || value === null || value === undefined) return DEFAULT_TIMEOUT_SECONDS
  const parsed = Number(value)
  return Number.isFinite(parsed) && parsed >= 0 ? Math.trunc(parsed) : DEFAULT_TIMEOUT_SECONDS
}

// One step of a flow. Everything the designer edits lives on the step itself (flat on
// purpose, unlike the nested config the API expects), so step fields map 1:1 to the payload.
export function makeStep(type = TASK_TYPES.RUN_COMMAND, parallel = false) {
  return {
    id: `step-${nextStepId++}`,
    type,
    parallel,
    name: '',
    // RunCommand
    command: '',
    // RunPowerShellScript
    scriptType: SCRIPT_TYPES.INLINE,
    script: '',
    scriptFilePath: '',
    arguments: '',
    workingDirectory: '',
    // shared
    successExitCodes: '0',
    outputNames: '',
    timeoutSeconds: DEFAULT_TIMEOUT_SECONDS,
    critical: true,
    // JobRunner treats maxAttempts as extra tries after the first failure (0 = no retry).
    retries: 0,
    retryDelay: 0,
  }
}

// Existing job tasks -> designer steps. Task order decides the sequence; inside a group the
// first task stays unflagged (it anchors the branch) and the rest are flagged, which builds
// the identical group again on re-save. A Sequential group is deliberately not drawn as a
// branch: the canvas has no control for that shape, so its tasks are read back as ordinary
// steps in their stored order, which runs the same chain. Re-saving replaces the group with
// no group, so a hand-written Sequential group does not survive a trip through the designer.
export function stepsFromJob(job) {
  const byGroup = new Map()
  for (const g of job?.groups || []) {
    if (g?.id) byGroup.set(g.id, g)
  }
  const grouped = new Set()
  for (const [id, g] of byGroup) {
    if (isParallelGroup(g)) grouped.add(id)
  }

  const tasks = [...(job?.tasks || [])].sort((a, b) => (a?.order || 0) - (b?.order || 0))
  const steps = []
  let prevGroupId = null
  for (const task of tasks) {
    const cfg = task?.config || {}
    const isPs = task?.type === TASK_TYPES.POWERSHELL_SCRIPT
    const parallel = task.groupId != null && grouped.has(task.groupId) && task.groupId === prevGroupId && steps.length > 0
    prevGroupId = task.groupId ?? null
    steps.push({
      ...makeStep(isPs ? TASK_TYPES.POWERSHELL_SCRIPT : TASK_TYPES.RUN_COMMAND, parallel),
      name: task?.name || '',
      command: cfg.command || '',
      scriptType: cfg.scriptType || SCRIPT_TYPES.INLINE,
      script: cfg.script || '',
      scriptFilePath: cfg.scriptFilePath || '',
      arguments: cfg.arguments || '',
      workingDirectory: cfg.workingDirectory || '',
      successExitCodes: cfg.successExitCodes || '0',
      outputNames: (cfg.outputs || []).map(o => o?.name).filter(Boolean).join(', '),
      timeoutSeconds: task?.timeoutSeconds ?? DEFAULT_TIMEOUT_SECONDS,
      critical: task?.critical !== false,
      retries: task?.retry?.maxAttempts ?? 0,
      retryDelay: task?.retry?.delaySeconds ?? 0,
    })
  }
  return steps
}

function isParallelGroup(group) {
  return !!group && group.executionMode !== 'Sequential'
}

// The first step can never run in parallel with a previous step.
export function setStepParallel(steps, index, parallel) {
  if (index <= 0) return steps.map(s => ({ ...s, parallel: false }))
  return steps.map((s, i) => (i === index ? { ...s, parallel } : s))
}

// Drop a step. Whatever was flagged to run with it now joins the step before it, and a step
// that lands at index 0 loses its flag.
export function removeStep(steps, index) {
  const next = steps.filter((_, i) => i !== index)
  if (next.length > 0 && next[0].parallel) next[0] = { ...next[0], parallel: false }
  return next
}

// Move a step, keeping "runs with previous" attached to the step that moves.
// index === 0 always clears the flag; a step landing at index 0 can't be parallel.
export function moveStep(steps, index, direction) {
  const target = direction === 'up' ? index - 1 : index + 1
  if (target < 0 || target >= steps.length) return steps
  const next = [...steps]
  const from = { ...next[index] }
  const to = { ...next[target] }
  if (target === 0) from.parallel = false
  if (index === 0) to.parallel = false
  next[index] = to
  next[target] = from
  return next
}

export function isParallelWithPrevious(step) {
  return !!step?.parallel
}

// Contiguous runs of parallel steps become blocks; a step with `parallel: true` joins the
// block of the step before it, and that step anchors the branch: [a, b, c(+)] runs a first
// and then b and c together. To branch without the step above, flag the branch's second
// step: [a, b, c(+), d] runs a, then b and c at the same time, then d. Steps with no partner
// (a run of one) stay sequential, so deleting a step can't leave a lone group behind.
export function buildBlocks(steps) {
  const blocks = []
  for (const step of steps || []) {
    if (step.parallel && blocks.length > 0) {
      blocks[blocks.length - 1].steps.push(step)
    } else {
      blocks.push({ steps: [step] })
    }
  }
  return blocks
}

function displayName(step, index) {
  return step.name?.trim() || `Step ${index + 1}`
}

// Layout for the designer. Every block becomes one segment: a single step, or a branch that
// holds the steps running together. Items keep their position in the flat step list (`index`),
// which is what the edit handlers address, and the segment id is the first step's id, so
// renaming or editing a step never remounts the branch around it.
export function buildFlow(steps) {
  const blocks = buildBlocks(steps)
  const segments = []
  let index = 0

  for (const block of blocks) {
    const items = []
    for (const step of block.steps) {
      items.push({ step, index, label: displayName(step, index) })
      index++
    }
    segments.push({
      id: block.steps[0].id,
      parallel: items.length > 1,
      items,
      label: items.length > 1 ? `${items.length} in parallel` : '',
    })
  }

  const branches = segments.filter(segment => segment.parallel)
  return { segments, branches, stepCount: (steps || []).length, groupCount: branches.length }
}

// "4 steps · 1 parallel branch", used by the designer header and the workflow list.
export function flowLabel({ stepCount, groupCount }) {
  const parts = [`${stepCount} ${stepCount === 1 ? 'step' : 'steps'}`]
  if (groupCount > 0) parts.push(`${groupCount} parallel ${groupCount === 1 ? 'branch' : 'branches'}`)
  return parts.join(' · ')
}

// Flat step list -> the job payload. Orders are 1-based and a group's members are adjacent
// in the order sequence. Group and task ids are left to the server (JobRepository.CreateJob
// rewrites both with new guids), so a payload only carries the structure.
// The only group shape written here is Parallel + FailFast, which is what the canvas draws:
// the members start together and the block finishes before the next step starts. The backend
// also understands Sequential groups, where the members start together but then chain one
// after another inside the block, and that needs a control of its own here, so the designer
// never produces it.
export function toJobPayload({ name, description, enabled, prevJob, steps }) {
  const list = steps || []
  const tasks = []
  const groups = []
  const usedNames = new Set()
  const blocks = buildBlocks(list)
  let order = 1
  let groupSeq = 0

  for (const block of blocks) {
    const parallel = block.steps.length > 1
    let groupId = null
    if (parallel) {
      groupId = `flow-group-${++groupSeq}`
      groups.push({ id: groupId, executionMode: 'Parallel', failureBehavior: 'FailFast' })
    }

    for (const step of block.steps) {
      const isPs = step.type === TASK_TYPES.POWERSHELL_SCRIPT
      const config = {
        command: isPs ? '' : step.command || '',
        scriptType: SCRIPT_TYPES.INLINE,
        script: '',
        scriptFilePath: '',
        arguments: step.arguments || '',
        workingDirectory: step.workingDirectory || '',
        successExitCodes: step.successExitCodes || '',
        outputs: parseOutputNames(step.outputNames),
      }
      if (isPs) {
        if (step.scriptType === SCRIPT_TYPES.FILE) {
          config.scriptType = SCRIPT_TYPES.FILE
          config.scriptFilePath = step.scriptFilePath || ''
        } else {
          config.script = step.script || ''
        }
      }

      const task = {
        // Session progress only carries task names, so keep them unique for the run panel.
        name: uniqueName(displayName(step, tasks.length), usedNames),
        order,
        groupId,
        critical: step.critical !== false,
        timeoutSeconds: timeoutSecondsOf(step.timeoutSeconds),
        retry: { maxAttempts: step.retries || 0, delaySeconds: step.retryDelay || 0 },
        type: isPs ? TASK_TYPES.POWERSHELL_SCRIPT : TASK_TYPES.RUN_COMMAND,
        config,
      }
      tasks.push(task)
      order++
    }
  }

  return {
    // Spread the loaded job so fields the designer does not edit (notifications,
    // deleteAfterRun, ...) survive an update, which replaces the whole definition.
    ...(prevJob || {}),
    name: (name || '').trim(),
    description: description || '',
    enabled: enabled !== false,
    // Triggers belong to the job editor: a workflow has none, and opening a scheduled job
    // here must not drop its schedule.
    triggers: prevJob?.triggers || [],
    tasks,
    groups,
  }
}

function uniqueName(base, used) {
  let name = base
  let n = 2
  while (used.has(name)) {
    name = `${base} (${n++})`
  }
  used.add(name)
  return name
}

// Output declarations match TaskOutputDeclaration: { name, mode: 'json' }.
function parseOutputNames(value) {
  const names = String(value || '').split(',').map(s => s.trim()).filter(Boolean)
  return names.map(name => ({ name, mode: 'json' }))
}

// Groups that would be created for the current steps (used for hints/summary only).
export function countGroups(steps) {
  return buildBlocks(steps).filter(b => b.steps.length > 1).length
}

export function validateFlow({ name, steps }) {
  const errors = []
  if (!(name || '').trim()) errors.push('Workflow name is required')

  const list = steps || []
  if (list.length === 0) errors.push('Add at least one step')
  if (list.length > MAX_STEPS) errors.push(`A workflow can have at most ${MAX_STEPS} steps`)

  if (list.length > 0 && list[0].parallel) errors.push('The first step cannot run in parallel with a previous step')

  list.forEach((step, i) => {
    const where = displayName(step, i)
    if (step.type === TASK_TYPES.POWERSHELL_SCRIPT) {
      if (step.scriptType === SCRIPT_TYPES.FILE) {
        if (!step.scriptFilePath?.trim()) errors.push(`${where}: script file path is required`)
      } else if (!step.script?.trim()) {
        errors.push(`${where}: script is required`)
      }
    } else if (!step.command?.trim()) {
      errors.push(`${where}: command is required`)
    }

    if (step.timeoutSeconds != null && (step.timeoutSeconds < 0 || step.timeoutSeconds > 86400)) {
      errors.push(`${where}: timeout must be between 0 and 86400 seconds`)
    }
    if (step.retries != null && (step.retries < 0 || step.retries > 10)) {
      errors.push(`${where}: retries must be between 0 and 10`)
    }
    if (step.retryDelay != null && (step.retryDelay < 0 || step.retryDelay > 3600)) {
      errors.push(`${where}: retry delay must be between 0 and 3600 seconds`)
    }
  })

  return errors
}

// A task row's verdict lives in `result`: Success / Failed / Skipped. A row that is missing
// means the run never reached that step.
function verdictOf(record) {
  return String(record?.result || '').toLowerCase()
}

const FAILED_STATUSES = new Set(['failed', 'failure', 'error', 'critical', 'faulted'])
const SKIPPED_STATUSES = new Set(['skipped'])

function firstLine(text) {
  const value = String(text || '').trim()
  if (!value) return ''
  return value.split(/\r?\n/)[0].slice(0, 300)
}

// Full text for the run panel, kept short enough to render inline.
const MAX_OUTPUT = 4000

function truncate(text) {
  const value = String(text || '').trim()
  if (value.length <= MAX_OUTPUT) return value
  return `${value.slice(0, MAX_OUTPUT)}\n...`
}

// Flattens a session into one summary for the run panel. Both session endpoints return the
// same task rows (TaskLogRecord: taskName, startTime, endTime, result, exitCode, stdOut,
// stdErr, orderInSession); they differ in where the job verdict sits - the detail endpoint
// says `result`, the progress endpoint says `status` and falls back to "Running".
// `payload` is the job that was run: rows are keyed by task name, so the panel keeps the
// designed order and can show steps the run never reached. Task name is the only link the
// session keeps to a step - the backend's TaskLogRecord has no task id - so renaming a step
// after a run leaves that run's rows unmatched, and the panel shows its old name.
export function summarizeSession(session, payload) {
  const records = session?.tasks || []
  const byName = new Map()
  for (const record of records) {
    const key = String(record?.taskName || '')
    if (key && !byName.has(key)) byName.set(key, record)
  }

  const rows = (payload?.tasks || []).map((task, index) => {
    const record = byName.get(String(task?.name || '')) || {}
    const status = verdictOf(record)
    const started = Date.parse(record?.startTime || '')
    const ended = Date.parse(record?.endTime || '')
    return {
      name: task?.name || `Step ${index + 1}`,
      parallel: task?.groupId != null,
      status: status || 'pending',
      ok: status === 'success',
      failed: FAILED_STATUSES.has(status),
      skipped: SKIPPED_STATUSES.has(status),
      exitCode: record?.exitCode ?? null,
      durationMs: Number.isFinite(started) && Number.isFinite(ended) ? Math.max(0, ended - started) : null,
      error: firstLine(record?.stdErr),
      output: truncate(record?.stdOut),
    }
  })

  const result = String(session?.status || session?.result || '').trim()
  return {
    sessionId: session?.sessionId ?? null,
    result: result || null,
    ok: result.toLowerCase() === 'success',
    failed: FAILED_STATUSES.has(result.toLowerCase()),
    completion: session?.completionPercentage ?? null,
    rows,
    failedCount: rows.filter(r => r.failed).length,
    skippedCount: rows.filter(r => r.skipped).length,
    pendingCount: rows.filter(r => r.status === 'pending').length,
  }
}
