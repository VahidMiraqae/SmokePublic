// Animated diagrams for Dynamic Meriam: problem id -> { params, build } for <AnimatedScene/>.
// build(p) is pure in the slider values; see meriam/DIAGRAMS.md.
import { pol, arrowFrom, tracePlot } from '../meriam/diagrams/helpers.js'

const D = Math.PI / 180
const RED = '#b91c1c'
const BLUE = '#1d4ed8'
const tParam = (max, value = 0) => ({ key: 't', label: 't', min: 0, max, value, step: 0.01, unit: ' s' })

// Free vibration x(t) = x0 cos(wn t) + (v0/wn) sin(wn t); displacements in `unit`.
// Horizontal: figure units = inches, block rests at eq = 8 from the wall.
const horizontal = ({ wn, x0, v0, tMax, kLabel, massLabel }) => ({
  params: [tParam(tMax)],
  build: ({ t }) => {
    const x = (s) => x0 * Math.cos(wn * s) + (v0 / wn) * Math.sin(wn * s)
    const eq = 8
    const left = eq + x(t)
    const plot = tracePlot(x, tMax, t, { x0: 0, yc: -4.5, w: 13, scale: 1 })
    return {
      view: { xMin: -1, xMax: 15, yMin: -7.5, yMax: 4 },
      axes: false,
      ground: [{ from: [0, -1], to: [0, 4], side: 'above' }],
      lines: [{ from: [0, 0], to: [14, 0], width: 2, color: '#334155' }, ...plot.lines,
        { from: [eq, 0], to: [eq, 3.4], width: 1, dashed: true, color: '#94a3b8' }],
      springs: [{ from: [0, 1.5], to: [left, 1.5], coils: 7 }],
      shapes: [{ points: [[left, 0], [left + 4, 0], [left + 4, 3], [left, 3]], fill: '#fde68a' }],
      dots: plot.dots,
      labels: [
        { text: massLabel, x: left + 2, y: 1.5 },
        { text: kLabel, x: 3.5, y: 2.6 },
        { text: 'x = ' + x(t).toFixed(2) + ' in.', x: left + 2, y: 3.9 },
        { text: 'x(t)', x: 13.6, y: -4.5 },
      ],
      arrows: [arrowFrom([eq, -1], 0, 2, 'x', '#1f2937')],
    }
  },
})

// Vertical: figure units = mm, y measured downward from equilibrium, released at y0 from rest.
const vertical = ({ wn, y0, tMax, kLabel, massLabel }) => ({
  params: [tParam(tMax)],
  build: ({ t }) => {
    const y = (s) => y0 * Math.cos(wn * s)
    const top = -150 - y(t)
    const plot = tracePlot(y, tMax, t, { x0: 140, yc: -150, w: 150, scale: -1 })
    return {
      view: { xMin: -110, xMax: 320, yMin: -300, yMax: 20 },
      axes: false,
      lines: [{ from: [-60, 0], to: [60, 0], width: 5, color: '#334155' },
        { from: [-90, -150], to: [100, -150], width: 1, dashed: true, color: '#94a3b8' }, ...plot.lines],
      springs: [{ from: [0, 0], to: [0, top], coils: 8, amp: 9 }],
      shapes: [{ points: [[-40, top], [40, top], [40, top - 50], [-40, top - 50]], fill: '#fde68a' }],
      dots: plot.dots,
      labels: [
        { text: massLabel, x: 0, y: top - 25 },
        { text: kLabel, x: 28, y: top / 2 + 30 },
        { text: 'y = ' + y(t).toFixed(1) + ' mm', x: 215, y: -35 },
        { text: 'equilibrium', x: -60, y: -140 },
      ],
      arrows: [arrowFrom([-95, -150], 270, 50, 'y', '#1f2937')],
    }
  },
})

export const animated = {
  'd8-2': horizontal({ wn: 12, x0: 2, v0: 0, tMax: 1.05, kLabel: 'k = 24 lb/in', massLabel: '64.4 lb' }),
  'd8-3': horizontal({ wn: 12, x0: -2, v0: 7, tMax: 1.05, kLabel: 'k = 24 lb/in', massLabel: '64.4 lb' }),
  'd8-4': vertical({ wn: 7, y0: 100, tMax: 1.8, kLabel: 'k = 98 N/m', massLabel: '2 kg' }),
  'd8-5': vertical({ wn: 7, y0: 100, tMax: 3.6, kLabel: 'k = 98 N/m', massLabel: '2 kg' }),

  // Unbalanced disk: eccentricity drawn exaggerated; reactions rotate with the mass.
  'd7-69': {
    params: [{ key: 'ph', label: 'disk angle', min: 0, max: 360, value: 30, step: 1, unit: '\u00B0' }],
    build: ({ ph }) => {
      const c = Math.cos(ph * D)
      const F = 329
      const s = 0.18 // mm of arrow per N
      const m = [12 * c, 0]
      const T = [200, -150]
      const mt = pol(T[0], T[1], 55, ph)
      return {
        view: { xMin: -150, xMax: 300, yMin: -420, yMax: 60 },
        axes: false,
        lines: [
          { from: [0, 0], to: [0, -400], width: 6, color: '#c9a77c' },
          { from: [-100, 0], to: [100, 0], width: 10, color: '#8b98a6' },
          { from: [-20, -200], to: [20, -200], width: 8, color: '#334155' },
          { from: [-20, -350], to: [20, -350], width: 8, color: '#334155' },
          { from: T, to: mt, width: 1, dashed: true, color: '#64748b' },
          { from: [T[0] - 60, T[1]], to: [T[0] + 60, T[1]], width: 1, color: '#94a3b8' },
        ],
        circles: [{ cx: T[0], cy: T[1], r: 55, fill: '#e2e8f0' }, { cx: m[0], cy: 0, r: 7, fill: '#c9a77c' },
          { cx: mt[0], cy: mt[1], r: 7, fill: '#c9a77c' }],
        arrows: [
          arrowFrom([0, -200], c >= 0 ? 180 : 0, Math.max(Math.abs(1.75 * F * c * s), 1), 'R_A', RED),
          arrowFrom([0, -350], c >= 0 ? 0 : 180, Math.max(Math.abs(0.75 * F * c * s), 1), 'R_B', BLUE),
        ],
        dots: [{ x: 0, y: -200, label: 'A' }, { x: 0, y: -350, label: 'B' }],
        labels: [
          { text: 'R_A = ' + (-1.75 * F * c).toFixed(0) + ' N', x: 75, y: -180 },
          { text: 'top view', x: T[0], y: T[1] + 80 },
          { text: 'e exaggerated', x: 70, y: 25 },
        ],
      }
    },
  },
}
