import { useEffect, useState } from 'react'
import { DIFFICULTIES, createBoard, revealCell, toggleFlag, minesLeft, progress, score } from '../../lib/minesweeper.js'
import { gameApi } from '../../api.js'
import { usePollWhenVisible } from '../../lib/usePolling.js'
import GameShell from './GameShell.jsx'
import { GameSide } from './GameSide.jsx'
import { fmtTime, MINE_LEVELS, MineField, useNow } from './MineField.jsx'
import { RaceLobby, RaceView } from './Race.jsx'
import { SoloSetup } from './SoloSetup.jsx'
import { useGamesServer } from './useGamesServer.js'
import { useSounds } from './useSounds.js'

const GAME = {
  name: 'Minesweeper',
  about: 'On your own, or a race against other players. Left-click reveals a square, right-click puts a flag on it.',
  soloTitle: 'On your own', levels: MINE_LEVELS, levelLabel: 'Difficulty',
}

function SoloGame({ level, active, onFinished, onOptions }) {
  const [board, setBoard] = useState(null)
  const [startedAt, setStartedAt] = useState(0)
  const [endedAt, setEndedAt] = useState(0)
  const cfg = DIFFICULTIES[level]
  const now = useNow(250, active && board?.status === 'playing')
  const over = !!board && board.status !== 'playing'
  useEffect(() => { onFinished(over) }, [over, onFinished])

  const reset = () => {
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
    <div className="gm-game">
      <MineField board={board} cfg={cfg} onReveal={reveal} onFlag={flag} />
      <GameSide headline={headline}
        controls={{ over, rematch: over ? { label: 'Play again', run: reset } : null, leave: { label: 'Game options', run: onOptions } }}
        extra={board && !over && <button type="button" className="btn btn-secondary" onClick={reset}>New game</button>}>
        <dl className="facts">
          <div><dt>Mines left</dt><dd>{board ? minesLeft(board) : cfg.mines}</dd></div>
          <div><dt>Time</dt><dd>{fmtTime(elapsed)}</dd></div>
          <div><dt>Cleared</dt><dd>{Math.round((board ? progress(board) : 0) * 100)}%</dd></div>
          {board?.status === 'won' && <div><dt>Score</dt><dd>{fmtTime(score(board, elapsed))}</dd></div>}
        </dl>
      </GameSide>
    </div>
  )
}

export default function Minesweeper() {
  const server = useGamesServer()
  const sound = useSounds(server.state)
  const [tab, setTab] = useState('solo')

  const [solo, setSolo] = useState(null) // { id, level } of the game on your own
  const [soloOpen, setSoloOpen] = useState(false)
  const [soloOver, setSoloOver] = useState(false)

  const [races, setRaces] = useState(null)
  const [loadError, setLoadError] = useState('')
  const [message, setMessage] = useState('')
  const load = async () => {
    try { setRaces(await gameApi.state()); setLoadError('') } catch (e) { setLoadError(e.message) }
  }
  useEffect(() => { load() }, [])
  usePollWhenVisible(load, 1000)
  // Resolves true when it worked; a refusal is shown with the notices.
  const act = async (fn) => {
    setMessage('')
    try { setRaces(await fn()); return true } catch (e) { setMessage(e.message); load(); return false }
  }

  // A race opens by itself as soon as it starts, like the network games of the other sections.
  const race = races?.race ?? null
  const raceId = race?.lobbyId ?? null
  const [seen, setSeen] = useState(null)
  if (raceId !== seen) {
    setSeen(raceId)
    if (raceId) setTab('multi')
  }

  const showSolo = tab === 'solo' && soloOpen
  return (
    <GameShell game={GAME} server={server} sound={sound} tab={tab} onTab={setTab}
      message={message || server.message} onDismiss={() => { setMessage(''); server.dismiss() }}>
      {/* The boards stay mounted, so a running game keeps its state behind the other tab. */}
      {solo && (
        <div hidden={!showSolo}>
          <SoloGame key={solo.id} level={solo.level} active={showSolo} onFinished={setSoloOver} onOptions={() => setSoloOpen(false)} />
        </div>
      )}
      {tab === 'solo' && !soloOpen && (
        <SoloSetup game={GAME} unfinished={solo !== null && !soloOver} onContinue={() => setSoloOpen(true)}
          onStart={(_, level) => { setSolo({ id: Date.now(), level }); setSoloOver(false); setSoloOpen(true) }} />
      )}
      {race && <div hidden={tab !== 'multi'}><RaceView key={raceId} race={race} selfId={races.self.id} onLeave={() => act(gameApi.dismissRace)} /></div>}
      {tab === 'multi' && !race && (
        <RaceLobby races={races} error={loadError || (server.state ? '' : server.error)} server={server} act={act} onRetry={load} />
      )}
    </GameShell>
  )
}
