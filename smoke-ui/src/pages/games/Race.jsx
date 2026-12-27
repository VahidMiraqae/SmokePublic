import { useEffect, useRef, useState } from 'react'
import EmptyState from '../../components/EmptyState.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import Field from '../../components/Field.jsx'
import Loading from '../../components/Loading.jsx'
import Segmented from '../../components/Segmented.jsx'
import { gameApi, messagingApi } from '../../api.js'
import { usePollWhenVisible } from '../../lib/usePolling.js'
import { DIFFICULTIES, RACE_MAX_HITS, NO_SCORE, createBoard, revealCell, toggleFlag, score } from '../../lib/minesweeper.js'
import { fmtTime, MineField, useNow } from './MineField.jsx'
import { PlayerRow } from './PlayerRow.jsx'

const capital = (text) => text[0].toUpperCase() + text.slice(1)
export const MINE_LEVELS = Object.keys(DIFFICULTIES).map((value) => ({ value, label: capital(value) }))

const ordinal = (n) => `${n}${['th', 'st', 'nd', 'rd'][(n % 100 >> 3) ^ 1 && n % 10 < 4 ? n % 10 : 0]}`
// Hits as filled/empty dots, one per hit the player may take.
const hitPips = (hits) => Array.from({ length: RACE_MAX_HITS }, (_, i) => (i < hits ? '●' : '○')).join(' ')

// The race board. Every player gets the same board from the race seed, so only progress goes over the network.
function RaceBoard({ race }) {
  const cfg = DIFFICULTIES[race.difficulty]
  // The hit after RACE_MAX_HITS puts the player out.
  const [board, setBoard] = useState(() => createBoard(cfg, race.seed, -1, { maxHits: RACE_MAX_HITS + 1 }))
  const [startedAt] = useState(() => Date.now())
  const [finishedAt, setFinishedAt] = useState(0)
  const finishRef = useRef(0)
  const lastSent = useRef(0)
  const timer = useRef(null)
  const boardRef = useRef(board)
  boardRef.current = board
  const running = board.status === 'playing' && !race.ended
  const now = useNow(250, running)

  const stopClock = () => {
    if (finishRef.current) return
    finishRef.current = Date.now()
    setFinishedAt(finishRef.current)
  }

  // The race ended while this player was still going: freeze the clock where it stopped.
  useEffect(() => { if (race.ended) stopClock() }, [race.ended])

  const report = () => {
    const b = boardRef.current
    const elapsedMs = (finishRef.current || Date.now()) - startedAt
    lastSent.current = Date.now()
    gameApi.reportProgress({
      revealed: b.safeRevealed,
      safe: b.safeTotal,
      hits: b.hits,
      finished: b.status === 'won',
      failed: b.status === 'lost',
      elapsedMs,
      score: score(b, elapsedMs),
    }).catch(() => {})
  }

  // Progress goes out at most about once a second; the final result (finished or out) goes out at once.
  useEffect(() => {
    const wait = board.status !== 'playing' ? 0 : Math.max(0, lastSent.current + 1000 - Date.now())
    clearTimeout(timer.current)
    timer.current = setTimeout(report, wait)
  }, [board.safeRevealed, board.hits, board.status])

  // The score grows with time, so the others see it move: re-send the state every second while playing.
  useEffect(() => {
    if (!running) return
    const id = setInterval(report, 1000)
    return () => clearInterval(id)
  }, [running])

  useEffect(() => () => clearTimeout(timer.current), [])

  const reveal = (cell) => {
    if (!running || revealCell(board, cell) === 'noop') return
    if (board.status !== 'playing') stopClock()
    setBoard({ ...board })
  }
  const flag = (cell) => {
    if (running && toggleFlag(board, cell)) setBoard({ ...board })
  }

  const elapsed = Math.max(0, (finishedAt || now) - startedAt)
  return (
    <div className="gm-field">
      <div className="gm-race-clock">
        <strong>{fmtTime(elapsed)}</strong>
        <span title="Mine hits (a hit past the limit puts you out)">Hits {hitPips(board.hits)}</span>
        <span title="Projected finish time">Projected {board.safeRevealed ? fmtTime(score(board, elapsed)) : '–'}</span>
      </div>
      <MineField board={board} cfg={cfg} onReveal={reveal} onFlag={flag} />
    </div>
  )
}

// One player's place, progress and score.
function Standing({ player, place, isSelf, leaderScore }) {
  const p = player.progress
  const out = !!p?.failed
  const done = !!p?.finished
  const percent = p?.safe ? Math.round((p.revealed / p.safe) * 100) : 0
  const hasScore = !!p && p.score < NO_SCORE
  const state = done ? 'Finished' : out ? 'Hit too many mines' : !hasScore ? 'Not started'
    : place === 1 || leaderScore >= NO_SCORE ? 'Leading' : `+${fmtTime(p.score - leaderScore)}`
  return (
    <li className={`gm-standing${isSelf ? ' gm-self' : ''}${out ? ' gm-out' : ''}`}>
      <span className="gm-place">{out ? '–' : place}</span>
      <strong>{player.name}{isSelf ? ' (you)' : ''}</strong>
      <strong>{out ? 'Out' : hasScore ? fmtTime(p.score) : '–'}</strong>
      <div className="gm-progress"><div className={done ? 'gm-done' : ''} style={{ width: `${percent}%` }} /></div>
      <div className="gm-standing-foot"><span>{percent}% · {hitPips(p?.hits ?? 0)}</span><span>{state}</span></div>
    </li>
  )
}

// The race in progress or finished: the shared board, then every player's progress, best first.
function RaceView({ race, selfId, onLeave }) {
  // Lower score is better, so the players ahead are listed first. Players who are out go last.
  const scoreOf = (p) => p.progress?.score ?? NO_SCORE
  const ranked = [...race.players].sort((a, b) => {
    if (!!a.progress?.failed !== !!b.progress?.failed) return a.progress?.failed ? 1 : -1
    return scoreOf(a) - scoreOf(b)
  })

  const winner = ranked.find((p) => p.progress?.finished)
  const selfRank = ranked.findIndex((p) => p.id === selfId) + 1
  const selfOut = !!ranked[selfRank - 1]?.progress?.failed
  const headline = race.ended
    ? (winner ? (winner.id === selfId ? 'You win' : `${winner.name} wins`) : 'Nobody finished')
    : selfOut ? 'You are out' : selfRank ? `${ordinal(selfRank)} of ${ranked.length}` : 'Spectating'

  return (
    <div className="gm-game">
      <RaceBoard key={race.lobbyId} race={race} />
      <aside className="gm-side">
        <div>
          <h2 role="status" className="gm-headline">{headline}</h2>
          <p className="gm-hint">{capital(race.difficulty)} race by {race.hostName}. Ranked by projected finish time, lower is better.</p>
        </div>
        <ol className="gm-standings">
          {ranked.map((p, i) => <Standing key={p.id} player={p} place={i + 1} isSelf={p.id === selfId} leaderScore={scoreOf(ranked[0])} />)}
        </ol>
        <div className="gm-actions">
          <button type="button" className="btn btn-secondary" onClick={onLeave}>Leave race</button>
        </div>
      </aside>
    </div>
  )
}

// Race lobby: create a race, join one that peers opened, and start it when the join window ends or the host presses Start.
export function RaceLobby() {
  const [state, setState] = useState(null)
  const [level, setLevel] = useState('easy')
  const [error, setError] = useState('')
  const [peers, setPeers] = useState([])
  const now = useNow(1000)
  const load = async () => {
    try { setState(await gameApi.state()) } catch (e) { setError(e.message) }
  }
  const loadPeers = async () => {
    try { setPeers((await messagingApi.state()).peers ?? []) } catch { /* the peer list is optional */ }
  }
  useEffect(() => { load(); loadPeers() }, [])
  usePollWhenVisible(load, 1000)
  usePollWhenVisible(loadPeers, 2000)

  const act = async (fn) => {
    setError('')
    try { setState(await fn()) } catch (e) { setError(e.message) }
  }
  if (!state) return error ? <ErrorText message={error} onRetry={() => { setError(''); load() }} /> : <Loading label="races" />

  const secs = (iso) => Math.max(0, Math.ceil((Date.parse(iso) - now) / 1000))
  const { hosting, joinedLobbyId, open, race } = state

  if (race) {
    return (
      <>
        <ErrorText message={error} className="mb-16" />
        <RaceView race={race} selfId={state.self.id} onLeave={() => act(gameApi.dismissRace)} />
      </>
    )
  }

  let body
  if (hosting) {
    body = (
      <section className="card">
        <h2 className="card-title">Your {hosting.difficulty} race</h2>
        <p className="gm-hint">Joins close in {secs(hosting.joinUntilUtc)} s.</p>
        {peers.length === 0 ? <EmptyState title="No one is online">Anyone on this network who runs Smoke appears here.</EmptyState> : (
          <div className="list">
            {peers.map((p) => {
              const joined = hosting.players.some((x) => x.id === p.id)
              const notified = hosting.invited.includes(p.id)
              return (
                <PlayerRow key={p.id} online={joined} name={p.name} detail={joined ? 'Joined' : notified ? 'Notified' : 'Online'}>
                  <button type="button" className="btn btn-secondary btn-sm" disabled={notified || joined} onClick={() => act(() => gameApi.notifyPeer(p.id))}>Notify</button>
                </PlayerRow>
              )
            })}
          </div>
        )}
        <div className="gm-row">
          <button type="button" className="btn btn-primary" onClick={() => act(gameApi.startRace)}>Start now</button>
          <button type="button" className="btn btn-secondary" onClick={() => act(gameApi.cancelRace)}>Cancel race</button>
        </div>
      </section>
    )
  } else if (joinedLobbyId) {
    body = <section className="card"><EmptyState title="Joined">Waiting for the host to start.</EmptyState></section>
  } else {
    body = (
      <>
        <section className="card">
          <h2 className="card-title">Open races</h2>
          {open.length === 0 ? <EmptyState title="No open races">A race another player opens appears here.</EmptyState> : (
            <div className="list">
              {open.map((r) => (
                <PlayerRow key={r.id} online name={r.hostName} detail={`${capital(r.difficulty)} · joins close in ${secs(r.joinUntilUtc)} s`}>
                  <button type="button" className="btn btn-primary btn-sm" onClick={() => act(() => gameApi.joinRace(r.id))}>Join</button>
                </PlayerRow>
              ))}
            </div>
          )}
        </section>
        <section className="card">
          <h2 className="card-title">Open a race yourself</h2>
          <Field label="Difficulty" hint="Everyone gets the same board. The fastest wins; every mine adds ten seconds.">
            <Segmented label="Difficulty" options={MINE_LEVELS} value={level} onChange={setLevel} />
          </Field>
          <div className="gm-row">
            <button type="button" className="btn btn-primary" onClick={() => act(() => gameApi.createRace(level))}>Create race</button>
          </div>
        </section>
      </>
    )
  }

  return <div className="gm-lobby"><ErrorText message={error} />{body}</div>
}
