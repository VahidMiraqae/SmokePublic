import { pol } from '../../meriam/diagrams/helpers.js'

// d7-104: disk wobbling; normal axis precesses on a 5 deg cone (exaggerated to 20 for visibility).
export const animated = {
  'd7-104': {
    params: [{ key: 'ph', label: 'wobble phase', min: 0, max: 360, value: 0, step: 1, unit: '\u00B0' }],
    build: ({ ph }) => {
      const n = pol(0, 0, 4, 90 + 20 * Math.cos((ph * Math.PI) / 180))
      const u = [-n[1] / 4, n[0] / 4]
      const pts = [pol(0, 0, 6, 0), pol(0, 0, 6, 0)].length ? [[-6 * u[0], -6 * u[1]], [6 * u[0], 6 * u[1]], [5 * u[0] + 0.6 * n[0] / 4, 5 * u[1] + 0.6 * n[1] / 4], [-5 * u[0] + 0.6 * n[0] / 4, -5 * u[1] + 0.6 * n[1] / 4]] : []
      return {
        view: { xMin: -8, xMax: 8, yMin: -6, yMax: 7 }, axes: false,
        shapes: [{ points: pts, fill: '#fde68a' }],
        lines: [{ from: [0, 0], to: n, width: 2, color: '#1d4ed8' }],
        labels: [{ text: 'spin axis', x: n[0] + 1.5, y: n[1] + 0.5 }],
      }
    },
  },
}
