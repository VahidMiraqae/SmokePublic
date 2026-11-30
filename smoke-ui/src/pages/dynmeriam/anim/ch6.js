import { pol } from '../../meriam/diagrams/helpers.js'

// d6-35: overhead view of the bar starting from rest with alpha = 23.0 rad/s^2 about O.
export const animated = {
  'd6-35': {
    params: [{ key: 't', label: 't', min: 0, max: 0.8, value: 0, step: 0.01, unit: ' s' }],
    build: ({ t }) => {
      const th = (0.5 * 23.0 * t * t * 180) / Math.PI
      const a = pol(0, 0, 12, th + 180), b = pol(0, 0, 18, th)
      return {
        view: { xMin: -22, xMax: 22, yMin: -22, yMax: 22 }, axes: false,
        lines: [{ from: a, to: b, width: 5, color: '#334155' }],
        dots: [[0, 0]],
        labels: [{ text: 'O', x: 2, y: -2 }, { text: '\u03B8 = ' + th.toFixed(0) + '\u00B0', x: 0, y: 20 }],
      }
    },
  },
}
