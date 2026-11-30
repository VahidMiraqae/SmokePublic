import { useState } from 'react'

// Lightweight answer checker. Supports the `resultant` answer type: the user
// enters the magnitude and the angle from the +x axis; both must fall within
// tolerance. Extend this for future answer types as needed.
export default function AnswerCheck({ answer }) {
  const [mag, setMag] = useState('')
  const [ang, setAng] = useState('')
  const [xbar, setXbar] = useState('')
  const [ybar, setYbar] = useState('')
  const [value, setValue] = useState('')
  const [result, setResult] = useState(null)

  function check() {
    if (answer.type === 'centroid') {
      const x = parseFloat(xbar)
      const y = parseFloat(ybar)
      if (Number.isNaN(x) || Number.isNaN(y)) {
        setResult({ ok: false, msg: 'Enter both x-bar and y-bar (numeric).' })
        return
      }
      const xOk = Math.abs(x - answer.x) <= answer.tolX
      const yOk = Math.abs(y - answer.y) <= answer.tolY
      if (xOk && yOk) {
        setResult({ ok: true, msg: `Correct. Centroid at x-bar = ${answer.x} mm, y-bar = ${answer.y} mm.` })
      } else {
        const bits = []
        if (!xOk) bits.push('x-bar is off')
        if (!yOk) bits.push('y-bar is off')
        setResult({ ok: false, msg: `Not quite \u2014 ${bits.join(', ')}. ${answer.hint || 'Recheck your area table.'}` })
      }
      return
    }
    if (answer.type === 'single') {
      const v = parseFloat(value)
      if (Number.isNaN(v)) {
        setResult({ ok: false, msg: 'Enter a numeric value.' })
        return
      }
      const name = answer.label || 'the answer'
      const unit = answer.unit ? ' ' + answer.unit : ''
      if (Math.abs(v - answer.value) <= answer.tol) {
        setResult({ ok: true, msg: `Correct. ${name} = ${answer.value}${unit}. Ready for the next one.` })
      } else {
        setResult({ ok: false, msg: `Not quite \u2014 ${name} is off. ${answer.hint || ''}` })
      }
      return
    }
    const m = parseFloat(mag)
    const a = parseFloat(ang)
    if (Number.isNaN(m) || Number.isNaN(a)) {
      setResult({ ok: false, msg: 'Enter both a magnitude and an angle (numeric).' })
      return
    }
    const magOk = Math.abs(m - answer.magnitude) <= answer.tolMag
    const angOk = Math.abs(a - answer.angleDeg) <= answer.tolAngle
    if (magOk && angOk) {
      setResult({ ok: true, msg: `Correct. R \u2248 ${answer.magnitude} N at ${answer.angleDeg}\u00B0 from +x. Ready for the next one.` })
    } else {
      const bits = []
      if (!magOk) bits.push('magnitude is off')
      if (!angOk) bits.push('angle is off')
      setResult({ ok: false, msg: `Not quite \u2014 ${bits.join(', ')}. ${answer.hint || 'Recheck your components.'}` })
    }
  }

  return (
    <div className="answer-check">
      <h3>Check your answer</h3>
      {answer.type === 'centroid' ? (
        <div className="answer-row">
          <label>
            x-bar (mm)
            <input
              type="number"
              step="any"
              value={xbar}
              onChange={(e) => setXbar(e.target.value)}
              placeholder="e.g. 94.5"
            />
          </label>
          <label>
            y-bar (mm)
            <input
              type="number"
              step="any"
              value={ybar}
              onChange={(e) => setYbar(e.target.value)}
              placeholder="e.g. 39.5"
            />
          </label>
          <button onClick={check}>Check</button>
        </div>
      ) : answer.type === 'single' ? (
        <div className="answer-row">
          <label>
            {answer.label || 'Answer'}{answer.unit ? ` (${answer.unit})` : ''}
            <input
              type="number"
              step="any"
              value={value}
              onChange={(e) => setValue(e.target.value)}
              placeholder="e.g. 123.4"
            />
          </label>
          <button onClick={check}>Check</button>
        </div>
      ) : (
        <div className="answer-row">
          <label>
            |R| (N)
            <input
              type="number"
              step="any"
              value={mag}
              onChange={(e) => setMag(e.target.value)}
              placeholder="e.g. 180.3"
            />
          </label>
          <label>
            Angle from +x (&#176;)
            <input
              type="number"
              step="any"
              value={ang}
              onChange={(e) => setAng(e.target.value)}
              placeholder="e.g. 86.3"
            />
          </label>
          <button onClick={check}>Check</button>
        </div>
      )}
      {result ? (
        <p className={`feedback ${result.ok ? 'ok' : 'bad'}`}>{result.msg}</p>
      ) : null}
    </div>
  )
}
