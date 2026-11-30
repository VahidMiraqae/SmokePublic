// Animated diagrams for extra Chapter 2 problems: id -> { params, build }.
import { arrowFrom } from '../../meriam/diagrams/helpers.js'

const RED = '#b91c1c'
const BLUE = '#1d4ed8'
const tParam = (max, value = 0) => ({ key: 't', label: 't', min: 0, max, value, step: 0.01, unit: ' s' })

// Block moving on a horizontal track; x(t) mapped to figure units by `k`, origin at x0.
const track = ({ xf, vf, af, tMax, xLen, unit, label }) => ({
  params: [tParam(tMax)],
  build: ({ t }) => {
    const k = 12 / xLen
    const x = xf(t) * k
    return {
      view: { xMin: -2, xMax: 15, yMin: -3, yMax: 5 },
      axes: false,
      lines: [{ from: [0, 0], to: [14, 0], width: 2, color: '#334155' },
        { from: [0, -0.4], to: [0, 0.4], width: 1, color: '#334155' }],
      shapes: [{ points: [[x - 0.8, 0], [x + 0.8, 0], [x + 0.8, 1.2], [x - 0.8, 1.2]], fill: '#fde68a' }],
      arrows: [
        arrowFrom([x, 2.2], vf(t) >= 0 ? 0 : 180, Math.min(3, Math.abs(vf(t)) * k * 0.3 + 0.05), 'v', RED),
        arrowFrom([x, 3.4], af(t) >= 0 ? 0 : 180, Math.min(3, Math.abs(af(t)) * k * 0.3 + 0.05), 'a', BLUE),
      ],
      labels: [
        { text: `${label} = ${xf(t).toFixed(1)} ${unit}`, x: 7, y: -1.4 },
        { text: `v = ${vf(t).toFixed(1)}   a = ${af(t).toFixed(1)}`, x: 7, y: -2.4 },
      ],
    }
  },
})

// Vertical flight of a ball thrown up from the base of a cliff (ft).
const cliff = (() => {
  const v0 = 80, g = 32.2, H = 50, tEnd = 4.24
  const y = (t) => v0 * t - 0.5 * g * t * t
  return {
    params: [tParam(tEnd)],
    build: ({ t }) => {
      const s = 0.1
      const yy = y(t) * s
      return {
        view: { xMin: -2, xMax: 10, yMin: -1, yMax: 11 },
        axes: false,
        lines: [{ from: [-1, 0], to: [4, 0], width: 2, color: '#334155' },
          { from: [4, 0], to: [4, H * s], width: 2, color: '#334155' },
          { from: [4, H * s], to: [9, H * s], width: 2, color: '#334155' }],
        dots: [{ x: 2, y: yy, r: 6, color: '#2563eb' }],
        arrows: [arrowFrom([2, yy], (v0 - g * t) >= 0 ? 90 : 270, Math.abs(v0 - g * t) * s * 0.3 + 0.05, 'v', RED)],
        labels: [{ text: 'A', x: 2, y: -0.6 }, { text: 'B', x: 6.5, y: H * s + 0.6 },
          { text: `y = ${y(t).toFixed(1)} ft`, x: 7, y: 2 }, { text: `v = ${(v0 - g * t).toFixed(1)} ft/s`, x: 7, y: 1 }],
      }
    },
  }
})()

// Police car vs speeder, x in m.
const police = (() => {
  const vA = 130 / 3.6, vP = 160 / 3.6, a = 6, t1 = vP / a
  const xA = (t) => vA * t
  const xP = (t) => (t < t1 ? 0.5 * a * t * t : 0.5 * a * t1 * t1 + vP * (t - t1))
  return {
    params: [tParam(24)],
    build: ({ t }) => {
      const k = 12 / 900
      const car = (x, fill) => ({ points: [[x * k - 0.9, 0.3], [x * k + 0.9, 0.3], [x * k + 0.9, 1.1], [x * k - 0.9, 1.1]], fill })
      return {
        view: { xMin: -2, xMax: 15, yMin: -3, yMax: 4 },
        axes: false,
        lines: [{ from: [0, 0], to: [14, 0], width: 2, color: '#334155' },
          { from: [xA(24) * k * 0 + 713 * k, -0.4], to: [713 * k, 0.4], width: 1, dashed: true, color: '#94a3b8' }],
        shapes: [car(xA(t), '#fecaca'), car(xP(t), '#bfdbfe')],
        labels: [{ text: 'A', x: xA(t) * k, y: 1.8 }, { text: 'P', x: xP(t) * k, y: 2.6 },
          { text: `gap A\u2212P = ${(xA(t) - xP(t)).toFixed(0)} m`, x: 7, y: -1.5 }, { text: 'overtake at 713 m', x: 713 * k, y: -0.9 }],
      }
    },
  }
})()

export const animated = {
  'd2-3': track({ xf: (t) => 2 * t + 2 * t ** 2.5, vf: (t) => 2 + 5 * t ** 1.5, af: (t) => 7.5 * Math.sqrt(t), tMax: 4, xLen: 72, unit: 'm', label: 's' }),
  'd2-14': track({ xf: (t) => 0.5 * 3.924 * t * t, vf: (t) => 3.924 * t, af: () => 3.924, tMax: 14.16, xLen: 393, unit: 'm', label: 's' }),
  'd2-17': track({ xf: (t) => 4 * t - 0.5 * 2.4525 * t * t, vf: (t) => 4 - 2.4525 * t, af: () => -2.4525, tMax: 3.26, xLen: 3.26, unit: 'm', label: 's' }),
  'd2-12b': cliff,
  'd2-22': police,
}
