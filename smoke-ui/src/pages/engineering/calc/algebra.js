// Linear algebra and statistics helpers. Matrices are arrays of rows.
import { solve, eigenSymmetric, matVec } from './linalg.js'
import { gamma } from './special.js'

// Parse "2 1; 1 3" into [[2, 1], [1, 3]]. Rows are split by ';', entries by spaces or commas.
export function parseMatrix(text) {
  const rows = text
    .split(';')
    .map((r) => r.trim())
    .filter(Boolean)
    .map((r) => r.split(/[\s,]+/).filter(Boolean).map(Number))
  if (rows.some((r) => r.some((v) => !Number.isFinite(v)))) throw new Error('Matrix entries must be numbers.')
  return rows
}

// Parse "3 5" into [3, 5].
export function parseVector(text) {
  const v = text.split(/[\s,]+/).filter(Boolean).map(Number)
  if (v.some((x) => !Number.isFinite(x))) throw new Error('Vector entries must be numbers.')
  return v
}

// Solve A x = b. Returns x and the residual max |A x - b|.
export function linearSolve({ A, b }) {
  const n = A.length
  if (n === 0 || n > 6) throw new Error('Use a matrix between 1 and 6 rows.')
  if (A.some((r) => r.length !== n)) throw new Error('The matrix must be square.')
  if (b.length !== n) throw new Error('The vector b must have one entry per row of A.')
  const x = solve(A, b)
  const Ax = matVec(A, x)
  const residual = Math.max(...Ax.map((v, i) => Math.abs(v - b[i])))
  return { x, residual }
}

// Eigen-decomposition of a symmetric matrix. Symmetry is judged against the largest entry.
export function symmetricEigen({ A }) {
  const n = A.length
  if (n === 0 || n > 6) throw new Error('Use a matrix between 1 and 6 rows.')
  if (A.some((r) => r.length !== n)) throw new Error('The matrix must be square.')
  const scale = Math.max(...A.flat().map(Math.abs), 1e-300)
  for (let i = 0; i < n; i++)
    for (let j = i + 1; j < n; j++)
      if (Math.abs(A[i][j] - A[j][i]) > 1e-12 * scale) throw new Error('The matrix is not symmetric.')
  return eigenSymmetric(A)
}

// Fourier coefficients on [-L, L] with Simpson's rule (1000 intervals).
// a0 = (1/(2L)) ∫ f;  a_n = (1/L) ∫ f cos(n pi x / L);  b_n = (1/L) ∫ f sin(n pi x / L)
export function fourierCoefficients({ f, L, nMax = 5, intervals = 1000 }) {
  const integrate = (g) => {
    const N = intervals % 2 === 0 ? intervals : intervals + 1
    const h = (2 * L) / N
    let sum = g(-L) + g(L)
    for (let i = 1; i < N; i++) sum += g(-L + i * h) * (i % 2 === 1 ? 4 : 2)
    return (sum * h) / 3
  }
  const a0 = integrate(f) / (2 * L)
  const a = []
  const b = []
  for (let n = 1; n <= nMax; n++) {
    const k = (n * Math.PI) / L
    a.push(integrate((x) => f(x) * Math.cos(k * x)) / L)
    b.push(integrate((x) => f(x) * Math.sin(k * x)) / L)
  }
  return { a0, a, b }
}

// Partial sum S_N(x) = a0 + sum_{n<=N} (a_n cos(n pi x / L) + b_n sin(n pi x / L)), with a0 as defined above.
export function fourierPartialSum({ a0, a, b, L, x }) {
  let s = a0
  for (let n = 1; n <= a.length; n++) {
    const k = (n * Math.PI * x) / L
    s += a[n - 1] * Math.cos(k) + b[n - 1] * Math.sin(k)
  }
  return s
}

// Least-squares straight line y = a + b x and R^2.
export function fitLine({ xs, ys }) {
  const n = xs.length
  const sx = xs.reduce((s, v) => s + v, 0)
  const sy = ys.reduce((s, v) => s + v, 0)
  const sxx = xs.reduce((s, v) => s + v * v, 0)
  const sxy = xs.reduce((s, v, i) => s + v * ys[i], 0)
  const b = (n * sxy - sx * sy) / (n * sxx - sx * sx)
  const a = (sy - b * sx) / n
  const ybar = sy / n
  const ssTot = ys.reduce((s, v) => s + (v - ybar) ** 2, 0)
  const ssRes = ys.reduce((s, v, i) => s + (v - a - b * xs[i]) ** 2, 0)
  return { a, b, r2: ssTot === 0 ? 1 : 1 - ssRes / ssTot }
}

// Least-squares quadratic y = a + b x + c x^2 via the normal equations.
export function fitQuadratic({ xs, ys }) {
  const S = (p) => xs.reduce((s, v) => s + v ** p, 0)
  const T = (p) => xs.reduce((s, v, i) => s + v ** p * ys[i], 0)
  const M = [
    [xs.length, S(1), S(2)],
    [S(1), S(2), S(3)],
    [S(2), S(3), S(4)],
  ]
  const [a, b, c] = solve(M, [T(0), T(1), T(2)])
  const ybar = T(0) / xs.length
  const ssTot = ys.reduce((s, v) => s + (v - ybar) ** 2, 0)
  const ssRes = ys.reduce((s, v, i) => s + (v - a - b * xs[i] - c * xs[i] ** 2) ** 2, 0)
  return { a, b, c, r2: ssTot === 0 ? 1 : 1 - ssRes / ssTot }
}

// Weibull reliability, pdf, failure fraction and mean life.
// R(t) = exp(-(t/eta)^beta);  f(t) = (beta/eta) (t/eta)^(beta-1) exp(-(t/eta)^beta);  MTTF = eta Γ(1 + 1/beta)
export function weibull({ beta, eta, t }) {
  const z = (t / eta) ** beta
  const R = Math.exp(-z)
  const pdf = (beta / eta) * (t / eta) ** (beta - 1) * Math.exp(-z)
  return { R, F: 1 - R, pdf, MTTF: eta * gamma(1 + 1 / beta) }
}

// Time at which the reliability falls to R: t = eta (-ln R)^(1/beta).
export function weibullTimeAt({ beta, eta, R }) {
  return eta * (-Math.log(R)) ** (1 / beta)
}
