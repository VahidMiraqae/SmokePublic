// Animated spring-mass oscillators for the extra ch8 problems (x = A cos(wn t), drawn in figure units).
import { tracePlot } from '../../meriam/diagrams/helpers.js'

const osc = (wn, tMax, kLabel, massLabel, A = 2) => ({
  params: [{ key: 't', label: 't', min: 0, max: tMax, value: 0, step: 0.005, unit: ' s' }],
  build: ({ t }) => {
    const x = (s) => A * Math.cos(wn * s)
    const left = 8 + x(t)
    const plot = tracePlot(x, tMax, t, { x0: 0, yc: -4.5, w: 13, scale: 1 })
    return {
      view: { xMin: -1, xMax: 15, yMin: -7.5, yMax: 4 }, axes: false,
      ground: [{ from: [0, -1], to: [0, 4], side: 'above' }],
      lines: [{ from: [0, 0], to: [14, 0], width: 2, color: '#334155' }, ...plot.lines],
      springs: [{ from: [0, 1.5], to: [left, 1.5], coils: 7 }],
      shapes: [{ points: [[left, 0], [left + 4, 0], [left + 4, 3], [left, 3]], fill: '#fde68a' }],
      dots: plot.dots,
      labels: [{ text: massLabel, x: left + 2, y: 1.5 }, { text: kLabel, x: 3.5, y: 2.6 }, { text: 'x(t)', x: 13.6, y: -4.5 }],
    }
  },
})

export const animated = {
  'd8-7': osc(60, 0.3, 'k, k', '100 kg'),
  'd8-8': osc(14.01, 1.3, '\u03B4st = 50 mm', '30 kg'),
  'd8-11': osc(8.367, 1.5, '4 \u00D7 17.5 kN/m', '1000 kg'),
  'd8-12': osc(18.85, 1, '3 springs', '4000 kg'),
  'd8-12b': osc(5.69, 2.2, '3 springs', '44 000 kg'),
  'd8-14': osc(8.38, 1.5, 'k = 600 N/m', '6 kg + m'),
  'd8-15': osc(21.5, 0.6, 'k = 3000 lb/in.', '2500 lb'),
  'd8-15b': osc(21.5, 0.6, 'k = 3000 lb/in.', '2500 lb'),
}
