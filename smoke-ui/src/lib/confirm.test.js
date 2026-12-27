import test from 'node:test'
import assert from 'node:assert/strict'
import { askConfirm, setConfirmHandler, splitQuestion } from './confirm.js'

test('the question is the title and the consequence is the body', () => {
  assert.deepEqual(splitQuestion('Delete "a"? This cannot be undone.'), { title: 'Delete "a"?', body: 'This cannot be undone.' })
})

test('a question mark inside a quoted name does not end the title', () => {
  assert.deepEqual(splitQuestion('Delete "Why?"? Gone for good.'), { title: 'Delete "Why?"?', body: 'Gone for good.' })
})

test('text without a question is all title', () => {
  assert.deepEqual(splitQuestion('Careful'), { title: 'Careful', body: '' })
})

test('nothing is confirmed while no dialog can be shown', async () => {
  setConfirmHandler(null)
  assert.equal(await askConfirm('Delete?'), false)
})
