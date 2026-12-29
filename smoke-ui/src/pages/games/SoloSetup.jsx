import { useState } from 'react'
import Field from '../../components/Field.jsx'
import Panel from '../../components/Panel.jsx'
import Segmented from '../../components/Segmented.jsx'
import { askConfirm } from '../../lib/confirm.js'
import { firstOptions, LEVELS } from './games.js'

// Starting a game for one player, or going back to the one that is not finished. A game says what its levels are called
// (`levels`, `levelLabel`, `soloTitle`) when it is not played against the computer.
export function SoloSetup({ game, unfinished, onStart, onContinue }) {
  const { levels = LEVELS, levelLabel = 'Strength', soloTitle = 'Against the computer' } = game
  const [level, setLevel] = useState(levels[1].value)
  const [first, setFirst] = useState('white')
  const start = async () => {
    if (unfinished && !(await askConfirm('Discard the game that is not finished?', { action: 'Start a new game' }))) return
    onStart(first, level)
  }
  return (
    <div className="gm-setup">
      <Panel title={soloTitle}>
        <Field label={levelLabel}><Segmented label={levelLabel} options={levels} value={level} onChange={setLevel} /></Field>
        {game.first && (
          <Field label={game.first.label}>
            <Segmented label={game.first.label} options={firstOptions(game)} value={first} onChange={setFirst} />
          </Field>
        )}
        <div className="gm-actions">
          {unfinished && <button type="button" className="btn btn-primary" onClick={onContinue}>Continue game</button>}
          <button type="button" className={`btn ${unfinished ? 'btn-secondary' : 'btn-primary'}`} onClick={start}>{unfinished ? 'New game' : 'Start game'}</button>
        </div>
      </Panel>
    </div>
  )
}
