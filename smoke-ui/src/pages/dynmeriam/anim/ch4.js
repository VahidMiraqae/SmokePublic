// Animated diagrams for the extra Chapter 4 problems (id -> { params, build }).
const G = '#334155'
const D = Math.PI / 180
const box = (x, y, w, h) => [[x, y], [x + w, y], [x + w, y + h], [x, y + h]]

export const animated = {
  // Billiard collision at t = 0; A moves up at 2 m/s before, then both leave.
  'd4-16': {
    params: [{ key: 't', label: 't (0 = impact)', min: -1, max: 1.5, value: 0, step: 0.01, unit: ' s' }],
    build: ({ t }) => {
      const vA = 1.015, vB = 1.556, r = 0.3
      const A = t < 0 ? [0, 2 * t] : [-vA * Math.sin(50 * D) * t, vA * Math.cos(50 * D) * t]
      const B = t < 0 ? [0, 0] : [vB * Math.sin(30 * D) * t, vB * Math.cos(30 * D) * t]
      return {
        view: { xMin: -2, xMax: 2.5, yMin: -2.5, yMax: 2.5 }, axes: false,
        circles: [{ cx: A[0], cy: A[1], r, fill: '#fde68a' }, { cx: B[0], cy: B[1], r, fill: '#fca5a5' }],
        lines: [{ from: [0, -2.3], to: [0, 2.3], dashed: true, color: '#94a3b8' }],
        labels: [{ text: 'A', x: A[0], y: A[1] }, { text: 'B', x: B[0], y: B[1] }, { text: t < 0 ? 'vA = 2 m/s' : 'vA = 1.015, vB = 1.556 m/s', x: 0, y: 2.3 }],
      }
    },
  },
  // Three cars couple at t = 0 (units ft, speeds in ft/s).
  'd4-18': {
    params: [{ key: 't', label: 't (0 = coupling)', min: -4, max: 8, value: -4, step: 0.05, unit: ' s' }],
    build: ({ t }) => {
      const vs = [2.933, 1.467, -2.2], x0 = [-10, 0, 10], vc = 0.521
      const x = x0.map((p, i) => (t < 0 ? p + vs[i] * t : p + vc * t))
      const col = ['#bfdbfe', '#fde68a', '#fca5a5']
      return {
        view: { xMin: -30, xMax: 50, yMin: -4, yMax: 8 }, axes: false,
        lines: [{ from: [-30, 0], to: [50, 0], width: 2, color: G }],
        shapes: x.map((p, i) => ({ points: box(p, 0.8, 10, 4), fill: col[i] })),
        labels: [{ text: 'A', x: x[0] + 5, y: 2.8 }, { text: 'B', x: x[1] + 5, y: 2.8 }, { text: 'C', x: x[2] + 5, y: 2.8 }, { text: t < 0 ? 'before impact' : 'v = 0.355 mi/hr', x: 10, y: 7 }],
      }
    },
  },
  // Flatcar recoils as the vehicle rolls s ft down the 5-degree ramp.
  'd4-25': {
    params: [{ key: 's', label: 's', min: 0, max: 40, value: 0, step: 0.5, unit: ' ft' }],
    build: ({ s }) => {
      const c = 0.2299 * s // flatcar moves right
      const A = [c + 55, 8], B = [c + 55 - 45 * Math.cos(5 * D), 8 - 45 * Math.sin(5 * D)]
      const px = A[0] - s * Math.cos(5 * D), py = A[1] - s * Math.sin(5 * D)
      return {
        view: { xMin: -20, xMax: 100, yMin: -4, yMax: 22 }, axes: false,
        lines: [{ from: [-20, 0], to: [100, 0], width: 2, color: G }, { from: B, to: A, width: 3, color: '#64748b' }],
        shapes: [{ points: box(c, 2, 60, 4), fill: '#cbd5e1' }, { points: [[c, 6], [c + 55, 6], [c + 55, 8], B[1] > 6 ? B : [B[0], B[1]]], fill: '#94a3b8' }],
        circles: [{ cx: px, cy: py + 2, r: 2, fill: '#fde68a' }],
        labels: [{ text: 'flatcar x = ' + c.toFixed(1) + ' ft', x: 40, y: 16 }, { text: 'A', x: A[0], y: A[1] + 2 }, { text: 'B', x: B[0], y: B[1] - 2 }],
      }
    },
  },
}
