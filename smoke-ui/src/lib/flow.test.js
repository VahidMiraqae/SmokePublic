import { test, describe } from 'node:test'
import assert from 'node:assert/strict'
import {
  TASK_TYPES,
  makeStep,
  setStepParallel,
  removeStep,
  moveStep,
  buildBlocks,
  buildFlow,
  flowLabel,
  toJobPayload,
  stepsFromJob,
  validateFlow,
  summarizeSession,
} from './flow.js'

function step(name, over = {}) {
  return { ...makeStep(), name, ...over }
}

// A flow with a parallel branch: build, then (deploy + notify + report at the same time).
// `parallel` means "runs at the same time as the step above it", so the step above a flagged
// step anchors the branch and joins it.
function branchFlow() {
  return [
    step('build', { command: 'dotnet build' }),
    step('deploy', { command: 'dotnet run' }),
    step('notify', { command: 'notify.ps1', parallel: true }),
    step('report', { command: 'report.ps1', parallel: true }),
  ]
}

// A branch that leaves the step above it sequential: build, then (deploy + notify) together,
// then cleanup. Flagged step joins the step above, so flagging `notify` branches with deploy.
function pairFlow() {
  return [
    step('build', { command: 'dotnet build' }),
    step('deploy', { command: 'dotnet run' }),
    step('notify', { command: 'notify.ps1', parallel: true }),
    step('cleanup', { command: 'del log.txt' }),
  ]
}

describe('makeStep', () => {
  test('ids are unique across calls', () => {
    assert.notEqual(makeStep().id, makeStep().id)
  })

  test('defaults to a command step that is not parallel', () => {
    const s = makeStep()
    assert.equal(s.type, TASK_TYPES.RUN_COMMAND)
    assert.equal(s.parallel, false)
    assert.equal(s.successExitCodes, '0')
  })
})

describe('setStepParallel', () => {
  test('the first step can never be parallel', () => {
    const next = setStepParallel(branchFlow(), 0, true)
    assert.equal(next[0].parallel, false)
  })

  test('flags the requested step only', () => {
    const next = setStepParallel([step('a'), step('b')], 1, true)
    assert.equal(next[0].parallel, false)
    assert.equal(next[1].parallel, true)
  })
})

describe('removeStep', () => {
  test('a flagged step joins the branch of the step before it', () => {
    // Removing the anchor of a branch keeps the remaining steps parallel.
    const steps = [step('a'), step('b'), step('c', { parallel: true })]
    const next = removeStep(steps, 1)
    assert.deepEqual(next.map(s => s.name), ['a', 'c'])
    assert.deepEqual(buildBlocks(next).map(b => b.steps.length), [2])
  })

  test('a step that lands at the front stops being parallel', () => {
    const steps = [step('a'), step('b', { parallel: true })]
    const next = removeStep(steps, 0)
    assert.equal(next[0].parallel, false)
  })
})

describe('moveStep', () => {
  test('moves a step up and takes its parallel flag with it', () => {
    const steps = [step('a', { command: 'a' }), step('b', { command: 'b' }), step('c', { command: 'c', parallel: true })]
    const next = moveStep(steps, 2, 'up')
    assert.deepEqual(next.map(s => s.name), ['a', 'c', 'b'])
    assert.equal(next[1].parallel, true)
    assert.equal(next[2].parallel, false)
  })

  test('a step cannot move above the first step', () => {
    const steps = [step('a'), step('b')]
    assert.deepEqual(moveStep(steps, 0, 'up'), steps.map(s => ({ ...s })))
  })

  test('a step moved to the front loses its parallel flag', () => {
    const steps = [step('a', { command: 'a' }), step('b', { command: 'b', parallel: true }), step('c', { command: 'c' })]
    const next = moveStep(steps, 1, 'up')
    assert.deepEqual(next.map(s => s.name), ['b', 'a', 'c'])
    assert.equal(next[0].parallel, false)
  })
})

describe('buildBlocks', () => {
  test('all-sequential flows are one block per step', () => {
    const blocks = buildBlocks([step('a'), step('b'), step('c')])
    assert.equal(blocks.length, 3)
    assert.deepEqual(blocks.map(b => b.steps.length), [1, 1, 1])
  })

  test('parallel steps join the block of the step above them', () => {
    const blocks = buildBlocks(branchFlow())
    assert.deepEqual(blocks.map(b => b.steps.map(s => s.name)), [['build'], ['deploy', 'notify', 'report']])
  })

  test('flagging one step makes a two-step branch', () => {
    const blocks = buildBlocks(pairFlow())
    assert.deepEqual(blocks.map(b => b.steps.map(s => s.name)), [['build'], ['deploy', 'notify'], ['cleanup']])
  })

  test('a parallel run of one stays sequential', () => {
    // e.g. after the partner step was deleted: no lone group should be created.
    const blocks = buildBlocks([step('a', { parallel: true })])
    assert.deepEqual(blocks.map(b => b.steps.length), [1])
  })

  test('an empty flow has no blocks', () => {
    assert.deepEqual(buildBlocks([]), [])
  })
})

describe('buildFlow', () => {
  test('a sequential flow is one segment per step', () => {
    const { segments, branches, groupCount } = buildFlow([step('a'), step('b')])
    assert.equal(segments.length, 2)
    assert.ok(segments.every(s => !s.parallel))
    assert.equal(branches.length, 0)
    assert.equal(groupCount, 0)
  })

  test('parallel steps are collected into one branch segment', () => {
    const { segments, branches, stepCount, groupCount } = buildFlow(branchFlow())
    assert.deepEqual(segments.map(s => s.items.length), [1, 3])
    assert.equal(segments[1].parallel, true)
    assert.equal(segments[1].label, '3 in parallel')
    assert.equal(branches.length, 1)
    assert.equal(stepCount, 4)
    assert.equal(groupCount, 1)
  })

  test('items keep their position in the flat step list', () => {
    const { segments } = buildFlow(pairFlow())
    assert.deepEqual(segments.map(s => s.items.map(i => i.index)), [[0], [1, 2], [3]])
  })

  test('segment ids follow the first step so edits do not remount the branch', () => {
    const steps = branchFlow()
    const first = buildFlow(steps).segments.map(s => s.id)
    steps[0] = { ...steps[0], name: 'build again' }
    steps[1] = { ...steps[1], command: 'dotnet run --no-build' }
    assert.deepEqual(buildFlow(steps).segments.map(s => s.id), first)
  })

  test('labels every step, naming unnamed ones by position', () => {
    const { segments } = buildFlow([step('build'), step('')])
    assert.deepEqual(segments.map(s => s.items.map(i => i.label)), [['build'], ['Step 2']])
  })

  test('a branch reports how many steps run together', () => {
    const { branches } = buildFlow(pairFlow())
    assert.equal(branches.length, 1)
    assert.equal(branches[0].label, '2 in parallel')
  })

  test('an empty flow has no segments', () => {
    const { segments, stepCount } = buildFlow([])
    assert.deepEqual(segments, [])
    assert.equal(stepCount, 0)
  })
})

describe('flowLabel', () => {
  test('names sequential flows by step count only', () => {
    assert.equal(flowLabel(buildFlow([step('a'), step('b')])), '2 steps')
    assert.equal(flowLabel(buildFlow([step('a')])), '1 step')
  })

  test('adds the branch count when there are parallel steps', () => {
    assert.equal(flowLabel(buildFlow(branchFlow())), '4 steps · 1 parallel branch')
    assert.equal(flowLabel(buildFlow(pairFlow())), '4 steps · 1 parallel branch')
  })
})

describe('toJobPayload', () => {
  test('builds a trigger-less job (workflows only start by hand)', () => {
    const payload = toJobPayload({ name: 'Release', steps: [step('a', { command: 'dir' })] })
    assert.deepEqual(payload.triggers, [])
    assert.equal(payload.name, 'Release')
    assert.equal(payload.enabled, true)
  })

  test('keeps triggers of an existing job intact', () => {
    const prev = { id: 7, triggers: [{ type: 'Periodic', config: { cronExpression: '0 3 * * *' } }] }
    const payload = toJobPayload({ name: 'x', prevJob: prev, steps: [step('a', { command: 'dir' })] })
    assert.equal(payload.id, 7)
    assert.equal(payload.triggers.length, 1)
  })

  test('orders tasks 1..n in step order', () => {
    const payload = toJobPayload({ name: 'x', steps: branchFlow() })
    assert.deepEqual(payload.tasks.map(t => t.order), [1, 2, 3, 4])
  })

  test('a step that runs with the previous one joins its group', () => {
    const payload = toJobPayload({ name: 'x', steps: branchFlow() })
    assert.deepEqual(payload.tasks.map(t => t.groupId), [null, 'flow-group-1', 'flow-group-1', 'flow-group-1'])
    assert.equal(payload.groups.length, 1)
    assert.equal(payload.groups[0].executionMode, 'Parallel')
    assert.equal(payload.groups[0].failureBehavior, 'FailFast')
  })

  test('a two-step branch leaves the steps around it sequential', () => {
    const payload = toJobPayload({ name: 'x', steps: pairFlow() })
    assert.deepEqual(payload.tasks.map(t => [t.order, t.groupId]), [
      [1, null],
      [2, 'flow-group-1'],
      [3, 'flow-group-1'],
      [4, null],
    ])
  })

  test('group members are adjacent in the order sequence', () => {
    // JobRunner only runs a group when its tasks sit together in the ordered list.
    const payload = toJobPayload({ name: 'x', steps: branchFlow() })
    const byGroup = new Map()
    for (const task of payload.tasks) {
      if (task.groupId == null) continue
      byGroup.set(task.groupId, [...(byGroup.get(task.groupId) || []), task.order])
    }
    for (const orders of byGroup.values()) {
      const contiguous = orders.every((o, i) => i === 0 || o === orders[i - 1] + 1)
      assert.equal(contiguous, true, `group orders ${orders.join(',')} are not adjacent`)
    }
  })

  test('a lone parallel step creates no group', () => {
    const payload = toJobPayload({ name: 'x', steps: [step('a', { command: 'dir', parallel: true })] })
    assert.equal(payload.tasks[0].groupId, null)
    assert.deepEqual(payload.groups, [])
  })

  test('two separate branches get two groups', () => {
    const steps = [
      step('a', { command: 'a' }),
      step('b', { command: 'b', parallel: true }),
      step('c', { command: 'c' }),
      step('d', { command: 'd', parallel: true }),
    ]
    const payload = toJobPayload({ name: 'x', steps })
    assert.equal(payload.groups.length, 2)
    assert.deepEqual(payload.tasks.map(t => t.groupId), [
      payload.groups[0].id,
      payload.groups[0].id,
      payload.groups[1].id,
      payload.groups[1].id,
    ])
  })

  test('group ids stay unique inside one payload', () => {
    const payload = toJobPayload({
      name: 'x',
      steps: [
        step('a', { command: 'a' }),
        step('b', { command: 'b', parallel: true }),
        step('c', { command: 'c' }),
        step('d', { command: 'd', parallel: true }),
      ],
    })
    const ids = payload.groups.map(g => g.id)
    assert.equal(ids.length, 2)
    assert.equal(new Set(ids).size, 2)
  })

  test('command steps send a command, script steps send a script', () => {
    const payload = toJobPayload({
      name: 'x',
      steps: [
        step('cmd', { command: 'net stop svc' }),
        step('ps', { type: TASK_TYPES.POWERSHELL_SCRIPT, script: 'Get-Process' }),
        step('file', { type: TASK_TYPES.POWERSHELL_SCRIPT, scriptType: 'File', scriptFilePath: 'C:\\s.ps1' }),
      ],
    })
    assert.equal(payload.tasks[0].type, TASK_TYPES.RUN_COMMAND)
    assert.equal(payload.tasks[0].config.command, 'net stop svc')
    assert.equal(payload.tasks[1].config.scriptType, 'Inline')
    assert.equal(payload.tasks[1].config.script, 'Get-Process')
    assert.equal(payload.tasks[2].config.scriptType, 'File')
    assert.equal(payload.tasks[2].config.scriptFilePath, 'C:\\s.ps1')
  })

  test('retries use the nested retry object the API expects', () => {
    const payload = toJobPayload({ name: 'x', steps: [step('a', { command: 'dir', retries: 3, retryDelay: 30 })] })
    assert.deepEqual(payload.tasks[0].retry, { maxAttempts: 3, delaySeconds: 30 })
  })

  test('rejects retry settings the backend cannot use', () => {
    const errors = validateFlow({
      name: 'x',
      steps: [step('a', { command: 'dir', retries: 12 }), step('b', { command: 'dir', retryDelay: 9000 })],
    })
    assert.ok(errors.some(e => e.includes('retries must be between')))
    assert.ok(errors.some(e => e.includes('retry delay must be between')))
  })

  test('sends no task ids, and keeps fields the designer does not edit', () => {
    const payload = toJobPayload({
      name: 'x',
      prevJob: { id: 'job-9', notifications: { onFailure: false }, tasks: [{ id: 'old' }] },
      steps: [step('a', { command: 'dir' })],
    })
    assert.equal('id' in payload.tasks[0], false)
    assert.equal(payload.tasks.length, 1)
    assert.equal(payload.id, 'job-9')
    // The designer never edits notifications, but an update replaces the whole definition.
    assert.deepEqual(payload.notifications, { onFailure: false })
  })

  test('carries exit codes, outputs and working directory', () => {
    const payload = toJobPayload({
      name: 'x',
      steps: [step('a', { command: 'dir', successExitCodes: '0,1', workingDirectory: 'C:\\app', outputNames: 'id, status' })],
    })
    assert.equal(payload.tasks[0].config.successExitCodes, '0,1')
    assert.equal(payload.tasks[0].config.workingDirectory, 'C:\\app')
    assert.deepEqual(payload.tasks[0].config.outputs, [
      { name: 'id', mode: 'json' },
      { name: 'status', mode: 'json' },
    ])
  })

  test('task names stay unique so run results can be matched', () => {
    const payload = toJobPayload({ name: 'x', steps: [step('same', { command: 'a' }), step('same', { command: 'b' })] })
    assert.deepEqual(payload.tasks.map(t => t.name), ['same', 'same (2)'])
  })

  test('an emptied timeout keeps the default, only 0 turns it off', () => {
    // The number field clears to '', and Number('') is 0, which the backend reads as
    // "no timeout" - so clearing the field must not silently remove the limit.
    const payload = toJobPayload({
      name: 'x',
      steps: [
        step('a', { command: 'dir', timeoutSeconds: '' }),
        step('b', { command: 'dir', timeoutSeconds: 0 }),
        step('c', { command: 'dir', timeoutSeconds: '45' }),
      ],
    })
    assert.deepEqual(payload.tasks.map(t => t.timeoutSeconds), [300, 0, 45])
  })

  test('unnamed steps are numbered in payload order', () => {
    const payload = toJobPayload({ name: 'x', steps: [step(''), step('')] })
    assert.deepEqual(payload.tasks.map(t => t.name), ['Step 1', 'Step 2'])
  })
})

describe('stepsFromJob', () => {
  test('reads a saved payload back into the same steps', () => {
    const payload = toJobPayload({ name: 'Release', steps: branchFlow() })
    const steps = stepsFromJob(payload)
    assert.deepEqual(steps.map(s => s.name), ['build', 'deploy', 'notify', 'report'])
    assert.deepEqual(steps.map(s => s.parallel), [false, false, true, true])
  })

  test('round-trips the payload unchanged', () => {
    const payload = toJobPayload({ name: 'Release', steps: branchFlow() })
    const again = toJobPayload({ name: 'Release', prevJob: payload, steps: stepsFromJob(payload) })
    assert.deepEqual(again.tasks.map(t => [t.name, t.order, t.groupId]), payload.tasks.map(t => [t.name, t.order, t.groupId]))
    assert.deepEqual(again.groups.map(g => g.id), payload.groups.map(g => g.id))
  })

  test('sorts tasks by order and reads retry and script fields', () => {
    const job = {
      tasks: [
        { id: 2, name: 'second', order: 2, type: TASK_TYPES.POWERSHELL_SCRIPT, config: { script: 'dir' }, retry: { maxAttempts: 4, delaySeconds: 15 }, groupId: 9 },
        { id: 1, name: 'first', order: 1, type: TASK_TYPES.RUN_COMMAND, config: { command: 'whoami' }, groupId: 9 },
      ],
      groups: [{ id: 9, executionMode: 'Parallel' }],
    }
    const steps = stepsFromJob(job)
    assert.deepEqual(steps.map(s => s.name), ['first', 'second'])
    assert.equal(steps[1].retries, 4)
    assert.equal(steps[1].retryDelay, 15)
    assert.equal(steps[1].script, 'dir')
    assert.equal(steps[1].parallel, true)
  })

  test('a sequential group is not a branch', () => {
    const job = {
      tasks: [
        { id: 1, name: 'a', order: 1, groupId: 3 },
        { id: 2, name: 'b', order: 2, groupId: 3 },
      ],
      groups: [{ id: 3, executionMode: 'Sequential' }],
    }
    assert.deepEqual(stepsFromJob(job).map(s => s.parallel), [false, false])
  })
})

describe('validateFlow', () => {
  test('requires a name', () => {
    const errors = validateFlow({ name: '  ', steps: [step('a', { command: 'dir' })] })
    assert.ok(errors.some(e => e.toLowerCase().includes('name')))
  })

  test('requires at least one step', () => {
    const errors = validateFlow({ name: 'x', steps: [] })
    assert.ok(errors.some(e => e.toLowerCase().includes('step')))
  })

  test('rejects a parallel first step', () => {
    const errors = validateFlow({ name: 'x', steps: [step('a', { command: 'dir', parallel: true })] })
    assert.ok(errors.some(e => e.includes('first step')))
  })

  test('requires a command on command steps and a script on script steps', () => {
    const errors = validateFlow({
      name: 'x',
      steps: [step('empty'), step('ps', { type: TASK_TYPES.POWERSHELL_SCRIPT })],
    })
    assert.ok(errors.some(e => e.includes('empty')))
    assert.ok(errors.some(e => e.includes('ps')))
  })

  test('requires a path for script-file steps', () => {
    const errors = validateFlow({
      name: 'x',
      steps: [step('ps', { type: TASK_TYPES.POWERSHELL_SCRIPT, scriptType: 'File' })],
    })
    assert.ok(errors.some(e => e.includes('file path')))
  })

  test('a valid flow has no errors', () => {
    assert.deepEqual(validateFlow({ name: 'x', steps: branchFlow() }), [])
  })
})

describe('summarizeSession', () => {
  const payload = toJobPayload({ name: 'x', steps: branchFlow() })

  test('matches session task rows to payload tasks', () => {
    const summary = summarizeSession(
      { sessionId: 'sess-42', status: 'Success', tasks: [
        { taskName: 'build', result: 'Success', exitCode: 0, startTime: '2026-12-15T10:00:00', endTime: '2026-12-15T10:00:01' },
        { taskName: 'deploy', result: 'Success', exitCode: 0 },
        { taskName: 'notify', result: 'Success', exitCode: 0 },
        { taskName: 'report', result: 'Success', exitCode: 0 },
      ] },
      payload,
    )
    assert.equal(summary.sessionId, 'sess-42')
    assert.equal(summary.ok, true)
    assert.equal(summary.rows.length, 4)
    assert.ok(summary.rows.every(r => r.ok))
    assert.equal(summary.rows[0].exitCode, 0)
    assert.equal(summary.rows[0].durationMs, 1000)
  })

  test('reads the job verdict from either session endpoint', () => {
    // GET /sessions/{id} calls it `result`, GET /sessions/{id}/progress calls it `status`.
    assert.equal(summarizeSession({ result: 'Failure' }, payload).failed, true)
    assert.equal(summarizeSession({ status: 'Running' }, payload).result, 'Running')
  })

  test('marks branch rows as parallel', () => {
    const summary = summarizeSession({ result: 'Success', tasks: [] }, payload)
    assert.deepEqual(summary.rows.map(r => r.parallel), [false, true, true, true])
  })

  test('flags skipped work when a critical step fails', () => {
    const summary = summarizeSession(
      { result: 'Failure', tasks: [
        { taskName: 'build', result: 'Failed', exitCode: 1, stdErr: 'boom\nat line 3' },
        { taskName: 'deploy', result: 'Skipped' },
      ] },
      payload,
    )
    assert.equal(summary.failed, true)
    assert.equal(summary.rows[0].failed, true)
    assert.equal(summary.rows[0].error, 'boom')
    assert.equal(summary.rows[1].skipped, true)
    assert.equal(summary.rows[2].status, 'pending')
    assert.equal(summary.failedCount, 1)
    assert.equal(summary.skippedCount, 1)
    assert.equal(summary.pendingCount, 2)
  })

  test('an empty run leaves every step pending', () => {
    const summary = summarizeSession({ sessionId: 's1', status: 'Running', completionPercentage: 0, tasks: [] }, payload)
    assert.equal(summary.result, 'Running')
    assert.equal(summary.completion, 0)
    assert.ok(summary.rows.every(r => r.status === 'pending'))
  })
})
