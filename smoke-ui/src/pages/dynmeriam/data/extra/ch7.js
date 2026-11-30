import { P } from '../p.js'

export const problems = [
  { ...P(7, 104, 'Wobble period of a thrown disk',
    ['A boy throws a thin circular disk (like a Frisbee) with a spin rate of 300 rev/min.',
     'The plane of the disk is seen to wobble through a total angle of 10\u00B0.'],
    'Calculate the period \u03C4 of the wobble (retrograde precession).',
    0.0996, 0.0015, 's', '\u03C4',
    'Torque-free motion: \u03C8\u0307 = I_z p/((I_t) cos\u03B8)\u00B7 with I_z = 2 I_t for a thin disk, \u03B8 = 5\u00B0; \u03C4 = 2\u03C0/\u03C8\u0307.'),
    diagram: { view: { xMin: -8, xMax: 8, yMin: -5, yMax: 6 }, axes: false,
      shapes: [{ points: [[-6, -0.9], [-3, -1.5], [3, 0.5], [6, 0.9], [3, 1.5], [-3, -0.5]].slice(0, 0).concat([[-6, -1], [0, -2], [6, 1], [0, 2]]), fill: '#fde68a' }],
      arrows: [{ from: [0, 0], to: [-0.8, 4], label: 'axis', color: '#1d4ed8' }],
      labels: [{ text: '300 rev/min, wobble 10\u00B0', x: 0, y: -4 }] } },
]
