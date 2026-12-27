import { useState } from 'react'
import Field from '../../components/Field.jsx'
import Segmented from '../../components/Segmented.jsx'
import { firstOptions, LEVELS } from './games.js'

// Starting a game against the computer, or going back to the one that is not finished.
export function SoloSetup({ game, unfinished, onStart, onContinue }) {
  const [level, setLevel] = useState('Medium')
  const [first, setFirst] = useState('white')
  return (
    <section className="card gm-setup">
      <h2 className="card-title">Play against the computer</h2>
      <Field label="Strength"><Segmented label="Strength" options={LEVELS} value={level} onChange={setLevel} /></Field>
      {game.first && (
        <Field label={game.first.label}>
          <Segmented label={game.first.label} options={firstOptions(game)} value={first} onChange={setFirst} />
        </Field>
      )}
      <div className="gm-row">
        {unfinished && <button type="button" className="btn btn-primary" onClick={onContinue}>Continue game</button>}
        <button type="button" className={`btn ${unfinished ? 'btn-secondary' : 'btn-primary'}`} onClick={() => onStart(first, level)}>
          {unfinished ? 'Discard it and start a new game' : 'Start game'}
        </button>
      </div>
    </section>
  )
}
