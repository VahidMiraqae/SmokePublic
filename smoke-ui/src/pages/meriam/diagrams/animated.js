// Animated diagram catalogue: problem id -> { params, build } for <AnimatedScene/>.
// build(p) is a PURE function of the slider values and returns PlateCanvas scene data
// (same primitives as diagrams.js). Use helpers.js for geometry. See DIAGRAMS.md.
import { pol, arrowFrom } from './helpers.js'

const D = Math.PI / 180
const RED = '#b91c1c'
const BLUE = '#1d4ed8'
const theta = (value, min, max) => ({ key: 'th', label: '\u03B8', min, max, value, step: 0.5, unit: '\u00B0' })

export const animated = {
  // Hinged bar held by a cable to a wall point C.
  '5-1': {
    params: [theta(30, 5, 80)],
    build: ({ th }) => {
      const L = 2.4
      const B = pol(0, 0, L, th)
      const M = pol(0, 0, L / 2, th)
      return {
        view: { xMin: -0.5, xMax: 3, yMin: -0.85, yMax: 2.8 },
        axes: false,
        solids: [{ type: 'polygon', points: [[-0.1, 0], [-0.1, 2.25], [0, 2.25], [0, 0]] }],
        lines: [
          { from: [0, 0], to: B, width: 6, color: '#0f172a' },
          { from: B, to: [0, 2.0], width: 2, color: '#0f766e' },
        ],
        arrows: [arrowFrom(M, 270, 0.8, 'W = 300 N', RED)],
        dots: [{ x: 0, y: 0, label: 'A' }, { x: B[0], y: B[1], label: 'B' }, { x: 0, y: 2.0, label: 'C' }],
        arcs: [{ cx: 0, cy: 0, r: 0.6, fromDeg: 0, toDeg: th, label: Math.round(th) + '\u00B0' }],
      }
    },
  },
  // Toggle: slider A, fixed pin C, vertical force F at B.
  '5-2': {
    params: [theta(30, 10, 70)],
    build: ({ th }) => {
      const L = 0.6
      const C = [1.0392, 0]
      const dx = L * Math.cos(th * D)
      const B = [C[0] - dx, L * Math.sin(th * D)]
      const A = [C[0] - 2 * dx, 0]
      return {
        view: { xMin: -0.55, xMax: 1.45, yMin: -0.55, yMax: 0.78 },
        axes: false,
        solids: [{ type: 'polygon', points: [[A[0] - 0.06, -0.055], [A[0] + 0.06, -0.055], [A[0] + 0.06, 0.055], [A[0] - 0.06, 0.055]] }],
        lines: [
          { from: [-0.45, 0], to: [1.35, 0], width: 3, color: '#334155' },
          { from: A, to: B, width: 5, color: '#0f172a' },
          { from: B, to: C, width: 5, color: '#0f172a' },
        ],
        arrows: [
          { from: [A[0] - 0.4, 0], to: [A[0] - 0.09, 0], label: 'P', color: BLUE },
          arrowFrom(B, 270, 0.6, 'F = 600 N', RED),
        ],
        dots: [{ x: A[0], y: 0, label: 'A' }, { x: B[0], y: B[1], label: 'B' }, { x: C[0], y: 0, label: 'C' }],
        arcs: [{ cx: C[0], cy: 0, r: 0.2, fromDeg: 180 - th, toDeg: 180, label: Math.round(th) + '\u00B0' }],
      }
    },
  },
  // Slider crank: crank OA = 0.6, link AB = 0.9, force on B along the line.
  '5-7': {
    params: [{ key: 'th', label: '\u03B8', min: 0, max: 360, value: 40, step: 1, unit: '\u00B0' }],
    build: ({ th }) => {
      const a = 0.6
      const b = 0.9
      const A = pol(0, 0, a, th)
      const xB = A[0] + Math.sqrt(b * b - A[1] * A[1])
      return {
        view: { xMin: -0.9, xMax: 1.9, yMin: -0.9, yMax: 0.9 },
        axes: false,
        lines: [
          { from: [-0.1, 0], to: [1.7, 0], width: 1, color: '#94a3b8', dashed: true },
          { from: [0, 0], to: A, width: 5, color: '#0f172a' },
          { from: A, to: [xB, 0], width: 4, color: '#334155' },
        ],
        circles: [{ cx: xB, cy: 0, r: 0.06, fill: '#fde68a' }],
        arrows: [arrowFrom([xB, 0], 180, 0.5, '500 N', RED)],
        dots: [{ x: 0, y: 0, label: 'O' }, { x: A[0], y: A[1], label: 'A' }, { x: xB, y: 0, label: 'B' }],
        arcs: [{ cx: 0, cy: 0, r: 0.2, fromDeg: 0, toDeg: Math.max(th, 0.1), label: Math.round(th) + '\u00B0' }],
      }
    },
  },
  // Ladder on smooth floor and wall, held by horizontal force P at the foot.
  '5-3': {
    params: [theta(60, 20, 85)],
    build: ({ th }) => {
      const L = 4
      const foot = [L * Math.cos(th * D), 0]
      const top = [0, L * Math.sin(th * D)]
      const mid = [foot[0] / 2, top[1] / 2]
      return {
        view: { xMin: -1, xMax: 5, yMin: -0.8, yMax: 4.5 },
        axes: false,
        ground: [{ from: [-0.5, 0], to: [4.8, 0] }, { from: [0, -0.1], to: [0, 4.2], side: 'above' }],
        lines: [{ from: foot, to: top, width: 6, color: '#0f172a' }],
        arrows: [arrowFrom(mid, 270, 0.9, 'W = 300 N', RED), arrowFrom([foot[0] + 0.9, 0.12], 180, 0.9, 'P', BLUE)],
        arcs: [{ cx: foot[0], cy: 0, r: 0.8, fromDeg: 180 - th, toDeg: 180, label: Math.round(th) + '\u00B0' }],
      }
    },
  },
}
