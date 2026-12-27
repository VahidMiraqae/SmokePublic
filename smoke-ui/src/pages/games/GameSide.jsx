import { useState } from 'react'

// The column beside a board: what is going on, what the game adds as `children`, and the buttons every game has.
// `controls` comes from GamePage; `extra` is a button only this game has, shown with the others.
export function GameSide({ headline, game, controls, extra, children }) {
  const [confirming, setConfirming] = useState(false)
  const { over, resign, undo, rematch, leave } = controls
  return (
    <aside className="gm-side">
      <h2 role="status" className={`gm-headline${game.connectionLost ? ' gm-warn' : ''}`}>{headline}</h2>
      {children}
      <div className="gm-actions">
        {rematch && <button type="button" className="btn btn-primary" onClick={rematch.run}>{rematch.label}</button>}
        {undo && <button type="button" className="btn btn-secondary" disabled={!game.canUndo} onClick={undo}>Take back</button>}
        {extra}
        {!over && !confirming && (
          <button type="button" className="btn btn-secondary" onClick={() => setConfirming(true)}>{game.connectionLost ? 'Give up this game' : 'Resign'}</button>
        )}
        {!over && confirming && (
          <>
            <button type="button" className="btn btn-danger-solid" onClick={() => { setConfirming(false); resign() }}>
              {game.connectionLost ? 'End without a winner' : 'Resign the game'}
            </button>
            <button type="button" className="btn btn-secondary" onClick={() => setConfirming(false)}>Keep playing</button>
          </>
        )}
        <button type="button" className="btn btn-ghost" onClick={leave.run}>{leave.label}</button>
      </div>
    </aside>
  )
}
