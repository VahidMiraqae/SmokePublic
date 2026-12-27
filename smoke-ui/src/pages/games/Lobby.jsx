import { useState } from 'react'
import EmptyState from '../../components/EmptyState.jsx'
import Field from '../../components/Field.jsx'
import Segmented from '../../components/Segmented.jsx'
import { firstOptions } from './games.js'
import { PlayerRow } from './PlayerRow.jsx'

const STATUS = { available: 'Ready to play', playing: 'In a game', away: 'Not on a game page' }

// The name other Smoke players see, which is also the peer-chat name. Saved on blur or Enter.
function NameField({ name, onSave }) {
  const [draft, setDraft] = useState(null)
  const save = () => {
    if (draft?.trim() && draft.trim() !== name) onSave(draft.trim())
    setDraft(null)
  }
  return (
    <Field label="Your name" hint="What other Smoke players see, here and in Messages.">
      <input value={draft ?? name} maxLength={24} autoComplete="off" onChange={(e) => setDraft(e.target.value)}
        onBlur={save} onKeyDown={(e) => { if (e.key === 'Enter') save() }} />
    </Field>
  )
}

function FindPlayer({ call }) {
  const [address, setAddress] = useState('')
  const [adding, setAdding] = useState(false)
  const find = async (e) => {
    e.preventDefault()
    setAdding(true)
    if (await call('AddPeer', address)) setAddress('')
    setAdding(false)
  }
  return (
    <form onSubmit={find}>
      <Field label="Someone missing? Enter the address of their computer"
        hint="Windows Firewall must allow Smoke on both computers. Some Wi-Fi and guest networks keep computers apart entirely.">
        <input value={address} onChange={(e) => setAddress(e.target.value)} placeholder="192.168.1.20" maxLength={200} required />
      </Field>
      <button type="submit" className="btn btn-secondary" disabled={adding}>{adding ? 'Looking…' : 'Find player'}</button>
    </form>
  )
}

// The players on the network and the games with them that are not finished. Only games of this section are listed.
export function Lobby({ state, call, game, onOpen }) {
  const [first, setFirst] = useState('random')
  const games = state.lanGames.filter((g) => g.game === game.key)

  const status = (g) => {
    if (g.finished) return 'Finished'
    return `${g.myTurn ? 'Your move' : 'Their move'}${g.online ? '' : ' · offline, game is saved'}`
  }

  return (
    <div className="gm-lobby">
      {games.length > 0 && (
        <section className="card">
          <h2 className="card-title">Your games</h2>
          <div className="list">
            {games.map((g) => (
              <PlayerRow key={g.id} online={g.online} name={g.opponent} detail={status(g)}>
                <button type="button" className="btn btn-primary btn-sm" onClick={() => void call('LanOpen', g.id).then((ok) => ok && onOpen())}>
                  {g.finished ? 'See result' : 'Continue'}
                </button>
              </PlayerRow>
            ))}
          </div>
        </section>
      )}

      <section className="card">
        <h2 className="card-title">Players on your network</h2>
        {state.discoveryError && <p className="gm-warn">{state.discoveryError}</p>}
        {game.first && (
          <Field label={`${game.first.label} in a challenge`}>
            <Segmented label={`${game.first.label} in a challenge`} options={firstOptions(game)} value={first} onChange={setFirst} />
          </Field>
        )}
        {state.peers.length === 0 ? (
          <EmptyState title="Looking for players…">Anyone on this network who runs Smoke appears here.</EmptyState>
        ) : (
          <div className="list">
            {state.peers.map((peer) => (
              <PlayerRow key={peer.id} online={peer.status === 'available'} name={peer.name} detail={`${STATUS[peer.status] ?? peer.status} · ${peer.address}`}>
                {state.outgoing?.peerId === peer.id ? (
                  <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('CancelChallenge')}>Withdraw challenge</button>
                ) : (
                  <button type="button" className="btn btn-primary btn-sm"
                    disabled={peer.status !== 'available' || state.outgoing !== null || state.busy}
                    onClick={() => void call('Challenge', peer.id, game.key, first)}>
                    Challenge
                  </button>
                )}
              </PlayerRow>
            ))}
          </div>
        )}
      </section>

      <section className="card">
        <NameField name={state.name} onSave={(name) => void call('Rename', name)} />
        <FindPlayer call={call} />
      </section>
    </div>
  )
}
