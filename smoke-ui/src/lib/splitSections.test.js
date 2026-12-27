import test from 'node:test'
import assert from 'node:assert/strict'
import { splitSections } from './splitSections.js'

test('a section that was split stands for its parts, in place', () => {
  assert.deepEqual(splitSections(['game', 'games', 'trash']), ['game', 'chess', 'battleship', 'connectfour', 'trash'])
})

test('a part that is already listed is not repeated, and other lists are unchanged', () => {
  assert.deepEqual(splitSections(['chess', 'games']), ['chess', 'battleship', 'connectfour'])
  assert.deepEqual(splitSections(['notes', 'todos']), ['notes', 'todos'])
})
