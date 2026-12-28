import { useNavigate } from 'react-router-dom'
import { Volume2, VolumeX, X } from 'lucide-react'
import PageShell from '../../components/PageShell.jsx'
import { GAMES } from './games.js'
import './games.css'

const TABS = [{ key: 'solo', label: 'Single player' }, { key: 'multi', label: 'Multiplayer' }]

function Notice({ muted, role = 'status', text, children }) {
  return (
    <div className={`gm-notice${muted ? ' gm-notice-muted' : ''}`} role={role}>
      <span>{text}</span>
      {children}
    </div>
  )
}

// What needs an answer or an eye whatever the section shows. A challenge may be for another game than the one open.
// It stays in the title row, so a board does not move under the mouse when a challenge arrives.
function Notices({ game, server, message, onDismiss, onPlay }) {
  const { state, connected, call } = server
  if (!state) return message ? <div className="gm-notices"><Notice text={message} /></div> : null
  const challenge = state.incoming[0]
  const asked = challenge && GAMES[challenge.game]
  const elsewhere = state.busy && Object.values(GAMES).find((g) => g !== game && state[g.lan])
  if (connected && !challenge && !state.outgoing && !message && !elsewhere) return null
  return (
    <div className="gm-notices">
      {!connected && <Notice muted text="Reconnecting to Smoke…" />}
      {challenge && (
        <Notice role="alert" text={<><strong>{challenge.from}</strong> challenges you to {asked.name}. {challenge.game === 'chess' ? `You would play ${challenge.myColor}.` : `${challenge.myColor === 'white' ? 'You' : 'They'} would go first.`}</>}>
          <button type="button" className="btn btn-primary btn-sm" disabled={state.busy}
            onClick={() => void call('AnswerChallenge', challenge.gameId, true).then((ok) => ok && onPlay(asked))}>Accept</button>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('AnswerChallenge', challenge.gameId, false)}>Decline</button>
        </Notice>
      )}
      {elsewhere && (
        <Notice text={<>You are in a game of {elsewhere.name} with <strong>{state[elsewhere.lan].opponent}</strong>.</>}>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => onPlay(elsewhere)}>Open</button>
        </Notice>
      )}
      {state.outgoing && (
        <Notice text={<>Waiting for <strong>{state.outgoing.to}</strong> to answer…</>}>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => void call('CancelChallenge')}>Withdraw</button>
        </Notice>
      )}
      {message && (
        <Notice text={message}>
          <button type="button" className="btn btn-ghost btn-sm btn-icon" title="Close" aria-label="Close" onClick={onDismiss}><X /></button>
        </Notice>
      )}
    </div>
  )
}

// The page every game has: single player and multiplayer, the notices, and the sound. `game` needs { name, about };
// `onOwn` opens a network game of this very section; other games open on their own page.
export default function GameShell({ game, server, sound, tab, onTab, onOwn, message = server.message, onDismiss = server.dismiss, children }) {
  const navigate = useNavigate()
  const soundTitle = sound.on ? 'Turn the sound off' : 'Turn the sound on'
  return (
    <PageShell
      title={game.name}
      subtitle={game.about}
      sections={TABS}
      activeSection={tab}
      onSectionChange={onTab}
      actions={<>
        <Notices game={game} server={server} message={message} onDismiss={onDismiss} onPlay={(g) => (g === game ? onOwn() : navigate(g.path))} />
        <button type="button" className="btn btn-secondary btn-icon" aria-pressed={sound.on} title={soundTitle} aria-label={soundTitle} onClick={sound.toggle}>
          {sound.on ? <Volume2 /> : <VolumeX />}
        </button>
      </>}
    >
      <div className="gm-page">{children}</div>
    </PageShell>
  )
}
