import { test } from 'node:test'
import assert from 'node:assert/strict'
import {
  DIFFICULTIES,
  MINE_PENALTY_MS,
  NO_SCORE,
  createBoard,
  neighbors,
  revealCell,
  toggleFlag,
  minesLeft,
  progress,
  score,
} from './minesweeper.js'

const easy = DIFFICULTIES.easy
const sum = (arr) => arr.reduce((s, v) => s + v, 0)

test('same seed gives the same mine layout, another seed does not', () => {
  const a = createBoard(easy, 42)
  const b = createBoard(easy, 42)
  const c = createBoard(easy, 43)
  assert.deepEqual(a.isMine, b.isMine)
  assert.notDeepEqual(a.isMine, c.isMine)
})

test('places exactly the configured number of mines', () => {
  const b = createBoard(DIFFICULTIES.hard, 7)
  assert.equal(sum(b.isMine), 99)
  assert.equal(b.safeTotal, 16 * 30 - 99)
})

test('first click is never a mine and its neighbours are clear', () => {
  const total = easy.rows * easy.cols
  for (let seed = 1; seed <= 200; seed++) {
    const idx = seed % total
    const b = createBoard(easy, seed, idx)
    assert.equal(b.isMine[idx], 0)
    for (const nb of neighbors(easy.rows, easy.cols, idx)) assert.equal(b.isMine[nb], 0)
  }
})

test('neighbour counts match the mine layout', () => {
  const b = createBoard(easy, 5)
  for (let i = 0; i < b.isMine.length; i++) {
    const expected = neighbors(easy.rows, easy.cols, i).filter((nb) => b.isMine[nb]).length
    assert.equal(b.adj[i], expected)
  }
})

test('flood fill: every revealed zero cell has all its neighbours revealed', () => {
  const b = createBoard(easy, 11, 40)
  assert.equal(revealCell(b, 40), 'safe')
  for (let i = 0; i < b.revealed.length; i++) {
    if (!b.revealed[i]) continue
    assert.equal(b.isMine[i], 0, 'a mine must never be flood-revealed')
    if (b.adj[i] === 0) {
      for (const nb of neighbors(easy.rows, easy.cols, i)) assert.equal(b.revealed[nb], 1)
    }
  }
})

test('mine hit is counted, adds a penalty and the game goes on', () => {
  const b = createBoard(easy, 3)
  const mine = b.isMine.indexOf(1)
  assert.equal(revealCell(b, mine), 'hit')
  assert.equal(b.hits, 1)
  assert.equal(b.status, 'playing')
  assert.equal(revealCell(b, mine), 'noop', 'a revealed mine cannot be hit again')
  assert.equal(score(b, 1000), NO_SCORE, 'nothing cleared yet, so no score')
})

test('score is the time divided by the share cleared, plus the hit penalties', () => {
  const b = createBoard(easy, 3)
  revealCell(b, b.isMine.indexOf(1))
  revealCell(b, b.isMine.indexOf(0))
  assert.equal(score(b, 1000), Math.round(1000 / progress(b) + MINE_PENALTY_MS))
  assert.ok(score(b, 1000) > score(b, 500), 'more time, worse score')
})

test('race board: the player is out after maxHits mine hits', () => {
  const b = createBoard(easy, 3, -1, { maxHits: 3 })
  const mines = []
  for (let i = 0; i < b.isMine.length; i++) if (b.isMine[i]) mines.push(i)
  assert.equal(revealCell(b, mines[0]), 'hit')
  assert.equal(revealCell(b, mines[1]), 'hit')
  assert.equal(b.status, 'playing')
  assert.equal(revealCell(b, mines[2]), 'hit')
  assert.equal(b.hits, 3)
  assert.equal(b.status, 'lost')
  assert.equal(revealCell(b, b.isMine.indexOf(0)), 'noop', 'an eliminated player cannot move')
})

test('solo board: a mine hit ends the game and reveals every mine', () => {
  const b = createBoard(easy, 3, -1, { endOnMine: true })
  const mine = b.isMine.indexOf(1)
  assert.equal(revealCell(b, mine), 'hit')
  assert.equal(b.status, 'lost')
  for (let i = 0; i < b.isMine.length; i++) if (b.isMine[i]) assert.equal(b.revealed[i], 1)
  const safe = b.isMine.indexOf(0)
  assert.equal(revealCell(b, safe), 'noop', 'no moves after the game is lost')
  assert.equal(toggleFlag(b, safe), false)
})

test('flagged cell cannot be revealed and flags are counted', () => {
  const b = createBoard(easy, 9)
  const idx = b.isMine.indexOf(0)
  assert.equal(toggleFlag(b, idx), true)
  assert.equal(minesLeft(b), 10 - 1)
  assert.equal(revealCell(b, idx), 'noop')
  assert.equal(toggleFlag(b, idx), true)
  assert.equal(minesLeft(b), 10)
})

test('revealing every safe cell wins without any hit', () => {
  const b = createBoard(easy, 21)
  for (let i = 0; i < b.isMine.length; i++) {
    if (!b.isMine[i]) revealCell(b, i)
  }
  assert.equal(b.status, 'won')
  assert.equal(b.hits, 0)
  assert.equal(progress(b), 1)
  assert.equal(score(b, 5000), 5000)
  assert.equal(toggleFlag(b, 0), false, 'no moves after the game is won')
})

test('progress is the share of safe cells revealed', () => {
  const b = createBoard(easy, 2)
  assert.equal(progress(b), 0)
  const idx = b.isMine.indexOf(0)
  revealCell(b, idx)
  assert.equal(progress(b), b.safeRevealed / b.safeTotal)
  assert.ok(progress(b) > 0 && progress(b) < 1)
})
