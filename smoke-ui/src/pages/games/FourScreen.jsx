import { useState } from 'react'

const COLUMNS = [0, 1, 2, 3, 4, 5, 6]
const ROWS_FROM_TOP = [5, 4, 3, 2, 1, 0]

function headline(game) {
  const { opponent } = game
  switch (game.reason) {
    case 'line': return game.won ? 'You won with four in a row' : `${opponent} won with four in a row`
    case 'full': return 'Draw. The board is full'
    case 'resignation': return game.won ? `You won. ${opponent} resigned` : 'You resigned'
    case 'abandoned': return `${opponent} left the game`
  }
  if (game.connectionLost) return `${opponent} is offline. The game is saved${game.myTurn ? ', and you can still make your move' : ''}.`
  return game.myTurn ? 'Your turn: choose a column' : `Waiting for ${opponent}`
}

export function FourScreen({ game, kind, myName, canRematch, call, onLobby }) {
  const [confirmResign, setConfirmResign] = useState(false)
  const over = game.reason !== null
  const mine = game.playsFirst ? 'red' : 'yellow'
  const theirs = game.playsFirst ? 'yellow' : 'red'

  // The first player is red; discs[column][row] counts rows from the bottom.
  const discs = COLUMNS.map(() => [])
  game.drops.forEach((column, i) => discs[column].push(i % 2 === 0 ? 'red' : 'yellow'))
  const latest = game.drops.at(-1)

  const player = (name, color, turn) => (
    <div className={`gm-plate${!over && turn ? ' gm-to-move' : ''}`}>
      <span className={`gm-disc gm-${color}`} aria-label={color} />
      <strong>{name}</strong>
    </div>
  )

  return (
    <main className="gm-game">
      <div className="gm-four">
        <div className="gm-players">
          {player(myName, mine, game.myTurn)}
          {player(game.opponent, theirs, !game.myTurn)}
        </div>
        <div className="gm-rack">
          {COLUMNS.map((column) => {
            const stack = discs[column]
            return (
              <button
                key={column}
                type="button"
                className={`gm-column gm-${mine}`}
                disabled={!game.openColumns.includes(column)}
                aria-label={`Column ${column + 1}: ${stack.length === 0 ? 'empty' : `from the bottom ${stack.join(', ')}`}`}
                onClick={() => void call(kind === 'lan' ? 'LanDrop' : 'FourDrop', column)}
              >
                {ROWS_FROM_TOP.map((row) => {
                  const color = stack[row]
                  const classes = [
                    'gm-hole',
                    color && `gm-${color}`,
                    column === latest && row === stack.length - 1 && 'gm-latest',
                    row === stack.length && 'gm-next',
                    game.line?.includes(row * 7 + column) && 'gm-winning',
                  ]
                  return <span key={row} className={classes.filter(Boolean).join(' ')} />
                })}
              </button>
            )
          })}
        </div>
      </div>

      <aside className="gm-side">
        <h2 role="status" className={`gm-headline${game.connectionLost ? ' gm-warn' : ''}`}>{headline(game)}</h2>
        {latest !== undefined && !over && <p className="gm-hint">Last disc: column {latest + 1}.</p>}

        <div className="gm-actions">
          {kind === 'solo' && <button type="button" className="btn btn-secondary" disabled={!game.canUndo} onClick={() => void call('FourUndo')}>Take back</button>}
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
                  void call(kind === 'solo' ? 'FourResign' : game.connectionLost ? 'LanLeave' : 'LanResign')
                }}
              >
                {game.connectionLost ? 'End without a winner' : 'Resign the game'}
              </button>
              <button type="button" className="btn btn-secondary" onClick={() => setConfirmResign(false)}>Keep playing</button>
            </div>
          )}
          {over && kind === 'solo' && (
            <button type="button" className="btn btn-primary" onClick={() => void call('FourStart', game.playsFirst ? 'black' : 'white', game.level)}>
              Play again, {game.playsFirst ? 'computer starts' : 'you start'}
            </button>
          )}
          {over && kind === 'lan' && canRematch && (
            <button type="button" className="btn btn-primary" onClick={() => void call('Challenge', game.opponentId, 'connectfour', game.playsFirst ? 'black' : 'white')}>
              Challenge again, {game.playsFirst ? 'they start' : 'you start'}
            </button>
          )}
          <button type="button" className="btn btn-ghost" onClick={onLobby}>Back to lobby</button>
        </div>
      </aside>
    </main>
  )
}
