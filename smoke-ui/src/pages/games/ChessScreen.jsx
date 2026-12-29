import { useEffect, useRef, useState } from 'react'
import { ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight } from 'lucide-react'
import { Board } from './Board.jsx'
import { captured } from './chess.js'
import { GameSide } from './GameSide.jsx'
import { PieceIcon } from './PieceIcon.jsx'
import { useBoardSize } from './useBoardSize.jsx'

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

export function ChessScreen({ game, network, myName, play, controls }) {
  // null follows the live position; a number looks back at the position after that many moves.
  const [viewed, setViewed] = useState(null)
  const list = useRef(null)
  const size = useBoardSize('chess')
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
    <div className="gm-game">
      <div ref={size.ref} className={`gm-table${size.sized.className}`} style={size.sized.style}>
        {plate(other(game.myColor), game.opponent)}
        <Board
          key={game.id}
          fen={fen}
          orientation={game.myColor}
          legalMoves={live ? game.legalMoves : []}
          lastMove={game.moves[ply - 1]}
          inCheck={/[+#]$/.test(game.san[ply - 1] ?? '')}
          onMove={(uci) => play('Move', uci)}
          corner={size.grip}
        />
        {plate(game.myColor, myName)}
      </div>

      <GameSide
        headline={headline(game)}
        warn={game.connectionLost}
        controls={{ ...controls, undo: controls.undo && { ...controls.undo, run: () => { setViewed(null); controls.undo.run() } } }}
        extra={network && !game.result && (
          <button type="button" className="btn btn-secondary" disabled={game.drawOfferedByMe || game.drawOfferedToMe} onClick={() => play('OfferDraw')}>
            {game.drawOfferedByMe ? 'Draw offered' : 'Offer draw'}
          </button>
        )}
      >
        {game.drawOfferedToMe && (
          <div className="gm-offer">
            <p>{game.opponent} offers a draw.</p>
            <div className="gm-row">
              <button type="button" className="btn btn-primary btn-sm" onClick={() => play('AnswerDraw', true)}>Accept draw</button>
              <button type="button" className="btn btn-secondary btn-sm" onClick={() => play('AnswerDraw', false)}>Decline</button>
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
          <button type="button" className="btn btn-ghost btn-sm" title="First position" aria-label="First position" disabled={ply === 0} onClick={() => show(0)}><ChevronsLeft /></button>
          <button type="button" className="btn btn-ghost btn-sm" title="Previous move" aria-label="Previous move" disabled={ply === 0} onClick={() => show(ply - 1)}><ChevronLeft /></button>
          <button type="button" className="btn btn-ghost btn-sm" title="Next move" aria-label="Next move" disabled={live} onClick={() => show(ply + 1)}><ChevronRight /></button>
          <button type="button" className="btn btn-ghost btn-sm" title="Current position" aria-label="Current position" disabled={live} onClick={() => show(latest)}><ChevronsRight /></button>
        </div>
        {!live && <p className="gm-hint">You are looking back. Go to the current position to play.</p>}
      </GameSide>
    </div>
  )
}
