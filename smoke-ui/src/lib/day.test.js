import test from 'node:test'
import assert from 'node:assert/strict'
import { freshDay, hms, takeStep, totals } from './day.js'

const MIN = 60 * 1000

test('a day adds up its work and its breaks', () => {
  let d = takeStep(freshDay('2030-01-01'), 'start', 0)
  d = takeStep(d, 'startBreak', 60 * MIN)
  d = takeStep(d, 'endBreak', 75 * MIN)
  assert.deepEqual(totals(d, 90 * MIN), { work: 75 * 60, brk: 15 * 60 })
  d = takeStep(d, 'end', 120 * MIN)
  assert.equal(d.status, 3)
  assert.equal(d.breaks, 1)
  assert.deepEqual(totals(d, 500 * MIN), { work: 105 * 60, brk: 15 * 60 })
})

test('ending during a break counts the break', () => {
  let d = takeStep(freshDay('2030-01-01'), 'start', 0)
  d = takeStep(takeStep(d, 'startBreak', 10 * MIN), 'end', 30 * MIN)
  assert.deepEqual(totals(d, 99 * MIN), { work: 600, brk: 1200 })
})

test('a reopened day does not count the time it was ended', () => {
  let d = takeStep(takeStep(freshDay('2030-01-01'), 'start', 0), 'end', 10 * MIN)
  d = takeStep(d, 'reopen', 60 * MIN)
  assert.equal(d.dayEnd, 0)
  assert.deepEqual(totals(d, 61 * MIN), { work: 660, brk: 0 })
})

test('a step that does not fit the day changes nothing', () => {
  const working = takeStep(freshDay('2030-01-01'), 'start', 5)
  assert.equal(takeStep(working, 'start', 99), working)
  assert.equal(takeStep(working, 'reopen', 99), working)
  assert.equal(takeStep(freshDay('2030-01-01'), 'end', 99).status, 0)
})

test('hours, minutes and seconds', () => {
  assert.equal(hms(3723.9), '01:02:03')
  assert.equal(hms(-5), '00:00:00')
})
