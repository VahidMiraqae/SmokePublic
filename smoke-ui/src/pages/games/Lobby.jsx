import { useState } from 'react'
import { Search } from 'lucide-react'
import EmptyState from '../../components/EmptyState.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import Field from '../../components/Field.jsx'
import Panel, { PanelRow } from '../../components/Panel.jsx'
import Segmented from '../../components/Segmented.jsx'
import { firstOptions } from './games.js'
import { PlayerRow } from './PlayerRow.jsx'

// What every game shows before a network game: the players nearby and yourself. A game puts its own list (games, races)
// in front of them.

const STATUS = { available: 'Ready to play', playing: 'In a game', away: 'Not ready' }

// The players on the network. `choice` is what a challenge needs to know, `detail` may say something else about a player
// than their status, and `action` draws the button of a player.
export function Players({ state, choice, detail, action }) {
  return (
    <Panel title={<>Players{state.peers.length > 0 && <span className="panel-count">{state.peers.length}</span>}</>} info="Anyone on this network who runs Smoke. They need no game page open: a challenge reaches them as a notification. An older Smoke is only ready while it shows a game.">
      <ErrorText message={state.discoveryError} />
      {choice && <PanelRow label={choice.label}><Segmented label={choice.label} options={choice.options} value={choice.value} onChange={choice.onChange} /></PanelRow>}
      {state.peers.length === 0
        ? <EmptyState title="Looking for players…" />
        : (
          <div className="panel-list">
            {state.peers.map((peer) => (
              <PlayerRow key={peer.id} online={peer.status === 'available'} name={peer.name} title={peer.address} detail={detail?.(peer) ?? STATUS[peer.status] ?? peer.status}>
                {action(peer)}
              </PlayerRow>
            ))}
          </div>
        )}
    </Panel>
  )
}

// Your name, and a way to reach somebody the search does not find.
export function You({ state, call }) {
  const [draft, setDraft] = useState(null)
  const [address, setAddress] = useState('')
  const [adding, setAdding] = useState(false)
  const save = () => {
    if (draft?.trim() && draft.trim() !== state.name) void call('Rename', draft.trim())
    setDraft(null)
  }
  const find = async (e) => {
    e.preventDefault()
    setAdding(true)
    if (await call('AddPeer', address)) setAddress('')
    setAdding(false)
  }
  return (
    <Panel title="You">
      <Field label="Your name" hint="What other Smoke players see, here and in Messages.">
        <input value={draft ?? state.name} maxLength={24} autoComplete="off" onChange={(e) => setDraft(e.target.value)}
          onBlur={save} onKeyDown={(e) => { if (e.key === 'Enter') save() }} />
      </Field>
      <form className="gm-find" onSubmit={find}>
        <Field label="Someone missing?" hint="Enter the address of their computer. Windows Firewall must allow Smoke on both computers, and some Wi-Fi and guest networks keep computers apart entirely.">
          <input value={address} onChange={(e) => setAddress(e.target.value)} placeholder="192.168.1.20" maxLength={200} required />
        </Field>
        <button type="submit" className="btn btn-secondary" disabled={adding}><Search /> {adding ? 'Looking…' : 'Find'}</button>
      </form>
    </Panel>
  )
}

// The games with other players that are not finished, the players, and yourself. Only games of this section are listed.
export function Lobby({ state, call, game, onOpen }) {
  const [first, setFirst] = useState('random')
  const games = state.lanGames.filter((g) => g.game === game.key)
  const status = (g) => (g.finished ? 'Finished' : `${g.myTurn ? 'Your move' : 'Their move'}${g.online ? '' : ' · offline, the game is saved'}`)

  return (
    <div className="board">
      {games.length > 0 && (
        <Panel title={<>Your games<span className="panel-count">{games.length}</span></>}>
          <div className="panel-list">
            {games.map((g) => (
              <PlayerRow key={g.id} online={g.online} name={g.opponent} detail={status(g)}>
                <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('LanOpen', g.id).then((ok) => ok && onOpen())}>
                  {g.finished ? 'See result' : 'Continue'}
                </button>
              </PlayerRow>
            ))}
          </div>
        </Panel>
      )}
      <Players state={state}
        choice={game.first && { label: game.first.label, options: firstOptions(game), value: first, onChange: setFirst }}
        action={(peer) => (state.outgoing?.peerId === peer.id
          ? <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('CancelChallenge')}>Withdraw</button>
          : (
            <button type="button" className="btn btn-secondary btn-sm" disabled={peer.status !== 'available' || state.outgoing !== null || state.busy}
              onClick={() => void call('Challenge', peer.id, game.key, first)}>Challenge</button>
          ))} />
      <You state={state} call={call} />
    </div>
  )
}
