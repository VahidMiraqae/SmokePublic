// Shared pieces for the engineering tools. Inputs are kept as typed text, so an
// empty or half-typed field does not break the page. Values are remembered per
// tool for the rest of the session, so switching tabs keeps your numbers.
import { useEffect, useState } from 'react'

const remembered = {}

export function num(s) {
  if (s === '' || s === null || s === undefined) return NaN
  const v = Number(s)
  return Number.isFinite(v) ? v : NaN
}

// True when every value is a finite number.
export const ok = (...xs) => xs.every((x) => Number.isFinite(x))

// Significant-figure display. Very large or very small values use powers of ten.
export function fmt(x, sig = 5) {
  if (!Number.isFinite(x)) return '—'
  if (x === 0) return '0'
  const a = Math.abs(x)
  if (a >= 1e5 || a < 1e-3) return x.toExponential(sig - 1).replace('e+', ' × 10^').replace('e-', ' × 10^-')
  return String(Number(x.toPrecision(sig)))
}

export function useForm(key, defaults) {
  const [vals, setVals] = useState(() => ({ ...defaults, ...remembered[key] }))
  useEffect(() => {
    remembered[key] = vals
  }, [key, vals])
  const set = (name, value) => setVals((p) => ({ ...p, [name]: value }))
  const n = (name) => num(vals[name])
  return { vals, set, n }
}

export function Num({ form, name, label }) {
  return (
    <label className="eng-field">
      <span className="eng-label">{label}</span>
      <input type="number" step="any" value={form.vals[name]} onChange={(e) => form.set(name, e.target.value)} />
    </label>
  )
}

export function Choice({ label, value, onChange, options }) {
  return (
    <label className="eng-field">
      <span className="eng-label">{label}</span>
      <select value={value} onChange={(e) => onChange(e.target.value)}>
        {options.map(([v, text]) => (
          <option key={v} value={v}>
            {text}
          </option>
        ))}
      </select>
    </label>
  )
}

export function Calc({ title, note, children }) {
  return (
    <div className="eng-calc">
      <h2>{title}</h2>
      {note && <p className="text-secondary eng-note">{note}</p>}
      {children}
    </div>
  )
}

// rows are [label, value, unit]. A message replaces the rows when inputs are unusable.
export function Results({ rows, message }) {
  if (message) return <p className="text-error eng-msg">{message}</p>
  return (
    <dl className="eng-results">
      {rows.map(([label, value, unit]) => (
        <div className="eng-result" key={label}>
          <dt>{label}</dt>
          <dd>
            {value}
            {unit && <span className="eng-unit"> {unit}</span>}
          </dd>
        </div>
      ))}
    </dl>
  )
}
