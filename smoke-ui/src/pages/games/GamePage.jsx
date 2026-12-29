import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import PagePending from '../../components/PagePending.jsx'
import { GAMES } from './games.js'
import GameShell from './GameShell.jsx'
import { Lobby } from './Lobby.jsx'
import { SoloSetup } from './SoloSetup.jsx'
import { useGamesServer } from './useGamesServer.js'
import { useSounds } from './useSounds.js'

function GameSection({ game, server, sound }) {
  const { state, connected, call, setBoard } = server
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

  const board = tab === 'multi' && open.multi ? lanId : null
  useEffect(() => setBoard(board), [board, setBoard])

  // A notification links to its game with ?game=<id>.
  const [params, setParams] = useSearchParams()
  const asked = params.get('game')
  useEffect(() => {
    // The first state may arrive just before the hub takes calls.
    if (!asked || !connected) return
    setParams({}, { replace: true })
    setTab('multi')
    if (asked === lanId) show('multi', true)
    else if (state.lanGames.some((g) => g.id === asked)) void call('LanOpen', asked).then((ok) => ok && show('multi', true))
  }, [asked, connected])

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
    const lost = !!current.connectionLost
    const controls = {
      over,
      quit: {
        label: lost ? 'Give up this game' : 'Resign',
        confirm: lost ? 'End without a winner' : 'Resign the game',
        run: () => play(network && lost ? 'Leave' : 'Resign'),
      },
      // Battleship has nothing to take back: a shot has already told what was there.
      undo: !network && 'canUndo' in current ? { disabled: !current.canUndo, run: () => play('Undo') } : null,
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

  return (
    <GameShell game={game} server={server} sound={sound} tab={tab} onTab={setTab} onOwn={() => { setTab('multi'); show('multi', true) }}>
      {body}
    </GameShell>
  )
}

// The page of one game played through the hub: Chess, Battleship or Connect Four, by its key in games.js.
export default function GamePage({ kind }) {
  const game = GAMES[kind]
  const server = useGamesServer()
  const sound = useSounds(server.state)
  if (!server.state) return <PagePending title={game.name} label="the game" error={server.error} />
  return <GameSection key={kind} game={game} server={server} sound={sound} />
}
