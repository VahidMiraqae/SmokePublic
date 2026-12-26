import { useEffect, useRef, useState } from 'react'
import { Board } from './Board.jsx'
import { captured } from './chess.js'
import { PieceIcon } from './PieceIcon.jsx'

const other = (color) => (color === 'white' ? 'black' : 'white')

function headline(game) {
  const { result } = game
  if (result) {
    if (result.reason === 'abandoned') return `${game.opponent} left the game`
    if (!result.winner) return `Draw by ${result.reason}`
    return `${result.winner === game.myColor ? 'You won' : 'You lost'} by ${result.reason}`
  }
  if (game.connectionLost) return `${game.opponent} is offline. The game is saved${game.turn === game.myColor ? ', and you can still make your move' : ''}.`
  if (game.turn !== game.myColor) return game.thinking ? 'The computer is thinking…' : `Waiting for ${game.opponent}`
  return game.inCheck ? 'You are in check' : 'Your move'
}

export function GameScreen({ game, kind, myName, canRematch, call, onLobby }) {
  // null follows the live position; a number looks back at the position after that many moves.
  const [viewed, setViewed] = useState(null)
  const [confirmResign, setConfirmResign] = useState(false)
  const list = useRef(null)
  const latest = game.moves.length
  const ply = Math.min(viewed ?? latest, latest)
  const live = ply === latest
  const fen = game.fens[ply]

  const show = (n) => setViewed(n >= latest ? null : Math.max(0, n))

  useEffect(() => {
    const onKey = (e) => {
      if (e.target instanceof HTMLInputElement) return
      if (e.key === 'ArrowLeft') show(ply - 1)
      if (e.key === 'ArrowRight') show(ply + 1)
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  })

  useEffect(() => {
    // Scrolls the list only, never the page.
    if (live && list.current) list.current.scrollTop = list.current.scrollHeight
  }, [live, latest])

  const move = (uci) => void call(kind === 'lan' ? 'LanMove' : 'SoloMove', uci)

  const plate = (color, name) => {
    const { taken, lead } = captured(fen, color)
    return (
      <div className={`gm-plate${!game.result && game.turn === color ? ' gm-to-move' : ''}`}>
        <span className={`gm-disc gm-${color}`} aria-label={color} />
        <strong>{name}</strong>
        <span className="gm-taken" aria-label={`Captured ${taken.length} pieces`}>
          {taken.map((p, i) => <PieceIcon key={i} piece={p} />)}
          {lead > 0 && <span>+{lead}</span>}
        </span>
      </div>
    )
  }

  const rounds = Array.from({ length: Math.ceil(latest / 2) }, (_, i) => i)
  const moveButton = (n) =>
    n <= latest && (
      <button type="button" className={`gm-move${n === ply ? ' gm-current' : ''}`} aria-current={n === ply} onClick={() => show(n)}>
        {game.san[n - 1]}
      </button>
    )

  return (
    <main className="gm-game">
      <div className="gm-table">
        {plate(other(game.myColor), game.opponent)}
        <Board
          key={game.id}
          fen={fen}
          orientation={game.myColor}
          legalMoves={live ? game.legalMoves : []}
          lastMove={game.moves[ply - 1]}
          inCheck={/[+#]$/.test(game.san[ply - 1] ?? '')}
          onMove={move}
        />
        {plate(game.myColor, myName)}
      </div>

      <aside className="gm-side">
        <h2 role="status" className={`gm-headline${game.connectionLost ? ' gm-warn' : ''}`}>{headline(game)}</h2>

        {game.drawOfferedToMe && (
          <div className="gm-offer">
            <p>{game.opponent} offers a draw.</p>
            <div className="gm-row">
              <button type="button" className="btn btn-primary btn-sm" onClick={() => void call('LanAnswerDraw', true)}>Accept draw</button>
              <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('LanAnswerDraw', false)}>Decline</button>
            </div>
          </div>
        )}

        <ol className="gm-moves" ref={list} aria-label="Moves">
          {latest === 0 && <li className="gm-empty">No moves yet. {game.myColor === 'white' ? 'You play white and start.' : 'White starts.'}</li>}
          {rounds.map((i) => (
            <li key={i}>
              <span>{i + 1}.</span>
              {moveButton(i * 2 + 1)}
              {moveButton(i * 2 + 2)}
            </li>
          ))}
        </ol>

        <div className="gm-row gm-steps">
          <button type="button" className="btn btn-ghost" aria-label="First position" disabled={ply === 0} onClick={() => show(0)}>«</button>
          <button type="button" className="btn btn-ghost" aria-label="Previous move" disabled={ply === 0} onClick={() => show(ply - 1)}>‹</button>
          <button type="button" className="btn btn-ghost" aria-label="Next move" disabled={live} onClick={() => show(ply + 1)}>›</button>
          <button type="button" className="btn btn-ghost" aria-label="Current position" disabled={live} onClick={() => show(latest)}>»</button>
        </div>
        {!live && <p className="gm-hint">You are looking back. Go to the current position to play.</p>}

        <div className="gm-actions">
          {kind === 'solo' && (
            <button type="button" className="btn btn-secondary" disabled={!game.canUndo} onClick={() => { setViewed(null); void call('SoloUndo') }}>Take back</button>
          )}
          {kind === 'lan' && !game.result && (
            <button type="button" className="btn btn-secondary" disabled={game.drawOfferedByMe || game.drawOfferedToMe} onClick={() => void call('LanOfferDraw')}>
              {game.drawOfferedByMe ? 'Draw offered' : 'Offer draw'}
            </button>
          )}
          {!game.result && !confirmResign && (
            <button type="button" className="btn btn-secondary" onClick={() => setConfirmResign(true)}>{game.connectionLost ? 'Give up this game' : 'Resign'}</button>
          )}
          {!game.result && confirmResign && (
            <div className="gm-row">
              <button type="button" className="btn btn-danger" onClick={() => { setConfirmResign(false); void call(kind === 'solo' ? 'SoloResign' : game.connectionLost ? 'LanLeave' : 'LanResign') }}>
                {game.connectionLost ? 'End without a winner' : 'Resign the game'}
              </button>
              <button type="button" className="btn btn-secondary" onClick={() => setConfirmResign(false)}>Keep playing</button>
            </div>
          )}
          {game.result && kind === 'solo' && (
            <button type="button" className="btn btn-primary" onClick={() => void call('SoloStart', other(game.myColor), game.level)}>Play again as {other(game.myColor)}</button>
          )}
          {game.result && kind === 'lan' && canRematch && (
            <button type="button" className="btn btn-primary" onClick={() => void call('Challenge', game.opponentId, 'chess', other(game.myColor))}>
              Challenge again as {other(game.myColor)}
            </button>
          )}
          <button type="button" className="btn btn-ghost" onClick={onLobby}>Back to lobby</button>
        </div>
      </aside>
    </main>
  )
}
