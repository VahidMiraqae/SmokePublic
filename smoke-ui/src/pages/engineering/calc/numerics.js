// Numerical calculus: derivative, definite integral, root finding, ODE solver.
// Plain JS functions of one variable, so they run without a symbolic engine.

// Central-difference derivative with a relative step.
export function derivative(f, x, h) {
  const step = h ?? Math.max(1e-6, 1e-6 * Math.abs(x))
  return (f(x + step) - f(x - step)) / (2 * step)
}

// Composite Simpson's rule on [a, b] with n intervals (n is rounded up to even).
export function simpson(f, a, b, n = 1000) {
  const N = n % 2 === 0 ? n : n + 1
  const h = (b - a) / N
  let sum = f(a) + f(b)
  for (let i = 1; i < N; i++) {
    sum += f(a + i * h) * (i % 2 === 1 ? 4 : 2)
  }
  return (sum * h) / 3
}

// Bisection on [a, b], which must bracket a sign change. Returns the root and the
// number of iterations, or throws when there is no sign change.
export function bisection(f, a, b, tol = 1e-10, maxIter = 200) {
  let fa = f(a)
  const fb = f(b)
  if (!Number.isFinite(fa) || !Number.isFinite(fb)) throw new Error('Function is not defined on the interval')
  if (fa * fb > 0) throw new Error('f(a) and f(b) must have opposite signs')
  let lo = a
  let hi = b
  for (let i = 1; i <= maxIter; i++) {
    const mid = (lo + hi) / 2
    const fm = f(mid)
    if (fm === 0 || (hi - lo) / 2 < tol) return { root: mid, iterations: i }
    if (fa * fm < 0) {
      hi = mid
    } else {
      lo = mid
      fa = fm
    }
  }
  return { root: (lo + hi) / 2, iterations: maxIter }
}

// Classical fourth-order Runge-Kutta for y' = f(t, y), from t0 with y0 to t1 in n steps.
// Returns arrays of t and y, including both ends.
export function rk4(f, t0, y0, t1, n = 200) {
  const h = (t1 - t0) / n
  const ts = [t0]
  const ys = [y0]
  let t = t0
  let y = y0
  for (let i = 0; i < n; i++) {
    const k1 = f(t, y)
    const k2 = f(t + h / 2, y + (h * k1) / 2)
    const k3 = f(t + h / 2, y + (h * k2) / 2)
    const k4 = f(t + h, y + h * k3)
    y += (h * (k1 + 2 * k2 + 2 * k3 + k4)) / 6
    t += h
    ts.push(t)
    ys.push(y)
  }
  return { t: ts, y: ys }
}
