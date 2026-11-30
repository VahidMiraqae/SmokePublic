import { create, all } from 'mathjs'
import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import {
  parseMatrix,
  parseVector,
  linearSolve,
  symmetricEigen,
  fourierCoefficients,
  fourierPartialSum,
  fitLine,
  fitQuadratic,
  weibull,
  weibullTimeAt,
} from '../calc/algebra.js'
import { normalPdf, normalCdf } from '../calc/special.js'

const math = create(all)

export default function Algebra() {
  return (
    <>
      <Linear />
      <Eigen />
      <Fourier />
      <Fit />
      <Normal />
      <Weibull />
    </>
  )
}

function TextField({ form, name, label }) {
  return (
    <label className="eng-field eng-wide">
      <span className="eng-label">{label}</span>
      <input type="text" spellCheck={false} value={form.vals[name]} onChange={(e) => form.set(name, e.target.value)} />
    </label>
  )
}

// Matrix rows are separated by ';' and entries by spaces, e.g. "2 1; 1 3".

function Linear() {
  const form = useForm('alg.linear', { A: '2 1; 1 3', b: '3 5' })
  let rows = []
  let message = ''
  try {
    const A = parseMatrix(form.vals.A)
    const b = parseVector(form.vals.b)
    const { x, residual } = linearSolve({ A, b })
    rows = [
      ...x.map((v, i) => [`x${i + 1}`, fmt(v), '']),
      ['Residual max |A x − b|', fmt(residual), ''],
    ]
  } catch (e) {
    message = e.message
  }

  return (
    <Calc title="Linear system A x = b" note="Square matrix up to 6 × 6. Rows separated by ';', entries by spaces.">
      <div className="eng-inputs">
        <TextField form={form} name="A" label="Matrix A" />
        <TextField form={form} name="b" label="Vector b" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Eigen() {
  const form = useForm('alg.eigen', { A: '2 1; 1 2' })
  let rows = []
  let eig = null
  let message = ''
  try {
    eig = symmetricEigen({ A: parseMatrix(form.vals.A) })
    rows = eig.values.map((v, i) => [`λ${i + 1}`, fmt(v), ''])
  } catch (e) {
    message = e.message
  }

  return (
    <Calc title="Eigenvalues of a symmetric matrix" note="Eigenvalues in ascending order. Same text format as the linear system. The matrix must be symmetric.">
      <div className="eng-inputs">
        <TextField form={form} name="A" label="Symmetric matrix A" />
      </div>
      <Results rows={rows} message={message} />
      {eig && (
        <table className="eng-table">
          <thead>
            <tr>
              <th>Eigenvalue</th>
              {eig.vectors.map((_, j) => (
                <th key={j}>Eigenvector {j + 1}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {eig.values.map((lambda, i) => (
              <tr key={i}>
                <td>{fmt(lambda)}</td>
                {eig.vectors.map((v, j) => (
                  <td key={j}>{fmt(v[i])}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Calc>
  )
}

function Fourier() {
  const form = useForm('alg.fourier', { expr: 'x', L: '3.141592653589793', x: '1' })
  const L = form.n('L')
  const xp = form.n('x')

  let rows = []
  let message = ''
  if (!(L > 0)) message = 'Enter a positive half-period L.'
  else {
    try {
      const code = math.parse(form.vals.expr).compile()
      const f = (x) => {
        const v = code.evaluate({ x })
        return typeof v === 'number' ? v : NaN
      }
      const c = fourierCoefficients({ f, L })
      if (!ok(c.a0, ...c.a, ...c.b)) message = 'f(x) must be a real number on the whole range from −L to L.'
      else {
        rows = [['a0', fmt(c.a0), '']]
        c.a.forEach((v, i) => rows.push([`a${i + 1}`, fmt(v), '']))
        c.b.forEach((v, i) => rows.push([`b${i + 1}`, fmt(v), '']))
        if (ok(xp)) rows.push(['Partial sum S5(x)', fmt(fourierPartialSum({ a0: c.a0, a: c.a, b: c.b, L, x: xp })), ''])
      }
    } catch (e) {
      message = e.message.split('\n')[0]
    }
  }

  return (
    <Calc
      title="Fourier series coefficients"
      note="f(x) on [−L, L], e.g. x or x^2. a0 = (1/2L) ∫f;  a_n = (1/L) ∫f cos(nπx/L);  b_n = (1/L) ∫f sin(nπx/L). Simpson's rule, 1000 intervals."
    >
      <div className="eng-inputs">
        <TextField form={form} name="expr" label="f(x)" />
        <Num form={form} name="L" label="Half-period L" />
        <Num form={form} name="x" label="Point x for the partial sum" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

// Points as lines of 'x y'. Throws when a line does not hold exactly two numbers.
function parsePoints(text) {
  const pts = text
    .split('\n')
    .map((line) => line.trim())
    .filter(Boolean)
    .map((line) => line.split(/[\s,]+/).map(Number))
  if (pts.some((p) => p.length !== 2 || !ok(...p))) throw new Error('Each line must hold two numbers: x y.')
  return { xs: pts.map((p) => p[0]), ys: pts.map((p) => p[1]) }
}

function Fit() {
  const form = useForm('alg.fit', { mode: 'line', data: '0 1\n1 3\n2 5' })
  const { mode } = form.vals

  let rows = []
  let message = ''
  try {
    const { xs, ys } = parsePoints(form.vals.data)
    const need = mode === 'line' ? 2 : 3
    if (xs.length < need) message = `Enter at least ${need} points.`
    else if (mode === 'line') {
      const r = fitLine({ xs, ys })
      if (!ok(r.a, r.b)) message = 'The x values are all equal, so no line can be fitted.'
      else
        rows = [
          ['Intercept a', fmt(r.a), ''],
          ['Slope b', fmt(r.b), ''],
          ['R²', fmt(r.r2), ''],
        ]
    } else {
      const r = fitQuadratic({ xs, ys })
      rows = [
        ['Constant a', fmt(r.a), ''],
        ['Linear b', fmt(r.b), ''],
        ['Quadratic c', fmt(r.c), ''],
        ['R²', fmt(r.r2), ''],
      ]
    }
  } catch (e) {
    message = e.message
  }

  return (
    <Calc title="Least-squares fit" note="One point per line as x y. Line: y = a + b x. Quadratic: y = a + b x + c x², from the normal equations.">
      <div className="eng-inputs">
        <Choice
          label="Fit"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['line', 'Straight line'],
            ['quad', 'Quadratic'],
          ]}
        />
        <label className="eng-field eng-wide">
          <span className="eng-label">Points x y, one per line</span>
          <textarea rows={5} spellCheck={false} value={form.vals.data} onChange={(e) => form.set('data', e.target.value)} />
        </label>
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Normal() {
  const form = useForm('alg.normal', { mu: '0', sigma: '1', x: '1.96', a: '-1', b: '1' })
  const mu = form.n('mu')
  const sigma = form.n('sigma')
  const x = form.n('x')
  const a = form.n('a')
  const b = form.n('b')
  const valid = ok(mu, sigma, x, a, b) && sigma > 0 && b >= a

  let rows = []
  if (valid) {
    const z = (v) => (v - mu) / sigma
    rows = [
      ['pdf f(x)', fmt(normalPdf(z(x)) / sigma), ''],
      ['cdf F(x) = P(X ≤ x)', fmt(normalCdf(z(x))), ''],
      ['P(a < X < b)', fmt(normalCdf(z(b)) - normalCdf(z(a))), ''],
    ]
  }

  return (
    <Calc title="Normal distribution" note="X ~ N(μ, σ²). z = (x − μ) / σ.">
      <div className="eng-inputs">
        <Num form={form} name="mu" label="Mean μ" />
        <Num form={form} name="sigma" label="Standard deviation σ" />
        <Num form={form} name="x" label="Point x" />
        <Num form={form} name="a" label="Lower limit a" />
        <Num form={form} name="b" label="Upper limit b" />
      </div>
      <Results rows={rows} message={valid ? '' : 'Enter numbers, with σ above zero and a no greater than b.'} />
    </Calc>
  )
}

function Weibull() {
  const form = useForm('alg.weibull', { beta: '2', eta: '1000', t: '1000', R: '0.9' })
  const beta = form.n('beta')
  const eta = form.n('eta')
  const t = form.n('t')
  const R = form.n('R')
  const valid = beta > 0 && eta > 0 && ok(t) && t >= 0
  const w = valid ? weibull({ beta, eta, t }) : null

  return (
    <Calc title="Weibull distribution" note="Shape β, scale η (characteristic life). Times in the same unit as η. R(t) = exp(−(t/η)^β).">
      <div className="eng-inputs">
        <Num form={form} name="beta" label="Shape β" />
        <Num form={form} name="eta" label="Scale η" />
        <Num form={form} name="t" label="Time t" />
        <Num form={form} name="R" label="Required reliability R (0 to 1)" />
      </div>
      {w ? (
        <Results
          rows={[
            ['Reliability R(t)', fmt(w.R), ''],
            ['Unreliability F(t)', fmt(w.F), ''],
            ['pdf f(t)', fmt(w.pdf), ''],
            ['Mean time to failure MTTF', fmt(w.MTTF), ''],
            ['Time at required reliability R', fmt(weibullTimeAt({ beta, eta, R })), ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter β and η above zero, and a time of zero or more." />
      )}
    </Calc>
  )
}
