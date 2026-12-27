import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Volume2, VolumeX } from 'lucide-react'
import PagePending from '../../components/PagePending.jsx'
import PageShell from '../../components/PageShell.jsx'
import { GAMES } from './games.js'
import { GAMES_WIDTH, TABS } from './layout.js'
import { Lobby } from './Lobby.jsx'
import { SoloSetup } from './SoloSetup.jsx'
import { useGamesServer } from './useGamesServer.js'
import { useSounds } from './useSounds.js'
import './games.css'

function Notice({ muted, role = 'status', text, children }) {
  return (
    <div className={`gm-notice${muted ? ' gm-notice-muted' : ''}`} role={role}>
      <p>{text}</p>
      {children && <div className="gm-row">{children}</div>}
    </div>
  )
}

// What needs an answer or an eye whatever the section shows. A challenge may be for another game than the one open.
function Notices({ game, server, onPlay }) {
  const { state, connected, message, dismiss, call } = server
  const challenge = state.incoming[0]
  const asked = challenge && GAMES[challenge.game]
  const elsewhere = state.busy && Object.values(GAMES).find((g) => g !== game && state[g.lan])
  if (connected && !challenge && !state.outgoing && !message && !elsewhere) return null
  return (
    <div className="gm-notices">
      {!connected && <Notice muted text="Reconnecting to Smoke…" />}
      {challenge && (
        <Notice role="alert" text={<><strong>{challenge.from}</strong> challenges you to {asked.name}. {challenge.game === 'chess' ? `You would play ${challenge.myColor}.` : `${challenge.myColor === 'white' ? 'You' : 'They'} would go first.`}</>}>
          <button type="button" className="btn btn-primary btn-sm" disabled={state.busy}
            onClick={() => void call('AnswerChallenge', challenge.gameId, true).then((ok) => ok && onPlay(asked))}>Accept</button>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('AnswerChallenge', challenge.gameId, false)}>Decline</button>
        </Notice>
      )}
      {elsewhere && (
        <Notice text={<>You are in a game of {elsewhere.name} with <strong>{state[elsewhere.lan].opponent}</strong>.</>}>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => onPlay(elsewhere)}>Open {elsewhere.name}</button>
        </Notice>
      )}
      {state.outgoing && (
        <Notice text={<>Waiting for <strong>{state.outgoing.to}</strong> to answer…</>}>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('CancelChallenge')}>Withdraw</button>
        </Notice>
      )}
      {message && (
        <Notice text={message}>
          <button type="button" className="btn btn-secondary btn-sm" onClick={dismiss}>Close</button>
        </Notice>
      )}
    </div>
  )
}

function GameSection({ game, server, sound }) {
  const { state, call } = server
  const navigate = useNavigate()
  const solo = state[game.solo]
  const lan = state[game.lan]
  const lanId = lan?.id ?? null
  const [tab, setTab] = useState(lan ? 'multi' : 'solo')
  // Whether a tab shows its board, or the choices before it.
  const [open, setOpen] = useState({ solo: solo !== null && !game.isOver(solo), multi: lan !== null })
  const [seen, setSeen] = useState(lanId)
  const show = (key, value) => setOpen((o) => ({ ...o, [key]: value }))

  // A network game opens by itself on both computers as soon as it starts.
  if (lanId !== seen) {
    setSeen(lanId)
    show('multi', lanId !== null)
    if (lanId) setTab('multi')
  }

  const start = async (first, level) => {
    if (await call(`${game.hub}Start`, ...(game.first ? [first, level] : [level]))) show('solo', true)
  }

  const current = tab === 'multi' ? lan : solo
  let body
  if (open[tab] && current) {
    const network = tab === 'multi'
    const over = game.isOver(current)
    const next = game.rematch(current)
    const canRematch = over && (!network || (state.outgoing === null && state.peers.some((p) => p.id === current.opponentId && p.status === 'available')))
    const play = (action, ...args) => void call(`${network ? 'Lan' : game.hub}${action}`, ...args)
    const controls = {
      over,
      resign: () => play(network && current.connectionLost ? 'Leave' : 'Resign'),
      // Battleship has nothing to take back: a shot has already told what was there.
      undo: !network && 'canUndo' in current ? () => play('Undo') : null,
      rematch: canRematch ? {
        label: `${network ? 'Challenge' : 'Play'} again${next.suffix}`,
        run: () => void (network ? call('Challenge', current.opponentId, game.key, next.first) : start(next.first, current.level)),
      } : null,
      leave: network
        ? { label: 'Back to players', run: () => { if (over) void call('LanLeave'); show('multi', false) } }
        : { label: 'Game options', run: () => show('solo', false) },
    }
    body = <game.Screen key={current.id} game={current} network={network} myName={state.name} play={play} controls={controls} />
  } else if (tab === 'multi') {
    body = <Lobby state={state} call={call} game={game} onOpen={() => show('multi', true)} />
  } else {
    body = <SoloSetup game={game} unfinished={solo !== null && !game.isOver(solo)} onStart={start} onContinue={() => show('solo', true)} />
  }

  const soundTitle = sound.on ? 'Turn the sound off' : 'Turn the sound on'
  return (
    <PageShell
      title={game.name}
      subtitle="Against the computer, or another player."
      width={GAMES_WIDTH}
      sections={TABS}
      activeSection={tab}
      onSectionChange={setTab}
      actions={(
        <button type="button" className="btn btn-secondary btn-icon" aria-pressed={sound.on} title={soundTitle} aria-label={soundTitle} onClick={sound.toggle}>
          {sound.on ? <Volume2 /> : <VolumeX />}
        </button>
      )}
    >
      <div className="gm-page">
        <Notices game={game} server={server} onPlay={(g) => (g === game ? (setTab('multi'), show('multi', true)) : navigate(g.path))} />
        {body}
      </div>
    </PageShell>
  )
}

// The page of one game: Chess, Battleship or Connect Four, by its key in games.js.
export default function GamePage({ kind }) {
  const game = GAMES[kind]
  const server = useGamesServer()
  const sound = useSounds(server.state)
  if (!server.state) return <PagePending title={game.name} label="the game" error={server.error} width={GAMES_WIDTH} />
  return <GameSection key={kind} game={game} server={server} sound={sound} />
}
