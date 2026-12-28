import { useState } from 'react'

// The column beside a board, the same in every game: what is going on, what the game adds as `children`, and the buttons.
// `controls`: `rematch`, `undo`, `quit` and `leave`, each { label, run } or null; `quit` ends a game that is not over and
// asks first, with `confirm` as the answer. `extra` is a button only this game has, shown with the others.
export function GameSide({ headline, warn = false, controls, extra, children }) {
  const [confirming, setConfirming] = useState(false)
  const { over, quit, undo, rematch, leave } = controls
  return (
    <aside className="panel gm-side">
      <h2 role="status" className={`gm-headline${warn ? ' gm-warn' : ''}`}>{headline}</h2>
      {children}
      <div className="gm-actions">
        {rematch && <button type="button" className="btn btn-primary" onClick={rematch.run}>{rematch.label}</button>}
        {undo && <button type="button" className="btn btn-secondary" disabled={undo.disabled} onClick={undo.run}>Take back</button>}
        {extra}
        {quit && !over && !confirming && (
          <button type="button" className="btn btn-secondary" onClick={() => setConfirming(true)}>{quit.label}</button>
        )}
        {quit && !over && confirming && (
          <>
            <button type="button" className="btn btn-danger-solid" onClick={() => { setConfirming(false); quit.run() }}>{quit.confirm}</button>
            <button type="button" className="btn btn-secondary" onClick={() => setConfirming(false)}>Keep playing</button>
          </>
        )}
        {leave && <button type="button" className="btn btn-ghost" onClick={leave.run}>{leave.label}</button>}
      </div>
    </aside>
  )
}
