import test from 'node:test'
import assert from 'node:assert/strict'
import { clockParts, readClock } from './clockText.js'

const now = new Date('2026-12-27T15:04:09Z')
const utc = (date, time, zone = 'UTC') => clockParts(now, { date, time, zone })

test('every date and time choice reads as expected', () => {
  assert.equal(utc('weekday', 'h24').text, 'Sun 27 Dec  15:04  UTC')
  assert.equal(utc('short', 'none').text, '27 Dec  UTC')
  assert.equal(utc('full', 'h24s').text, '27 Dec 2026  15:04:09  UTC')
  assert.equal(utc('iso', 'h12').text, '2026-12-27  3:04 pm  UTC')
})

test('another region has its own date and is named', () => {
  assert.equal(utc('short', 'h24', 'Asia/Tokyo').text, '28 Dec  00:04  Tokyo')
  assert.equal(utc('none', 'h24', 'America/New_York').text, '10:04  New York')
})

test('the vertical dock stacks two short lines', () => {
  assert.equal(utc('weekday', 'h24s').stacked, '15\n04')
  assert.equal(utc('weekday', 'h12').stacked, '3\n04')
  assert.equal(utc('full', 'none').stacked, '27\nDec')
})

test('a missing, broken or empty choice still shows something', () => {
  const standard = { date: 'weekday', time: 'h24', zone: '' }
  assert.deepEqual(readClock(null), standard)
  assert.deepEqual(readClock({ date: 'toString', time: 7, zone: 'Nowhere/Land' }), standard)
  assert.deepEqual(readClock({ date: 'none', time: 'none' }), { date: 'none', time: 'h24', zone: '' })
  assert.deepEqual(readClock({ date: 'iso', time: 'none', zone: 'Asia/Tokyo' }), { date: 'iso', time: 'none', zone: 'Asia/Tokyo' })
})
