import { useEffect, useRef, useState } from 'react'
import PageShell from '../components/PageShell.jsx'
import ResizablePage from '../components/ResizablePage.jsx'
import { gameApi, messagingApi } from '../api.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { DIFFICULTIES, RACE_MAX_HITS, NO_SCORE, createBoard, revealCell, toggleFlag, minesLeft, progress, score } from '../lib/minesweeper.js'

// Cell size in px, so the board fills the page more on small boards.
const cellSize = (cfg) => (cfg.cols <= 9 ? 40 : cfg.cols <= 16 ? 32 : 26)
const NUMBER_COLORS = ['', '#2563eb', '#16a34a', '#dc2626', '#7c3aed', '#b45309', '#0d9488', '#111827', '#6b7280']

function fmtTime(ms) {
  const t = Math.floor(ms / 1000)
  return `${Math.floor(t / 60)}:${String(t % 60).padStart(2, '0')}`
}

function drawBoard(canvas, board, cfg) {
  const { rows, cols } = cfg
  const CELL = cellSize(cfg)
  const dpr = window.devicePixelRatio || 1
  canvas.width = cols * CELL * dpr
  canvas.height = rows * CELL * dpr
  canvas.style.width = `${cols * CELL}px`
  canvas.style.height = `${rows * CELL}px`
  const ctx = canvas.getContext('2d')
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0)

  const style = getComputedStyle(canvas)
  const surface = style.getPropertyValue('--surface').trim() || '#ffffff'
  const border = style.getPropertyValue('--border').trim() || '#cccccc'
  const ink = style.color || '#111111'

  ctx.font = `600 ${Math.round(CELL * 0.6)}px system-ui, sans-serif`
  ctx.textAlign = 'center'
  ctx.textBaseline = 'middle'

  for (let i = 0; i < rows * cols; i++) {
    const x = (i % cols) * CELL
    const y = Math.floor(i / cols) * CELL
    const revealed = board ? board.revealed[i] : 0
    const flagged = board ? board.flagged[i] : 0
    const isMine = board ? board.isMine[i] : 0

    if (revealed && isMine) {
      ctx.fillStyle = '#dc2626'
      ctx.fillRect(x, y, CELL, CELL)
      ctx.fillStyle = '#ffffff'
      ctx.beginPath()
      ctx.arc(x + CELL / 2, y + CELL / 2, CELL * 0.22, 0, Math.PI * 2)
      ctx.fill()
    } else if (revealed) {
      ctx.fillStyle = 'rgba(127, 127, 127, 0.15)'
      ctx.fillRect(x, y, CELL, CELL)
      const n = board.adj[i]
      if (n > 0) {
        ctx.fillStyle = NUMBER_COLORS[n]
        ctx.fillText(String(n), x + CELL / 2, y + CELL / 2 + 1)
      }
    } else {
      ctx.fillStyle = surface
      ctx.fillRect(x, y, CELL, CELL)
      if (flagged) {
        ctx.fillStyle = '#dc2626'
        ctx.beginPath()
        ctx.moveTo(x + CELL * 0.3, y + CELL * 0.2)
        ctx.lineTo(x + CELL * 0.75, y + CELL * 0.35)
        ctx.lineTo(x + CELL * 0.3, y + CELL * 0.5)
        ctx.fill()
        ctx.fillStyle = ink
        ctx.fillRect(x + CELL * 0.28, y + CELL * 0.2, 2, CELL * 0.6)
      }
    }

    ctx.strokeStyle = border
    ctx.strokeRect(x + 0.5, y + 0.5, CELL - 1, CELL - 1)
  }
}

const panel = { border: '1px solid var(--border)', borderRadius: 8, padding: 14, background: 'var(--surface)' }

const ordinal = (n) => `${n}${['th', 'st', 'nd', 'rd'][(n % 100 >> 3) ^ 1 && n % 10 < 4 ? n % 10 : 0]}`
// Hits as filled/empty dots, one per hit the player may take.
const hitPips = (hits) => Array.from({ length: RACE_MAX_HITS }, (_, i) => (i < hits ? '●' : '○')).join(' ')

function useNowTick(ms) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => { const id = setInterval(() => setNow(Date.now()), ms); return () => clearInterval(id) }, [ms])
  return now
}

// The race board. Every player gets the same board from the race seed, so only progress goes over the network.
function RaceBoard({ race }) {
  const cfg = DIFFICULTIES[race.difficulty]
  // The hit after RACE_MAX_HITS puts the player out.
  const [board, setBoard] = useState(() => createBoard(cfg, race.seed, -1, { maxHits: RACE_MAX_HITS + 1 }))
  const [startedAt] = useState(() => Date.now())
  const [now, setNow] = useState(() => Date.now())
  const [finishedAt, setFinishedAt] = useState(0)
  const canvasRef = useRef(null)
  const finishRef = useRef(0)
  const lastSent = useRef(0)
  const timer = useRef(null)
  const boardRef = useRef(board)
  boardRef.current = board

  useEffect(() => {
    if (board.status !== 'playing' || race.ended) return
    const id = setInterval(() => setNow(Date.now()), 250)
    return () => clearInterval(id)
  }, [board.status, race.ended])

  // Another player finished first: freeze this player's clock where the race stopped.
  useEffect(() => {
    if (race.ended && !finishRef.current) {
      finishRef.current = Date.now()
      setFinishedAt(finishRef.current)
    }
  }, [race.ended])

  useEffect(() => {
    if (canvasRef.current) drawBoard(canvasRef.current, board, cfg)
  }, [board, cfg])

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
    if (board.status !== 'playing' || race.ended) return
    const id = setInterval(report, 1000)
    return () => clearInterval(id)
  }, [board.status, race.ended])

  useEffect(() => () => clearTimeout(timer.current), [])

  const onMouseDown = (e) => {
    if (board.status !== 'playing' || race.ended) return
    const CELL = cellSize(cfg)
    const rect = canvasRef.current.getBoundingClientRect()
    const c = Math.floor((e.clientX - rect.left) / CELL)
    const r = Math.floor((e.clientY - rect.top) / CELL)
    if (r < 0 || c < 0 || r >= cfg.rows || c >= cfg.cols) return
    const idx = r * cfg.cols + c
    if (e.button === 2) {
      if (toggleFlag(board, idx)) setBoard({ ...board })
      return
    }
    if (e.button !== 0 || revealCell(board, idx) === 'noop') return
    if (board.status !== 'playing') {
      finishRef.current = Date.now()
      setFinishedAt(finishRef.current)
    }
    setBoard({ ...board })
  }

  const elapsed = (finishedAt || now) - startedAt
  return (
    <div>
      <div className="flex gap-12 items-center" style={{ marginBottom: 8, fontVariantNumeric: 'tabular-nums', flexWrap: 'wrap' }}>
        <span style={{ fontSize: 20, fontWeight: 700 }}>{fmtTime(elapsed)}</span>
        <span title="Mine hits (a hit past the limit puts you out)">Hits {hitPips(board.hits)}</span>
        <span title="Projected finish time">Projected {board.safeRevealed ? fmtTime(score(board, elapsed)) : '–'}</span>
      </div>
      <canvas
        ref={canvasRef}
        onMouseDown={onMouseDown}
        onContextMenu={(e) => e.preventDefault()}
        style={{ display: 'block', borderRadius: 6, cursor: 'pointer' }}
      />
    </div>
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
  const leaderScore = scoreOf(ranked[0])

  return (
    <div style={{ display: 'flex', flexWrap: 'wrap', gap: 16, alignItems: 'flex-start' }}>
      <div style={{ flex: '0 1 auto', minWidth: 0 }}>
        <RaceBoard key={race.lobbyId} race={race} />
      </div>
      <div style={{ flex: '1 1 280px', minWidth: 260, display: 'grid', gap: 12, alignContent: 'start' }}>
        <div style={{ ...panel, padding: 0, overflow: 'hidden' }}>
          <div style={{ padding: '12px 14px', borderBottom: '1px solid var(--border)' }}>
            <div style={{ fontSize: 12, opacity: 0.6, textTransform: 'capitalize' }}>{race.difficulty} · host {race.hostName}</div>
            <div style={{ fontSize: 18, fontWeight: 700, marginTop: 2 }}>
              {race.ended
                ? (winner ? `${winner.id === selfId ? 'You win' : `${winner.name} wins`}` : 'Nobody finished')
                : selfOut ? 'You are out'
                : selfRank ? `${ordinal(selfRank)} of ${ranked.length}` : 'Spectating'}
            </div>
            <div style={{ fontSize: 12, opacity: 0.6 }}>Ranked by projected finish time, lower is better</div>
          </div>
          <div>
            {ranked.map((p, i) => {
              const pr = p.progress
              const isSelf = p.id === selfId
              const out = !!pr?.failed
              const done = !!pr?.finished
              const pct = pr && pr.safe ? Math.round((pr.revealed / pr.safe) * 100) : 0
              const hasScore = !!pr && pr.score < NO_SCORE
              const gap = hasScore && leaderScore < NO_SCORE && i > 0 && !out ? pr.score - leaderScore : 0
              const barColor = out ? '#9ca3af' : done ? '#16a34a' : 'var(--accent, #2563eb)'
              return (
                <div key={p.id} style={{ padding: '10px 14px', borderTop: i ? '1px solid var(--border)' : 'none', background: isSelf ? 'rgba(127,127,127,0.12)' : 'transparent', opacity: out ? 0.55 : 1, fontVariantNumeric: 'tabular-nums' }}>
                  <div className="flex gap-8 items-center" style={{ justifyContent: 'space-between' }}>
                    <span className="flex gap-8 items-center" style={{ minWidth: 0 }}>
                      <span style={{ width: 22, textAlign: 'center', fontWeight: 700, opacity: out ? 0.5 : 1 }}>{out ? '–' : i + 1}</span>
                      <span style={{ fontWeight: isSelf ? 700 : 500, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{p.name}{isSelf ? ' (you)' : ''}</span>
                    </span>
                    <span style={{ fontWeight: 700, fontSize: 16 }}>{out ? 'Out' : hasScore ? fmtTime(pr.score) : '–'}</span>
                  </div>
                  <div style={{ height: 6, borderRadius: 3, background: 'rgba(127,127,127,0.2)', margin: '8px 0 6px 30px', overflow: 'hidden' }}>
                    <div style={{ width: `${pct}%`, height: '100%', background: barColor, transition: 'width 0.4s' }} />
                  </div>
                  <div className="flex gap-8 items-center" style={{ justifyContent: 'space-between', marginLeft: 30, fontSize: 12, opacity: 0.75 }}>
                    <span>{pct}% · {hitPips(pr?.hits ?? 0)}</span>
                    <span>{done ? 'Finished' : out ? 'Hit too many mines' : !hasScore ? 'Not started' : i === 0 ? 'Leading' : `+${fmtTime(gap)}`}</span>
                  </div>
                </div>
              )
            })}
          </div>
        </div>
        <button className="btn btn-secondary" onClick={onLeave} style={{ justifySelf: 'start' }}>Leave race</button>
      </div>
    </div>
  )
}

// Race lobby: create a race, join one that peers opened, and start it when the join window ends or the host presses Start.
function RaceLobby() {
  const [state, setState] = useState(null)
  const [level, setLevel] = useState('easy')
  const [error, setError] = useState('')
  const [peers, setPeers] = useState([])
  const now = useNowTick(1000)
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
  if (!state) return null

  const secs = (iso) => Math.max(0, Math.ceil((Date.parse(iso) - now) / 1000))
  const { hosting, joinedLobbyId, open, race } = state

  let body
  if (race) {
    body = <RaceView race={race} selfId={state.self.id} onLeave={() => act(gameApi.dismissRace)} />
  } else if (hosting) {
    body = (
      <>
        <div>Your {hosting.difficulty} race. Joins close in {secs(hosting.joinUntilUtc)} s.</div>
        <div style={{ marginTop: 10, display: 'grid', gap: 6 }}>
          <div className="subtitle">Online peers:</div>
          {peers.length === 0 && <div className="subtitle">No one is online.</div>}
          {peers.map((p) => {
            const joined = hosting.players.some((x) => x.id === p.id)
            const notified = hosting.invited.includes(p.id)
            return (
              <div key={p.id} className="flex gap-8 items-center" style={{ justifyContent: 'space-between' }}>
                <span>{p.name}</span>
                <span className="flex gap-8 items-center">
                  <span className="subtitle">{joined ? 'Joined' : notified ? 'Notified' : ''}</span>
                  <button className="btn btn-secondary btn-sm" disabled={notified || joined} onClick={() => act(() => gameApi.notifyPeer(p.id))}>Notify</button>
                </span>
              </div>
            )
          })}
        </div>
        <div className="flex gap-8 items-center" style={{ marginTop: 10 }}>
          <button className="btn btn-primary" onClick={() => act(gameApi.startRace)}>
            Start now
          </button>
          <button className="btn btn-secondary" onClick={() => act(gameApi.cancelRace)}>Cancel race</button>
        </div>
      </>
    )
  } else if (joinedLobbyId) {
    body = <div>Joined. Waiting for the host to start.</div>
  } else {
    body = (
      <>
        <div className="flex gap-8 items-center" style={{ flexWrap: 'wrap' }}>
          <div className="segmented">
            {Object.keys(DIFFICULTIES).map((k) => (
              <button key={k} className={`segmented-item${level === k ? ' active' : ''}`} onClick={() => setLevel(k)} style={{ textTransform: 'capitalize' }}>{k}</button>
            ))}
          </div>
          <button className="btn btn-primary" onClick={() => act(() => gameApi.createRace(level))}>Create race</button>
        </div>
        <div style={{ marginTop: 12, display: 'grid', gap: 8 }}>
          {open.length === 0 && <div className="subtitle">No open races from peers.</div>}
          {open.map((r) => (
            <div key={r.id} className="flex gap-8 items-center" style={{ justifyContent: 'space-between' }}>
              <span>{r.hostName} · {r.difficulty} · joins close in {secs(r.joinUntilUtc)} s</span>
              <button className="btn btn-secondary btn-sm" onClick={() => act(() => gameApi.joinRace(r.id))}>Join</button>
            </div>
          ))}
        </div>
      </>
    )
  }

  return (
    <div style={{ ...panel, marginTop: 16 }}>
      <div style={{ fontWeight: 600, marginBottom: 8 }}>Race</div>
      {body}
      {error && <div style={{ marginTop: 8, color: 'var(--danger, #dc2626)' }}>{error}</div>}
    </div>
  )
}

function SinglePlayer() {
  const [level, setLevel] = useState('easy')
  const [board, setBoard] = useState(null)
  const [startedAt, setStartedAt] = useState(0)
  const [endedAt, setEndedAt] = useState(0)
  const [now, setNow] = useState(() => Date.now())
  const canvasRef = useRef(null)
  const cfg = DIFFICULTIES[level]
  const playing = !!board && board.status === 'playing' && !!startedAt

  useEffect(() => {
    if (!playing) return
    const id = setInterval(() => setNow(Date.now()), 250)
    return () => clearInterval(id)
  }, [playing])

  useEffect(() => {
    if (canvasRef.current) drawBoard(canvasRef.current, board, cfg)
  }, [board, cfg])

  const reset = (nextLevel = level) => {
    setLevel(nextLevel)
    setBoard(null)
    setStartedAt(0)
    setEndedAt(0)
  }

  const cellAt = (e) => {
    const CELL = cellSize(cfg)
    const rect = canvasRef.current.getBoundingClientRect()
    const c = Math.floor((e.clientX - rect.left) / CELL)
    const r = Math.floor((e.clientY - rect.top) / CELL)
    if (r < 0 || c < 0 || r >= cfg.rows || c >= cfg.cols) return -1
    return r * cfg.cols + c
  }

  const onMouseDown = (e) => {
    if (board && board.status !== 'playing') return
    const idx = cellAt(e)
    if (idx < 0) return

    if (e.button === 2) {
      if (board && toggleFlag(board, idx)) setBoard({ ...board })
      return
    }
    if (e.button !== 0) return

    let b = board
    if (!b) {
      // The board is created on the first reveal so that click is never a mine.
      b = createBoard(cfg, Math.floor(Math.random() * 2 ** 32), idx, { endOnMine: true })
      const t = Date.now()
      setStartedAt(t)
      setNow(t)
    }
    if (revealCell(b, idx) === 'noop') return
    if (b.status !== 'playing') setEndedAt(Date.now())
    setBoard({ ...b })
  }

  const elapsed = startedAt ? (endedAt || now) - startedAt : 0
  const hits = board ? board.hits : 0

  return (
    <div style={{ margin: '0 auto' }}>
        <div style={{ display: 'grid', gridTemplateColumns: '1fr auto 1fr', alignItems: 'center', marginBottom: 12 }}>
          <div style={{ justifySelf: 'start' }}>
            <button className="btn" onClick={() => reset()}>New game</button>
          </div>
          <div className="segmented">
            {Object.keys(DIFFICULTIES).map((k) => (
              <button key={k} className={`segmented-item${level === k ? ' active' : ''}`} onClick={() => reset(k)} style={{ textTransform: 'capitalize' }}>{k}</button>
            ))}
          </div>
          <div />

        </div>
        <div style={{ display: 'flex', gap: 16, justifyContent: 'center', alignItems: 'flex-start' }}>
          <canvas
            ref={canvasRef}
            onMouseDown={onMouseDown}
            onContextMenu={(e) => e.preventDefault()}
            style={{ display: 'block', flexShrink: 0, borderRadius: 6, cursor: 'pointer' }}
          />
          <div style={{ display: 'flex', flexDirection: 'column', gap: 6, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
            <span>Mines {board ? minesLeft(board) : cfg.mines}</span>
            <span>Time {fmtTime(elapsed)}</span>
            <span>Progress {Math.round((board ? progress(board) : 0) * 100)}%</span>
          </div>
        </div>
        {board && board.status === 'won' && (
          <div style={{ marginTop: 12 }}>
            Cleared in {fmtTime(elapsed)} with {hits} mine {hits === 1 ? 'hit' : 'hits'}. Score {fmtTime(score(board, elapsed))} (lower is better).
          </div>
        )}
        {board && board.status === 'lost' && (
          <div style={{ marginTop: 12 }}>
            Game over: you hit a mine after {fmtTime(elapsed)}. Press New game to try again.
          </div>
        )}
    </div>
  )
}

const TABS = [['single', 'Single player'], ['multi', 'Multiplayer']]

export default function Game() {
  const [tab, setTab] = useState('single')
  return (
    <ResizablePage storageKey="pages.width.game" defaultWidth={880}>
      <PageShell
        title="Minesweeper"
        subtitle="Minesweeper. Left-click to reveal, right-click to flag."
        sections={TABS.map(([k, label]) => ({ key: k, label }))}
        activeSection={tab}
        onSectionChange={setTab}
      >
      {/* Both stay mounted so a running solo game or race board keeps its state when switching tabs. */}
      <div hidden={tab !== 'single'}><SinglePlayer /></div>
      <div hidden={tab !== 'multi'} style={{ margin: '0 auto' }}><RaceLobby /></div>
      </PageShell>
    </ResizablePage>
  )
}
