import test from 'node:test'
import assert from 'node:assert/strict'
import { bytes, percent, speeds, timeLeft } from './downloadMath.js'

test('sizes and percent', () => {
  assert.equal(bytes(0), '0 B')
  assert.equal(bytes(1536), '1.5 KB')
  assert.equal(bytes(20 * 1024 * 1024), '20 MB')
  assert.equal(percent({ received: 999, total: 1000 }), 99)
  assert.equal(percent({ received: 1000, total: 1000 }), 100)
  assert.equal(percent({ received: 5, total: null }), null)
})

test('speed comes from the last seconds and forgets what no longer downloads', () => {
  const samples = new Map()
  const at = (received, state = 'Downloading') => [{ id: 'a', state, received }]
  assert.deepEqual(speeds(samples, at(0), 0), {})
  assert.deepEqual(speeds(samples, at(1000), 1000), { a: 1000 })
  assert.deepEqual(speeds(samples, at(1000), 9000), {}) // nothing recent to compare with
  assert.deepEqual(speeds(samples, at(3000), 10000), { a: 2000 })
  assert.deepEqual(speeds(samples, at(10), 11000), {}) // started over
  speeds(samples, at(10, 'Paused'), 12000)
  assert.equal(samples.size, 0)
})

test('time left', () => {
  assert.equal(timeLeft({ received: 0, total: 1000 }, 100), '10 s left')
  assert.equal(timeLeft({ received: 0, total: 7300 }, 1), '2 h 2 min left')
  assert.equal(timeLeft({ received: 0, total: null }, 100), '')
  assert.equal(timeLeft({ received: 0, total: 1000 }, 0), '')
})
