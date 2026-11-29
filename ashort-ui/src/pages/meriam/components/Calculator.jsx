import { useState, useRef, useEffect } from 'react'
import { create, all } from 'mathjs'
import nerdamer from 'nerdamer'
import 'nerdamer/Solve.js'

const math = create(all)

// solve("x = 2*y", "y") -> (1/2)*x. Solves an equation for a variable, symbolically.
math.import({
  solve: (equation, variable) => {
    const roots = nerdamer.solve(equation, variable).toString().replace(/^\[|\]$/g, '')
    return roots
  },
}, { override: false })

// Shown in the help panel. Clicking an example puts it in the input.
const HELP = [
  ['Functions', [['sqrt(16)', 'Square root'], ['sin(pi/6)', 'Trig, angles in radians'], ['log(100, 10)', 'Logarithm, base optional'], ['abs(-3)', 'Absolute value'], ['round(2.567, 2)', 'Round to 2 decimals']]],
  ['Constants', [['pi', ''], ['e', ''], ['i', 'Imaginary unit']]],
  ['Vectors', [['[1, 2, 3] * 2', 'Vector'], ['det([1, 2; 3, 4])', 'Rows separated by ;'], ['inv([1, 2; 3, 4])', 'Inverse matrix']]],
  ['Units', [['5 kN to N', 'Convert units'], ['3 in to cm', '']]],
  ['Variables', [['x = 2', 'Kept for later lines'], ['x^2 + 1', 'Uses the stored x']]],
  ['Solve', [['solve("x = 2*y", "y")', 'Solve an equation for a variable']]],
]

// Round a plain number to 12 significant figures to drop floating-point
// noise (e.g. 100*sin(pi/6) -> 50, not 49.99999999999999).
function cleanNumber(v) {
  if (typeof v === 'number' && Number.isFinite(v)) return Number(v.toPrecision(12))
  return v
}

// Render a mathjs result: clean scalar/element FP noise, fall back to
// mathjs's own formatter for matrices, units, complex numbers, etc.
function formatResult(val) {
  if (typeof val === 'number') return String(cleanNumber(val))
  if (Array.isArray(val)) return math.format(val.map(cleanNumber))
  if (val && typeof val === 'object' && val.isMatrix === true) return math.format(val.map(cleanNumber))
  if (val && typeof val === 'object') return math.format(val)
  return String(val)
}

const DEFAULT_W = 340
const DEFAULT_H = 300
const MIN_W = 240
const MIN_H = 150

// A full mathjs evaluator, console-style: each evaluation is appended to a
// scrolling transcript (expression above its result), with a persistent
// MATLAB-style variable workspace and a draggable resize grip (top-left).
// Supports trig, constants (pi, e), ^ power, matrices [1,2,3], units (5*N),
// complex numbers, and user variables.
export default function Calculator() {
  const [input, setInput] = useState('')
  const [entries, setEntries] = useState([]) // { expr, result: { ok, text } }
  const [histIndex, setHistIndex] = useState(-1) // -1 = fresh input
  const [editingIndex, setEditingIndex] = useState(-1) // history row being edited
  const [size, setSize] = useState({ width: DEFAULT_W, height: DEFAULT_H })
  const [helpOpen, setHelpOpen] = useState(false)
  const scopeRef = useRef({}) // persistent variable workspace
  const inputRef = useRef(null)
  const logRef = useRef(null)

  useEffect(() => {
    if (logRef.current) logRef.current.scrollTop = logRef.current.scrollHeight
  }, [entries])

  function startResize(e) {
    e.preventDefault()
    const startX = e.clientX
    const startY = e.clientY
    const startW = size.width
    const startH = size.height
    const onMove = (ev) => {
      const maxW = Math.max(MIN_W, window.innerWidth - 32)
      const maxH = Math.max(MIN_H, window.innerHeight - 32)
      let w = startW - (ev.clientX - startX) // drag left -> wider
      let h = startH - (ev.clientY - startY) // drag up  -> taller
      w = Math.min(Math.max(w, MIN_W), maxW)
      h = Math.min(Math.max(h, MIN_H), maxH)
      setSize({ width: Math.round(w), height: Math.round(h) })
    }
    const onUp = () => {
      window.removeEventListener('mousemove', onMove)
      window.removeEventListener('mouseup', onUp)
    }
    window.addEventListener('mousemove', onMove)
    window.addEventListener('mouseup', onUp)
  }

  function evaluateExpr(expr, scope) {
    try {
      const val = math.evaluate(expr, scope)
      return { ok: true, text: formatResult(val) }
    } catch (e) {
      return { ok: false, text: (e && e.message ? e.message : String(e)).split('\n')[0] }
    }
  }

  // Replay the whole transcript against a fresh workspace so every line is
  // recomputed in order (edited inputs included).
  function runAll() {
    if (entries.length === 0) return
    const scope = {}
    const next = entries.map((en) => {
      const expr = en.expr.trim()
      if (!expr) return { ...en, result: { ok: true, text: '' } }
      return { ...en, expr, result: evaluateExpr(expr, scope) }
    })
    scopeRef.current = scope
    setEntries(next)
    setHistIndex(-1)
    setEditingIndex(-1)
    if (inputRef.current) inputRef.current.focus()
  }

  function updateExpr(index, value) {
    setEntries((list) => list.map((en, i) => (i === index ? { ...en, expr: value } : en)))
  }

  function submit() {
    const expr = input.trim()
    if (!expr) return
    let result
    try {
      const val = math.evaluate(expr, scopeRef.current)
      result = { ok: true, text: formatResult(val) }
    } catch (e) {
      result = { ok: false, text: (e && e.message ? e.message : String(e)).split('\n')[0] }
    }
    setEntries((list) => [...list, { expr, result }])
    setInput('')
    setHistIndex(-1)
    setEditingIndex(-1)
    if (inputRef.current) inputRef.current.focus()
  }

  function onKey(e) {
    if (e.key === 'Enter') {
      e.preventDefault()
      submit()
    } else if (e.key === 'ArrowUp') {
      if (entries.length === 0) return
      e.preventDefault()
      const idx = histIndex === -1 ? entries.length - 1 : Math.max(0, histIndex - 1)
      setHistIndex(idx)
      setInput(entries[idx].expr)
    } else if (e.key === 'ArrowDown') {
      if (histIndex === -1) return
      e.preventDefault()
      if (histIndex < entries.length - 1) {
        const idx = histIndex + 1
        setHistIndex(idx)
        setInput(entries[idx].expr)
      } else {
        setHistIndex(-1)
        setInput('')
      }
    }
  }

  function onChange(e) {
    setInput(e.target.value)
    setHistIndex(-1)
  }

  function clear() {
    setEntries([])
    setInput('')
    setHistIndex(-1)
    if (inputRef.current) inputRef.current.focus()
  }

  return (
    <div className="calc" style={{ width: size.width, height: size.height }}>
      <div className="calc-resize" onMouseDown={startResize} title="Drag to resize" />
      <div className="calc-bar">
        <span className="calc-title">Calc</span>
        <div className="calc-bar-actions">
          <button className="calc-clear" onClick={() => setHelpOpen((o) => !o)} aria-expanded={helpOpen} title="Functions and examples">?</button>
          <button
            className="calc-clear"
            onClick={runAll}
            disabled={entries.length === 0}
            title="Rerun every history entry"
          >Run</button>
          <button className="calc-clear" onClick={clear}>Clear</button>
        </div>
      </div>
      {helpOpen && (
        <div className="calc-help">
          {HELP.map(([group, items]) => (
            <div className="calc-help-group" key={group}>
              <div className="calc-help-title">{group}</div>
              <div className="calc-help-items">
                {items.map(([code, note]) => (
                  <button
                    key={code}
                    className="calc-help-item"
                    title={note || code}
                    onClick={() => { setInput(code); if (inputRef.current) inputRef.current.focus() }}
                  ><code>{code}</code></button>
                ))}
              </div>
            </div>
          ))}
        </div>
      )}
      <div className="calc-log" ref={logRef}>
        {entries.length === 0 ? (
          <div className="calc-hint">Type an expression. ? lists what is available.</div>
        ) : (
          entries.map((en, i) => (
            <div className="calc-entry" key={i}>
              {editingIndex === i ? (
                <input
                  className="calc-expr-edit"
                  value={en.expr}
                  onChange={(e) => updateExpr(i, e.target.value)}
                  onBlur={() => setEditingIndex(-1)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter') {
                      e.preventDefault()
                      runAll()
                    } else if (e.key === 'Escape') {
                      e.preventDefault()
                      setEditingIndex(-1)
                    }
                  }}
                  spellCheck="false"
                  autoComplete="off"
                  autoFocus
                />
              ) : (
                <div
                  className="calc-expr"
                  onDoubleClick={() => setEditingIndex(i)}
                  title="Double-click to edit"
                >{en.expr}</div>
              )}
              <div className={'calc-res' + (en.result.ok ? '' : ' err')}>{en.result.text}</div>
            </div>
          ))
        )}
      </div>
      <div className="calc-input-row">
        <input
          ref={inputRef}
          className="calc-input"
          value={input}
          onChange={onChange}
          onKeyDown={onKey}
          placeholder="e.g. 100*sin(pi/6)"
          spellCheck="false"
          autoComplete="off"
        />
        <button className="calc-eval" onClick={submit}>Evaluate</button>
      </div>
    </div>
  )
}
