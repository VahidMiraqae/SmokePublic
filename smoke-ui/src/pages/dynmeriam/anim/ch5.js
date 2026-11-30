// Animated diagrams for Dynamic Meriam chapter 5 (rotation about a fixed axis).
import { pol, arrowFrom } from '../../meriam/diagrams/helpers.js'

const DEG = 180 / Math.PI
const tParam = (max, value = 0) => ({ key: 't', label: 't', min: 0, max, value, step: 0.01, unit: ' s' })

// A wheel at (cx, cy), radius r, turned by th radians; spoke + marked rim point.
const wheel = (cx, cy, r, th, label) => {
  const q = pol(cx, cy, r, th * DEG)
  return {
    circles: [{ cx, cy, r, fill: '#e2e8f0' }],
    lines: [{ from: [cx, cy], to: q, width: 2, color: '#334155' }],
    dots: [{ x: q[0], y: q[1], r: 4, label, color: '#b91c1c' }],
  }
}

// Single wheel driven by theta(t), omega(t); shows readouts.
const single = ({ tMax, theta, omega, unitLabel = 'rad' }) => ({
  params: [tParam(tMax)],
  build: ({ t }) => {
    const w = wheel(0, 0, 3, theta(t), 'A')
    const th = theta(t)
    return {
      view: { xMin: -5, xMax: 5, yMin: -5.5, yMax: 5 },
      axes: false,
      ...w,
      labels: [
        { text: '\u03B8 = ' + th.toFixed(2) + ' ' + unitLabel, x: 0, y: -4.2 },
        { text: '\u03C9 = ' + omega(t).toFixed(2) + ' rad/s', x: 0, y: 4.4 },
      ],
    }
  },
})

// Rim point of a disk (r = 0.2 m) with velocity arrow, angle from theta(t).
const rim = ({ tMax, theta, omega, tValue }) => ({
  params: [tParam(tMax, tValue)],
  build: ({ t }) => {
    const r = 0.2
    const th = theta(t)
    const a = th * DEG
    const w = omega(t)
    const A = pol(0, 0, r, a)
    return {
      view: { xMin: -0.6, xMax: 0.6, yMin: -0.5, yMax: 0.5 },
      axes: false,
      circles: [{ cx: 0, cy: 0, r, fill: '#e2e8f0' }],
      lines: [{ from: [0, 0], to: A, width: 2, color: '#334155' },
        { from: [0, 0], to: [0.3, 0], width: 1, dashed: true, color: '#94a3b8' }],
      dots: [{ x: A[0], y: A[1], r: 4, label: 'A', color: '#b91c1c' }],
      arrows: [arrowFrom(A, a + 90, Math.abs(w) * r * 0.5, 'v', '#1d4ed8')],
      labels: [
        { text: '\u03B8 = ' + th.toFixed(2) + ' rad', x: 0, y: -0.38 },
        { text: '\u03C9 = ' + w.toFixed(2) + ' rad/s', x: 0, y: 0.42 },
        { text: 'O', x: -0.04, y: -0.04 },
      ],
    }
  },
})

// Motor A (75 mm) belt-driving drum B (200 mm), mm units.
const belt = (tMax) => ({
  params: [tParam(tMax)],
  build: ({ t }) => {
    const thA = (3600 * 2 * Math.PI / 60 / 8 / 2) * t * t
    const thB = thA * 75 / 200
    const cB = 330
    const A = wheel(0, 0, 75, thA, 'A')
    const B = wheel(cB, 0, 200, thB, 'B')
    return {
      view: { xMin: -120, xMax: 570, yMin: -260, yMax: 260 },
      axes: false,
      circles: [...A.circles, ...B.circles],
      lines: [...A.lines, ...B.lines,
        { from: [0, 75], to: [cB, 200], width: 2, color: '#92400e' },
        { from: [0, -75], to: [cB, -200], width: 2, color: '#92400e' }],
      dots: [...A.dots, ...B.dots],
      labels: [
        { text: 'N_A = ' + (thA / (2 * Math.PI)).toFixed(1) + ' rev', x: 0, y: -110 },
        { text: 'N_B = ' + (thB / (2 * Math.PI)).toFixed(1) + ' rev', x: cB, y: -235 },
      ],
    }
  },
})

const gear = single({ tMax: 3, theta: (t) => 12 * t - t ** 3, omega: (t) => 12 - 3 * t * t })
const slow = single({
  tMax: 3, theta: (t) => 10 * Math.log(1 + 1.2 * t), omega: (t) => 12 / (1 + 1.2 * t),
})

// Turntable r = 16 in., block at P.
const turntable = {
  params: [tParam(3)],
  build: ({ t }) => {
    const th = t * t
    const P_ = pol(0, 0, 4, th * DEG)
    return {
      view: { xMin: -5.5, xMax: 5.5, yMin: -5.5, yMax: 5.5 },
      axes: false,
      circles: [{ cx: 0, cy: 0, r: 5, fill: '#e2e8f0' }],
      lines: [{ from: [0, 0], to: P_, width: 1, color: '#334155' }],
      shapes: [{ points: [[P_[0] - 0.3, P_[1] - 0.3], [P_[0] + 0.3, P_[1] - 0.3], [P_[0] + 0.3, P_[1] + 0.3], [P_[0] - 0.3, P_[1] + 0.3]], fill: '#fde68a' }],
      arrows: [arrowFrom(P_, th * DEG + 90, 0.5 * 2 * t * 1.3 + 0.01, 'a_t', '#b91c1c'),
        arrowFrom(P_, th * DEG + 180, 0.15 * (2 * t) ** 2 + 0.01, 'a_n', '#1d4ed8')],
      labels: [{ text: '\u03B8 = ' + th.toFixed(2) + ' rad', x: 0, y: -4.8 }, { text: 'O', x: -0.3, y: 0.3 }],
    }
  },
}

export const animated = {
  'd5-4': gear,
  'd5-4b': gear,
  'd5-9': slow,
  'd5-9b': slow,
  'd5-11': turntable,
  'd5-11b': turntable,
  'd5-17': belt(8),
  'd5-17b': belt(8),
  'd5-17c': belt(8),
  'd5-18': rim({ tMax: 1.5, tValue: 1, theta: (t) => 0.1 * t + t * t, omega: (t) => 0.1 + 2 * t }),
  'd5-19': rim({ tMax: 2.5, tValue: 2, theta: (t) => 0.1 * t + t ** 3 / 3, omega: (t) => 0.1 + t * t }),
}
