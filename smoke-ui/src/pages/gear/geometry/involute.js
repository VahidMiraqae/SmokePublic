// Small involute math helpers. All angles in radians.

export const rad = (deg) => (deg * Math.PI) / 180
export const deg = (r) => (r * 180) / Math.PI

// Involute function: inv(t) = tan(t) - t
export const inv = (t) => Math.tan(t) - t

// Polar angle of the involute point at tangent-parameter t, measured from the
// involute's start point (the point on the base circle where the "string"
// leaves). The point itself is P(t) = rb*(cos t + t sin t, sin t - t cos t),
// radius rb*sqrt(1+t^2), pressure angle arccos(1/sqrt(1+t^2)).
export const thetaP = (t) =>
  Math.atan2(Math.sin(t) - t * Math.cos(t), Math.cos(t) + t * Math.sin(t))

// Solve inv(w) = target for w by Newton iteration.
export function solveInv(target, guess = 0.36) {
  let w = guess
  for (let i = 0; i < 60; i++) {
    const f = inv(w) - target
    const dw = f / (Math.tan(w) * Math.tan(w))
    w -= dw
    if (Math.abs(dw) < 1e-14) break
  }
  return w
}
