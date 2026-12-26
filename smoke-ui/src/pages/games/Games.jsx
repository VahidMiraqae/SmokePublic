import { useState } from 'react'
import PageShell from '../../components/PageShell.jsx'
import ResizablePage from '../../components/ResizablePage.jsx'
import { BattleScreen } from './BattleScreen.jsx'
import { FourScreen } from './FourScreen.jsx'
import { GameScreen } from './GameScreen.jsx'
import { Lobby } from './Lobby.jsx'
import { GAME_KINDS, GAME_NAMES } from './const.js'
import { useGamesServer } from './useGamesServer.js'
import { useSounds } from './useSounds.js'
import './games.css'

// The game switcher is the page's section row: it picks the game the lobby offers, and the
// game is remembered between visits.
const SECTIONS = GAME_KINDS.map((key) => ({ key, label: GAME_NAMES[key] }))
const GAME_KEY = 'smoke-games-game'

// The name other Smoke players see, which is also the peer-chat name. Saved on blur or Enter.
function NameField({ name, onSave }) {
  const [draft, setDraft] = useState(null)
  const save = (e) => {
    e?.preventDefault()
    if (draft?.trim() && draft.trim() !== name) onSave(draft.trim())
    setDraft(null)
  }
  return (
    <form className="gm-name" onSubmit={save}>
      <label htmlFor="gm-name">Name other Smoke players see</label>
      <input
        id="gm-name"
        value={draft ?? name}
        maxLength={24}
        autoComplete="off"
        onChange={(e) => setDraft(e.target.value)}
        onBlur={() => save()}
      />
    </form>
  )
}

export default function Games() {
  const { state, connected, message, dismiss, call } = useGamesServer()
  const sound = useSounds(state)
  const [screen, setScreen] = useState('lobby')
  const [seenGame, setSeenGame] = useState(null)
  const [game, setGame] = useState(() => GAME_KINDS.find((key) => key === localStorage.getItem(GAME_KEY)) ?? 'chess')

  // A network game opens by itself on both computers as soon as it starts.
  const lanGame = state?.lan ?? state?.lanBattle ?? state?.lanFour ?? null
  const lanId = lanGame?.id ?? null
  if (lanId !== seenGame) {
    setSeenGame(lanId)
    if (lanId) setScreen('lan')
    else if (screen === 'lan') setScreen('lobby')
  }

  const challenge = state?.incoming[0]
  const chooseGame = (next) => {
    localStorage.setItem(GAME_KEY, next)
    setGame(next)
  }

  const actions = (
    <>
      <NameField name={state?.name ?? ''} onSave={(name) => void call('Rename', name)} />
      <button type="button" className="btn btn-secondary btn-sm" aria-pressed={sound.on} onClick={sound.toggle}>
        Sound {sound.on ? 'on' : 'off'}
      </button>
    </>
  )

  if (!state) {
    return (
      <ResizablePage storageKey="pages.width.games" defaultWidth={1100}>
        <PageShell title="LAN games" sections={SECTIONS} activeSection={game} onSectionChange={chooseGame} actions={actions}>
          <p className="gm-loading">Connecting to Smoke…</p>
        </PageShell>
      </ResizablePage>
    )
  }

  const kind = screen === 'lan' ? 'lan' : 'solo'
  const board = screen === 'lan' ? state.lan : screen === 'solo' ? state.solo : null
  const battle = screen === 'lan' ? state.lanBattle : screen === 'soloBattle' ? state.soloBattle : null
  const four = screen === 'lan' ? state.lanFour : screen === 'soloFour' ? state.soloFour : null
  const canRematch = state.outgoing === null && state.peers.some((p) => p.id === lanGame?.opponentId && p.status === 'available')
  // The section row shows the game on the board, or the one the lobby offers when there is none.
  const activeSection = board ? 'chess' : battle ? 'battleship' : four ? 'connectfour' : game

  const toLobby = () => {
    if (screen === 'lan' && state.lanGames.some((g) => g.id === lanId && g.finished)) void call('LanLeave')
    setScreen('lobby')
  }

  let body
  if (battle) {
    body = <BattleScreen key={battle.id} game={battle} kind={kind} canRematch={canRematch} call={call} onLobby={toLobby} />
  } else if (four) {
    body = <FourScreen key={four.id} game={four} kind={kind} myName={state.name} canRematch={canRematch} call={call} onLobby={toLobby} />
  } else if (board) {
    body = <GameScreen key={board.id} game={board} kind={kind} myName={state.name} canRematch={canRematch} call={call} onLobby={toLobby} />
  } else {
    body = <Lobby state={state} call={call} game={game} onOpen={setScreen} />
  }

  return (
    <ResizablePage storageKey="pages.width.games" defaultWidth={1100}>
      <PageShell
        title="LAN games"
        subtitle="Chess, Battleship and Connect Four against another Smoke player on your network, or against the computer."
        sections={SECTIONS}
        activeSection={activeSection}
        onSectionChange={chooseGame}
        actions={actions}
      >
        <div className="gm-page">
          {/* The challenge and error notices stay in the page: they carry the Accept/Decline and Withdraw buttons. */}
          {(challenge || state.outgoing || message || !connected) && (
            <div className="gm-notices">
              {!connected && (
                <div className="gm-notice gm-notice-muted" role="status">
                  <p>Reconnecting to Smoke…</p>
                </div>
              )}
              {challenge && (
                <div className="gm-notice" role="alertdialog" aria-labelledby="gm-challenge">
                  <p id="gm-challenge">
                    <strong>{challenge.from}</strong> challenges you to {GAME_NAMES[challenge.game]}. {challenge.game === 'chess' ? `You would play ${challenge.myColor}.` : `${challenge.myColor === 'white' ? 'You' : 'They'} would go first.`}
                  </p>
                  <div className="gm-row">
                    <button type="button" className="btn btn-primary btn-sm" disabled={state.busy} onClick={() => void call('AnswerChallenge', challenge.gameId, true)}>Accept</button>
                    <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('AnswerChallenge', challenge.gameId, false)}>Decline</button>
                  </div>
                </div>
              )}
              {state.outgoing && (
                <div className="gm-notice" role="status">
                  <p>Waiting for <strong>{state.outgoing.to}</strong> to answer…</p>
                  <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('CancelChallenge')}>Withdraw</button>
                </div>
              )}
              {message && (
                <div className="gm-notice" role="status">
                  <p>{message}</p>
                  <button type="button" className="btn btn-secondary btn-sm" onClick={dismiss}>Close</button>
                </div>
              )}
            </div>
          )}
          {body}
        </div>
      </PageShell>
    </ResizablePage>
  )
}
