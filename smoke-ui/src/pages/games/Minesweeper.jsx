import { useState } from 'react'
import PageShell from '../../components/PageShell.jsx'
import Segmented from '../../components/Segmented.jsx'
import { DIFFICULTIES, createBoard, revealCell, toggleFlag, minesLeft, progress, score } from '../../lib/minesweeper.js'
import { GAMES_WIDTH, TABS } from './layout.js'
import { fmtTime, MineField, useNow } from './MineField.jsx'
import { MINE_LEVELS, RaceLobby } from './Race.jsx'
import './games.css'

function SinglePlayer() {
  const [level, setLevel] = useState('easy')
  const [board, setBoard] = useState(null)
  const [startedAt, setStartedAt] = useState(0)
  const [endedAt, setEndedAt] = useState(0)
  const cfg = DIFFICULTIES[level]
  const now = useNow(250, board?.status === 'playing')

  const reset = (nextLevel = level) => {
    setLevel(nextLevel)
    setBoard(null)
    setStartedAt(0)
    setEndedAt(0)
  }

  const reveal = (cell) => {
    if (board && board.status !== 'playing') return
    // The board is created on the first reveal so that click is never a mine.
    const b = board ?? createBoard(cfg, Math.floor(Math.random() * 2 ** 32), cell, { endOnMine: true })
    if (!board) setStartedAt(Date.now())
    if (revealCell(b, cell) === 'noop') return
    if (b.status !== 'playing') setEndedAt(Date.now())
    setBoard({ ...b })
  }

  const flag = (cell) => {
    if (board?.status === 'playing' && toggleFlag(board, cell)) setBoard({ ...board })
  }

  const elapsed = startedAt ? Math.max(0, (endedAt || now) - startedAt) : 0
  const headline = !board ? 'Click a square to start'
    : board.status === 'won' ? `Cleared in ${fmtTime(elapsed)}`
      : board.status === 'lost' ? `You hit a mine after ${fmtTime(elapsed)}` : 'Clear every square without a mine'

  return (
    <>
      <div className="toolbar gm-center">
        <Segmented label="Difficulty" options={MINE_LEVELS} value={level} onChange={reset} />
      </div>
      <div className="gm-game">
        <div className="gm-field"><MineField board={board} cfg={cfg} onReveal={reveal} onFlag={flag} /></div>
        <aside className="gm-side gm-side-narrow">
          <h2 role="status" className="gm-headline">{headline}</h2>
          <dl className="gm-facts">
            <dt>Mines left</dt><dd>{board ? minesLeft(board) : cfg.mines}</dd>
            <dt>Time</dt><dd>{fmtTime(elapsed)}</dd>
            <dt>Cleared</dt><dd>{Math.round((board ? progress(board) : 0) * 100)}%</dd>
            {board?.status === 'won' && <><dt>Score</dt><dd>{fmtTime(score(board, elapsed))}</dd></>}
          </dl>
          <p className="gm-hint">Left-click reveals, right-click flags.</p>
          <div className="gm-actions">
            <button type="button" className={`btn ${board && board.status !== 'playing' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => reset()}>New game</button>
          </div>
        </aside>
      </div>
    </>
  )
}

export default function Minesweeper() {
  const [tab, setTab] = useState('solo')
  return (
    <PageShell
      title="Minesweeper"
      subtitle="On your own, or a race against other players."
      width={GAMES_WIDTH}
      sections={TABS}
      activeSection={tab}
      onSectionChange={setTab}
    >
      {/* Both stay mounted so a running solo game or race board keeps its state when switching tabs. */}
      <div className="gm-page" hidden={tab !== 'solo'}><SinglePlayer /></div>
      <div className="gm-page" hidden={tab !== 'multi'}><RaceLobby /></div>
    </PageShell>
  )
}
