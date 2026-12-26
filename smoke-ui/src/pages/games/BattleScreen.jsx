import { useState } from 'react'
import { cellName, LENGTHS, shipFrom, shipStyle } from './fleet.js'
import { FleetEditor } from './FleetEditor.jsx'
import { Sea } from './Sea.jsx'

function headline(game) {
  const { opponent } = game
  switch (game.reason) {
    case 'sunk': return game.won ? 'You won! The enemy fleet is sunk' : 'You lost. Your fleet is sunk'
    case 'resignation': return game.won ? `You won. ${opponent} resigned` : 'You resigned'
    case 'abandoned': return `${opponent} left the game`
    case 'cheating': return `You won. ${opponent}'s app gave false answers`
  }
  if (game.connectionLost) {
    const canAct = game.phase === 'placing' || game.myTurn
    return `${opponent} is offline. The game is saved${canAct ? ', and you can still go on' : ''}.`
  }
  if (game.phase === 'placing') return 'Place your ships'
  if (game.phase === 'waiting') return `${opponent} is still placing ships`
  return game.myTurn ? 'Your turn: choose a square to fire at' : `${opponent} is aiming…`
}

/** One line about the latest shot at a fleet. */
function report(shots, sunk, who, whose) {
  const last = shots.at(-1)
  if (!last || last.hit === null) return null
  const ship = sunk.find((cells) => cells.includes(last.cell))
  const effect = ship ? `sank ${whose} ship of ${ship.length}` : last.hit ? 'hit' : 'missed'
  return `${who} fired at ${cellName(last.cell)} and ${effect}.`
}

function Ships({ ships, className = '' }) {
  return ships.map((ship) => <div key={ship.cell} className={`gm-ship${ship.vertical ? ' gm-vertical' : ''}${className}`} style={shipStyle(ship)} />)
}

/** The ships still afloat and those already sunk, longest first. */
function Afloat({ label, sunk }) {
  const gone = sunk.map((s) => s.length)
  return (
    <div className="gm-afloat">
      <span>{label}</span>
      <ul>
        {LENGTHS.map((length, i) => {
          const at = gone.indexOf(length)
          if (at >= 0) gone.splice(at, 1)
          return (
            <li key={i} className={at >= 0 ? 'gm-gone' : ''} aria-label={`Ship of ${length}${at >= 0 ? ', sunk' : ''}`}>
              {Array.from({ length }, (_, n) => <i key={n} />)}
            </li>
          )
        })}
      </ul>
    </div>
  )
}

export function BattleScreen({ game, kind, canRematch, call, onLobby }) {
  const [confirmResign, setConfirmResign] = useState(false)
  const over = game.phase === 'over'
  const sunk = game.sunkEnemies.map(shipFrom)
  const sunkCells = new Set(sunk.map((s) => s.cell))
  const lost = new Set(game.sunkMine.map((s) => Math.min(...s)))
  const survivors = game.enemyFleet?.filter((s) => !sunkCells.has(s.cell)) ?? []
  const reports = [
    report(game.myShots, game.sunkEnemies, 'You', 'a'),
    report(game.enemyShots, game.sunkMine, game.opponent, 'your'),
  ].filter((r) => r !== null)

  return (
    <main className="gm-game gm-battle">
      <div className="gm-seas">
        {game.phase === 'placing' ? (
          <FleetEditor onReady={(fleet) => void call(kind === 'lan' ? 'LanPlaceFleet' : 'BattlePlaceFleet', fleet)} />
        ) : (
          <>
            <Sea
              label="Enemy waters"
              shots={game.myShots}
              onShoot={game.myTurn ? (cell) => void call(kind === 'lan' ? 'LanShoot' : 'BattleShoot', cell) : undefined}
            >
              <Ships ships={sunk} className="gm-sunk" />
              <Ships ships={survivors} className="gm-survivor" />
            </Sea>
            <Sea label="Your waters" shots={game.enemyShots}>
              <Ships ships={(game.myFleet ?? []).filter((s) => !lost.has(s.cell))} />
              <Ships ships={game.sunkMine.map(shipFrom)} className="gm-sunk" />
            </Sea>
          </>
        )}
      </div>

      <aside className="gm-side">
        <h2 role="status" className={`gm-headline${game.connectionLost ? ' gm-warn' : ''}`}>{headline(game)}</h2>
        {reports.length > 0 && <div className="gm-reports" aria-live="polite">{reports.map((r) => <p key={r}>{r}</p>)}</div>}
        {game.phase !== 'placing' && (
          <>
            <Afloat label="Enemy ships" sunk={game.sunkEnemies} />
            <Afloat label="Your ships" sunk={game.sunkMine} />
          </>
        )}
        {over && game.verified === true && <p className="gm-hint">Checked: {game.opponent}'s ships were where the answers said.</p>}

        <div className="gm-actions">
          {!over && !confirmResign && (
            <button type="button" className="btn btn-secondary" onClick={() => setConfirmResign(true)}>{game.connectionLost ? 'Give up this game' : 'Resign'}</button>
          )}
          {!over && confirmResign && (
            <div className="gm-row">
              <button
                type="button"
                className="btn btn-danger"
                onClick={() => {
                  setConfirmResign(false)
                  void call(kind === 'solo' ? 'BattleResign' : game.connectionLost ? 'LanLeave' : 'LanResign')
                }}
              >
                {game.connectionLost ? 'End without a winner' : 'Resign the game'}
              </button>
              <button type="button" className="btn btn-secondary" onClick={() => setConfirmResign(false)}>Keep playing</button>
            </div>
          )}
          {over && kind === 'solo' && (
            <button type="button" className="btn btn-primary" onClick={() => void call('BattleStart', game.level)}>Play again</button>
          )}
          {over && kind === 'lan' && canRematch && (
            <button type="button" className="btn btn-primary" onClick={() => void call('Challenge', game.opponentId, 'battleship', game.won ? 'black' : 'white')}>
              Challenge again
            </button>
          )}
          <button type="button" className="btn btn-ghost" onClick={onLobby}>Back to lobby</button>
        </div>
      </aside>
    </main>
  )
}
