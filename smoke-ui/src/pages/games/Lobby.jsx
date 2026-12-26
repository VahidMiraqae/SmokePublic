import { useState } from 'react'
import { COLORS, GAME_NAMES, LEVELS } from './const.js'

// In Connect Four the same choice decides who starts.
const STARTS_LAN = { random: 'Random', white: 'You', black: 'Opponent' }
const STARTS_SOLO = { random: 'Random', white: 'You', black: 'Computer' }
const STATUS = { available: 'Ready to play', playing: 'In a game', away: 'Page is closed' }

function Choice({ label, options, names, value, onChange }) {
  return (
    <fieldset className="gm-choice">
      <legend>{label}</legend>
      <div>
        {options.map((option) => (
          <label key={option}>
            <input type="radio" name={label} checked={option === value} onChange={() => onChange(option)} />
            <span>{names?.[option] ?? option[0].toUpperCase() + option.slice(1)}</span>
          </label>
        ))}
      </div>
    </fieldset>
  )
}

// The game switcher is the page header's section row (Games.jsx), so `game` comes in as a prop
// and the lobby no longer keeps its own radio group for it.
export function Lobby({ state, call, game, onOpen }) {
  const [lanColor, setLanColor] = useState('random')
  const [soloColor, setSoloColor] = useState('white')
  const [level, setLevel] = useState('Medium')
  const [address, setAddress] = useState('')
  const [adding, setAdding] = useState(false)
  const chess = game === 'chess'
  // Battleship always lets chance decide on the network, and the player start against the computer.
  const picksStart = game !== 'battleship'
  const solo = {
    chess: { screen: 'solo', active: state.solo !== null && !state.solo.result, start: () => call('SoloStart', soloColor, level) },
    battleship: { screen: 'soloBattle', active: state.soloBattle !== null && !state.soloBattle.reason, start: () => call('BattleStart', level) },
    connectfour: { screen: 'soloFour', active: state.soloFour !== null && !state.soloFour.reason, start: () => call('FourStart', soloColor, level) },
  }
  const { screen: soloScreen, active: soloActive } = solo[game]

  const startSolo = () => solo[game].start().then(() => onOpen(soloScreen))

  const addPeer = async (e) => {
    e.preventDefault()
    setAdding(true)
    await call('AddPeer', address)
    setAdding(false)
  }

  return (
    <main className="gm-lobby">
      <section className="gm-panel" aria-labelledby="network">
        <h2 id="network" className="gm-title">Players on your network</h2>
        {state.lanGames.length > 0 && (
          <div>
            <h3 className="gm-subtitle">Your games</h3>
            <ul className="gm-peers">
              {state.lanGames.map((entry) => (
                <li key={entry.id}>
                  <span className={`gm-dot${entry.online ? ' gm-available' : ''}`} />
                  <div>
                    <strong>{entry.opponent}</strong>
                    <small>
                      {GAME_NAMES[entry.game]} · {entry.finished ? 'Finished' : `${entry.myTurn ? 'Your move' : 'Their move'}${entry.online ? '' : ' · offline, game is saved'}`}
                    </small>
                  </div>
                  <button type="button" className="btn btn-primary btn-sm" onClick={() => void call('LanOpen', entry.id).then(() => onOpen('lan'))}>
                    {entry.finished ? 'See result' : 'Continue'}
                  </button>
                </li>
              ))}
            </ul>
          </div>
        )}
        {state.discoveryError && <p className="gm-warn">{state.discoveryError}</p>}
        {picksStart && <Choice label={chess ? 'Your colour in a challenge' : 'Who starts a challenge'} options={COLORS} names={chess ? undefined : STARTS_LAN} value={lanColor} onChange={setLanColor} />}

        {state.peers.length === 0 ? (
          <p className="gm-empty">Looking for players… Anyone on this network who runs Smoke appears here.</p>
        ) : (
          <ul className="gm-peers">
            {state.peers.map((peer) => (
              <li key={peer.id}>
                <span className={`gm-dot gm-${peer.status}`} />
                <div>
                  <strong>{peer.name}</strong>
                  <small>{STATUS[peer.status]} · {peer.address}</small>
                </div>
                {state.outgoing?.peerId === peer.id ? (
                  <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('CancelChallenge')}>Withdraw challenge</button>
                ) : (
                  <button
                    type="button"
                    className="btn btn-primary btn-sm"
                    disabled={peer.status !== 'available' || state.outgoing !== null || state.busy}
                    onClick={() => void call('Challenge', peer.id, game, picksStart ? lanColor : 'random')}
                  >
                    Challenge to {GAME_NAMES[game]}
                  </button>
                )}
              </li>
            ))}
          </ul>
        )}

        <details>
          <summary>Someone missing?</summary>
          <form onSubmit={(e) => void addPeer(e)}>
            <label htmlFor="gm-address">Address of their computer</label>
            <div className="gm-row">
              <input id="gm-address" value={address} onChange={(e) => setAddress(e.target.value)} placeholder="192.168.1.20" maxLength={200} required />
              <button type="submit" className="btn btn-secondary btn-sm" disabled={adding}>{adding ? 'Looking…' : 'Find player'}</button>
            </div>
          </form>
          <p className="gm-hint">Windows Firewall must allow Smoke on both computers. Some Wi-Fi and guest networks keep computers apart entirely.</p>
        </details>
      </section>

      <section className="gm-panel" aria-labelledby="computer">
        <h2 id="computer" className="gm-title">Play {GAME_NAMES[game]} against the computer</h2>
        <Choice label="Strength" options={LEVELS} value={level} onChange={setLevel} />
        {picksStart && <Choice label={chess ? 'Your colour' : 'Who starts'} options={COLORS} names={chess ? undefined : STARTS_SOLO} value={soloColor} onChange={setSoloColor} />}
        <div className="gm-actions">
          {soloActive && <button type="button" className="btn btn-secondary" onClick={() => onOpen(soloScreen)}>Continue game</button>}
          <button type="button" className={`btn ${soloActive ? 'btn-secondary' : 'btn-primary'}`} onClick={() => void startSolo()}>
            {soloActive ? 'Discard it and start a new game' : 'Start game'}
          </button>
        </div>
      </section>
    </main>
  )
}
