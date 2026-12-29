import { useEffect, useRef, useState } from 'react'
import EmptyState from '../../components/EmptyState.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import Loading from '../../components/Loading.jsx'
import Panel from '../../components/Panel.jsx'
import { gameApi } from '../../api.js'
import { DIFFICULTIES, RACE_MAX_HITS, NO_SCORE, createBoard, revealCell, toggleFlag, score } from '../../lib/minesweeper.js'
import { GameSide } from './GameSide.jsx'
import { Players, You } from './Lobby.jsx'
import { capital, fmtTime, MINE_LEVELS, MineField, useNow } from './MineField.jsx'
import { PlayerRow } from './PlayerRow.jsx'

const ordinal = (n) => `${n}${['th', 'st', 'nd', 'rd'][(n % 100 >> 3) ^ 1 && n % 10 < 4 ? n % 10 : 0]}`
// Hits as filled/empty dots, one per hit the player may take.
const hitPips = (hits) => Array.from({ length: RACE_MAX_HITS }, (_, i) => (i < hits ? '●' : '○')).join(' ')

// The race in progress or finished: the board, and every player's progress, best first. Every player gets the same board
// from the race seed, so only progress goes over the network.
export function RaceView({ race, selfId, onLeave }) {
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

  const over = race.ended || board.status !== 'playing'

  return (
    <div className="gm-game">
      <MineField board={board} cfg={cfg} onReveal={reveal} onFlag={flag} />
      <GameSide headline={headline} controls={{
        over,
        quit: { label: 'Leave the race', confirm: 'Leave the race', run: onLeave },
        leave: over ? { label: 'Back to players', run: onLeave } : null,
      }}>
        <dl className="facts">
          <div><dt>Time</dt><dd>{fmtTime(elapsed)}</dd></div>
          <div title="One more hit than the dots puts you out"><dt>Hits</dt><dd>{hitPips(board.hits)}</dd></div>
          <div title="Your time if you go on like this. Players are ranked by it, lower is better."><dt>Projected</dt><dd>{board.safeRevealed ? fmtTime(score(board, elapsed)) : '–'}</dd></div>
          <div><dt>Difficulty</dt><dd>{capital(race.difficulty)}</dd></div>
        </dl>
        <ol className="gm-standings">
          {ranked.map((p, i) => <Standing key={p.id} player={p} place={i + 1} isSelf={p.id === selfId} leaderScore={scoreOf(ranked[0])} />)}
        </ol>
      </GameSide>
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

// The hub writes a player's id with dashes, the races without.
const raceId = (peer) => peer.id.replaceAll('-', '')

// Before a race: the open ones, the players nearby, and yourself, as in every game. Inviting a player opens a race for
// both; more can be invited until it starts.
export function RaceLobby({ races, error, server, act, onRetry }) {
  const [level, setLevel] = useState('easy')
  const now = useNow(1000)
  if (!races || !server.state) return error ? <ErrorText message={error} onRetry={onRetry} /> : <Loading label="races" />

  const secs = (iso) => Math.max(0, Math.ceil((Date.parse(iso) - now) / 1000))
  const { hosting, joinedLobbyId, open } = races
  const joined = (peer) => !!hosting?.players.some((x) => x.id === raceId(peer))
  const invited = (peer) => !!hosting?.invited.includes(raceId(peer))
  const invite = async (peer) => {
    if (hosting || await act(() => gameApi.createRace(level))) await act(() => gameApi.notifyPeer(raceId(peer)))
  }

  return (
    <div className="board">
      {hosting ? (
        <Panel title={`Your ${hosting.difficulty} race`} actions={<>
          <button type="button" className="btn btn-ghost btn-sm" onClick={() => act(gameApi.cancelRace)}>Cancel</button>
          <button type="button" className="btn btn-primary btn-sm" onClick={() => act(gameApi.startRace)}>Start now</button>
        </>}>
          <dl className="facts">
            <div><dt>Starts in</dt><dd>{secs(hosting.joinUntilUtc)} s</dd></div>
            <div><dt>Joined</dt><dd>{hosting.players.map((p) => p.name).join(', ') || 'Nobody yet'}</dd></div>
          </dl>
        </Panel>
      ) : (
        <Panel title={<>Races{open.length > 0 && <span className="panel-count">{open.length}</span>}</>}
          info="Races you are invited to. Everyone gets the same board. The fastest wins; every mine adds ten seconds.">
          {open.length === 0 && !joinedLobbyId && <EmptyState title="No races">Invite a player to start one.</EmptyState>}
          {joinedLobbyId && !open.some((r) => r.id === joinedLobbyId) && <div className="text-secondary">Joined. Waiting for the host to start.</div>}
          <div className="panel-list">
            {open.map((r) => (
              <PlayerRow key={r.id} online name={r.hostName} detail={`${capital(r.difficulty)} · ${r.id === joinedLobbyId ? 'starts' : 'closes'} in ${secs(r.joinUntilUtc)} s`}>
                {r.id === joinedLobbyId
                  ? <span className="status-line green" role="status">Joined</span>
                  : <button type="button" className="btn btn-primary btn-sm" disabled={!!joinedLobbyId} onClick={() => act(() => gameApi.joinRace(r.id))}>Join</button>}
              </PlayerRow>
            ))}
          </div>
        </Panel>
      )}
      <Players state={server.state}
        choice={!hosting && { label: 'Difficulty', options: MINE_LEVELS, value: level, onChange: setLevel }}
        detail={(peer) => (joined(peer) ? 'Joined' : invited(peer) ? 'Invited' : undefined)}
        action={(peer) => (
          <button type="button" className="btn btn-secondary btn-sm" disabled={!!joinedLobbyId || invited(peer) || joined(peer)} onClick={() => void invite(peer)}>Invite</button>
        )} />
      <You state={server.state} call={server.call} />
    </div>
  )
}
