import { create, all } from 'mathjs'
import { Calc, Num, Results, fmt, ok, useForm } from '../common.jsx'
import { derivative as numericDerivative, simpson, bisection, rk4 } from '../calc/numerics.js'

const math = create(all)

// Parse an expression such as "x^3 * sin(x)". `sample` holds values for every
// variable the expression may use, so unknown names are reported before use.
function parseExpr(expr, sample) {
  try {
    const code = math.parse(expr).compile()
    code.evaluate(sample)
    return {
      f: (scope) => {
        const v = code.evaluate(scope)
        return typeof v === 'number' ? v : NaN
      },
    }
  } catch (e) {
    return { error: e.message.split('\n')[0] }
  }
}

function Expr({ form, name, label }) {
  return (
    <label className="eng-field eng-wide">
      <span className="eng-label">{label}</span>
      <input type="text" spellCheck={false} value={form.vals[name]} onChange={(e) => form.set(name, e.target.value)} />
    </label>
  )
}

export default function MathTools() {
  return (
    <>
      <Derivative />
      <Integral />
      <Root />
      <Graph />
      <Ode />
    </>
  )
}

function Derivative() {
  const form = useForm('math.deriv', { expr: 'x^3 * sin(x)', x0: '2' })
  const { expr } = form.vals
  const x0 = form.n('x0')
  const parsed = parseExpr(expr, { x: 1 })

  let rows = []
  let message = ''
  if (parsed.error) message = parsed.error
  else if (!ok(x0)) message = 'Enter a number for x0.'
  else {
    try {
      const dNode = math.simplify(math.derivative(math.parse(expr), 'x'))
      rows = [
        ['Derivative f′(x)', dNode.toString(), ''],
        ['f′(x0) from the formula', fmt(dNode.compile().evaluate({ x: x0 })), ''],
        ['f′(x0) numerically (central difference)', fmt(numericDerivative((x) => parsed.f({ x }), x0)), ''],
      ]
    } catch (e) {
      message = e.message.split('\n')[0]
    }
  }

  return (
    <Calc title="Derivative" note="Symbolic derivative with respect to x, checked against a numerical value at x0. Use * for multiplication and ^ for powers.">
      <div className="eng-inputs">
        <Expr form={form} name="expr" label="f(x)" />
        <Num form={form} name="x0" label="Point x0" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Integral() {
  const form = useForm('math.int', { expr: 'sin(x)', a: '0', b: '3.141592653589793' })
  const a = form.n('a')
  const b = form.n('b')
  const parsed = parseExpr(form.vals.expr, { x: 1 })

  let rows = []
  let message = ''
  if (parsed.error) message = parsed.error
  else if (!ok(a, b)) message = 'Enter numeric limits a and b.'
  else {
    try {
      const value = simpson((x) => parsed.f({ x }), a, b, 2000)
      if (Number.isFinite(value)) rows = [['Definite integral from a to b', fmt(value), '']]
      else message = 'The function is not defined on this interval.'
    } catch (e) {
      message = e.message.split('\n')[0]
    }
  }

  return (
    <Calc title="Definite integral" note="Composite Simpson's rule with 2000 intervals.">
      <div className="eng-inputs">
        <Expr form={form} name="expr" label="f(x)" />
        <Num form={form} name="a" label="Lower limit a" />
        <Num form={form} name="b" label="Upper limit b" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Root() {
  const form = useForm('math.root', { expr: 'x^2 - 2', a: '0', b: '2' })
  const a = form.n('a')
  const b = form.n('b')
  const parsed = parseExpr(form.vals.expr, { x: 1 })

  let rows = []
  let message = ''
  if (parsed.error) message = parsed.error
  else if (!ok(a, b)) message = 'Enter an interval [a, b].'
  else {
    try {
      const { root, iterations } = bisection((x) => parsed.f({ x }), a, b)
      rows = [
        ['Root x', fmt(root), ''],
        ['f(x) at the root', fmt(parsed.f({ x: root })), ''],
        ['Bisection steps', String(iterations), ''],
      ]
    } catch (e) {
      message = e.message.split('\n')[0]
    }
  }

  return (
    <Calc title="Root of f(x) = 0" note="Bisection. f must change sign between a and b.">
      <div className="eng-inputs">
        <Expr form={form} name="expr" label="f(x)" />
        <Num form={form} name="a" label="Interval start a" />
        <Num form={form} name="b" label="Interval end b" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Graph() {
  const form = useForm('math.graph', { expr: 'sin(x)', xmin: '0', xmax: '6.283185307179586' })
  const xmin = form.n('xmin')
  const xmax = form.n('xmax')
  const parsed = parseExpr(form.vals.expr, { x: 1 })

  let xs = []
  let ys = []
  let message = ''
  if (parsed.error) message = parsed.error
  else if (!(ok(xmin, xmax) && xmax > xmin)) message = 'Enter a range with xmax greater than xmin.'
  else {
    const N = 300
    for (let i = 0; i < N; i++) {
      const x = xmin + ((xmax - xmin) * i) / (N - 1)
      xs.push(x)
      try {
        ys.push(parsed.f({ x }))
      } catch {
        ys.push(NaN)
      }
    }
  }

  return (
    <Calc title="Graph of f(x)" note="Points where f is undefined or complex are left out.">
      <div className="eng-inputs">
        <Expr form={form} name="expr" label="f(x)" />
        <Num form={form} name="xmin" label="x from" />
        <Num form={form} name="xmax" label="x to" />
      </div>
      {message ? <Results rows={[]} message={message} /> : <Plot xs={xs} ys={ys} />}
    </Calc>
  )
}

function Ode() {
  const form = useForm('math.ode', { expr: '-y/2 + sin(t)', y0: '1', tEnd: '20' })
  const y0 = form.n('y0')
  const tEnd = form.n('tEnd')
  const parsed = parseExpr(form.vals.expr, { t: 1, y: 1 })

  let sol = null
  let message = ''
  if (parsed.error) message = parsed.error
  else if (!(ok(y0) && tEnd > 0)) message = 'Enter y0 and a positive end time.'
  else {
    try {
      sol = rk4((t, y) => parsed.f({ t, y }), 0, y0, tEnd, 400)
    } catch (e) {
      message = e.message.split('\n')[0]
    }
  }

  return (
    <Calc title="First-order ODE (Runge–Kutta 4)" note="Solves y′ = f(t, y) from t = 0 with y(0) = y0. Use t and y in the expression.">
      <div className="eng-inputs">
        <Expr form={form} name="expr" label="f(t, y) = y′" />
        <Num form={form} name="y0" label="Initial value y0" />
        <Num form={form} name="tEnd" label="End time (s)" />
      </div>
      {sol ? (
        <>
          <Results rows={[['y at the end time', fmt(sol.y[sol.y.length - 1]), '']]} />
          <Plot xs={sol.t} ys={sol.y} />
        </>
      ) : (
        <Results rows={[]} message={message} />
      )}
    </Calc>
  )
}

// Line plot as inline SVG. Non-finite points are skipped; the axis at y = 0 is drawn when visible.
function Plot({ xs, ys }) {
  const W = 640
  const H = 240
  const P = 30
  const pts = xs.map((x, i) => [x, ys[i]]).filter(([x, y]) => Number.isFinite(x) && Number.isFinite(y))
  if (pts.length < 2) return <p className="text-error eng-msg">Nothing to plot in this range.</p>

  const xmin = Math.min(...pts.map((p) => p[0]))
  const xmax = Math.max(...pts.map((p) => p[0]))
  let ymin = Math.min(...pts.map((p) => p[1]))
  let ymax = Math.max(...pts.map((p) => p[1]))
  if (ymax === ymin) {
    ymin -= 1
    ymax += 1
  }
  const sx = (x) => P + ((x - xmin) / (xmax - xmin || 1)) * (W - 2 * P)
  const sy = (y) => H - P - ((y - ymin) / (ymax - ymin)) * (H - 2 * P)
  const d = pts.map(([x, y], i) => `${i === 0 ? 'M' : 'L'}${sx(x).toFixed(1)} ${sy(y).toFixed(1)}`).join(' ')

  return (
    <svg className="eng-plot" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Graph">
      {ymin < 0 && ymax > 0 && <line x1={P} x2={W - P} y1={sy(0)} y2={sy(0)} className="eng-axis" />}
      <path d={d} className="eng-curve" />
      <text x={P} y={H - 8} className="eng-tick">
        {fmt(xmin, 3)}
      </text>
      <text x={W - P} y={H - 8} textAnchor="end" className="eng-tick">
        {fmt(xmax, 3)}
      </text>
      <text x={4} y={P + 4} className="eng-tick">
        {fmt(ymax, 3)}
      </text>
      <text x={4} y={H - P} className="eng-tick">
        {fmt(ymin, 3)}
      </text>
    </svg>
  )
}
