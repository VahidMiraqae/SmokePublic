// Pure Minesweeper rules: no React, no DOM, so the same code runs in the solo
// game, in race mode and in tests. Cells are indexed as r * cols + c.
//
// A mine hit is revealed and counted in `hits`. Solo boards end on the first hit
// (status 'lost'). Race boards add a time penalty to the score and keep going.

export const DIFFICULTIES = {
  easy: { rows: 9, cols: 9, mines: 10 },
  medium: { rows: 16, cols: 16, mines: 40 },
  hard: { rows: 16, cols: 30, mines: 99 },
}

// Added to the final score for every mine hit. Lower score wins.
export const MINE_PENALTY_MS = 10000

// Small seeded PRNG (mulberry32), so every player gets the same board from one seed.
export function makeRng(seed) {
  let a = seed >>> 0
  return () => {
    a = (a + 0x6d2b79f5) >>> 0
    let t = a
    t = Math.imul(t ^ (t >>> 15), t | 1)
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61)
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
}

export function neighbors(rows, cols, index) {
  const r = Math.floor(index / cols)
  const c = index % cols
  const out = []
  for (let dr = -1; dr <= 1; dr++) {
    for (let dc = -1; dc <= 1; dc++) {
      if (dr === 0 && dc === 0) continue
      const nr = r + dr
      const nc = c + dc
      if (nr >= 0 && nr < rows && nc >= 0 && nc < cols) out.push(nr * cols + nc)
    }
  }
  return out
}

// Places mines from the seed. With safeIndex >= 0 the clicked cell and its
// neighbours never get a mine (solo first-click safety). Race boards pass -1,
// so every player gets the same layout. endOnMine ends the game on the first hit (solo).
export function createBoard({ rows, cols, mines }, seed, safeIndex = -1, { endOnMine = false } = {}) {
  const total = rows * cols
  const excluded = new Set(safeIndex >= 0 ? [safeIndex, ...neighbors(rows, cols, safeIndex)] : [])
  const candidates = []
  for (let i = 0; i < total; i++) if (!excluded.has(i)) candidates.push(i)

  const rng = makeRng(seed)
  for (let i = candidates.length - 1; i > 0; i--) {
    const j = Math.floor(rng() * (i + 1))
    const tmp = candidates[i]
    candidates[i] = candidates[j]
    candidates[j] = tmp
  }

  const mineTotal = Math.min(mines, candidates.length)
  const isMine = new Uint8Array(total)
  for (let k = 0; k < mineTotal; k++) isMine[candidates[k]] = 1

  const adj = new Uint8Array(total)
  for (let i = 0; i < total; i++) {
    let n = 0
    for (const nb of neighbors(rows, cols, i)) n += isMine[nb]
    adj[i] = n
  }

  return {
    rows,
    cols,
    isMine,
    adj,
    revealed: new Uint8Array(total),
    flagged: new Uint8Array(total),
    mineTotal,
    safeTotal: total - mineTotal,
    safeRevealed: 0,
    hits: 0,
    endOnMine,
    status: 'playing', // 'playing' | 'won' | 'lost'
  }
}

// Reveals a cell and flood-fills through zero-count cells.
// Returns 'hit' (a mine), 'safe' (something new was revealed) or 'noop'.
// On a solo board (endOnMine) a hit ends the game and shows every mine.
export function revealCell(board, index) {
  if (board.status !== 'playing' || board.revealed[index] || board.flagged[index]) return 'noop'

  if (board.isMine[index]) {
    board.revealed[index] = 1
    board.hits++
    if (board.endOnMine) {
      for (let i = 0; i < board.isMine.length; i++) if (board.isMine[i]) board.revealed[i] = 1
      board.status = 'lost'
    }
    return 'hit'
  }

  const stack = [index]
  while (stack.length) {
    const i = stack.pop()
    if (board.revealed[i] || board.flagged[i] || board.isMine[i]) continue
    board.revealed[i] = 1
    board.safeRevealed++
    if (board.adj[i] === 0) {
      for (const nb of neighbors(board.rows, board.cols, i)) {
        if (!board.revealed[nb]) stack.push(nb)
      }
    }
  }

  if (board.safeRevealed === board.safeTotal) board.status = 'won'
  return 'safe'
}

// Returns false when the cell cannot be flagged (already revealed or game over).
export function toggleFlag(board, index) {
  if (board.status !== 'playing' || board.revealed[index]) return false
  board.flagged[index] ^= 1
  return true
}

export function minesLeft(board) {
  let flags = 0
  for (let i = 0; i < board.flagged.length; i++) flags += board.flagged[i]
  return board.mineTotal - flags
}

// Share of safe cells revealed, 0..1. This is the race progress value.
export function progress(board) {
  return board.safeTotal ? board.safeRevealed / board.safeTotal : 0
}

// Lower is better: elapsed time plus a fixed penalty per mine hit.
export function score(board, elapsedMs) {
  return elapsedMs + board.hits * MINE_PENALTY_MS
}
