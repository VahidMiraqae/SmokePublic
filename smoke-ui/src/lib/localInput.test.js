import test from 'node:test'
import assert from 'node:assert/strict'
import { fromLocalInput, toLocalInput } from './localInput.js'

test('a moment survives the way to the field and back', () => {
  const iso = '2026-12-31T23:59:00.000Z'
  assert.equal(fromLocalInput(toLocalInput(iso)), iso)
})

test('no moment and text that is not one leave the field empty', () => {
  assert.equal(toLocalInput(''), '')
  assert.equal(toLocalInput(undefined), '')
  assert.equal(toLocalInput('tomorrow'), '')
  assert.equal(fromLocalInput(''), '')
})
