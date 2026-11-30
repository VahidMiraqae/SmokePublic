import { P } from '../p.js'

export const problems = [
  { ...P(6, 35, 'Bearing force on a bar started by a torque',
    ['The 30-in. slender bar weighs 20 lb and is mounted on a vertical shaft at O, 12 in. from one end and 18 in. from the other.',
     'A torque M = 100 lb-in. is applied to the bar through its shaft.'],
    'Calculate the horizontal force R on the bearing as the bar starts to rotate.',
    3.57, 0.05, 'lb', 'R',
    'alpha = M/I_O with I_O = m L^2/12 + m d^2 (d = 3 in.); R = m d alpha (normal to the bar).'),
    diagram: { view: { xMin: -20, xMax: 20, yMin: -8, yMax: 8 }, axes: false,
      lines: [{ from: [-12, 0], to: [18, 0], width: 5, color: '#334155' }, { from: [-12, -5], to: [-12, -3], color: '#94a3b8' }],
      dots: [[0, 0]], labels: [{ text: 'O', x: 0, y: -2 }, { text: '12 in.', x: -6, y: 2 }, { text: '18 in.', x: 9, y: 2 }, { text: 'M = 100 lb-in.', x: 0, y: 6 }] } },
  { ...P(6, 26, 'Tire friction needed for 4g braking of a race car',
    ['A Formula One car travels at 300 km/h when the driver brakes; the maximum deceleration is 4g with front and rear tires on the verge of slipping.',
     'Car and driver: 690 kg. Horizontal drag 4 kN through G. Downforce 13 kN (35% over the front wheels, 40% over the rear, the rest at G).'],
    'Determine the necessary coefficient of friction between tires and road.',
    1.167, 0.012, '', '\u03BC',
    'Total normal force N = mg + 13 kN; friction F = m(4g) - 4 kN (drag helps); \u03BC = F/N.'),
    diagram: { view: { xMin: -4, xMax: 4, yMin: -1, yMax: 3 }, axes: false,
      lines: [{ from: [-4, 0], to: [4, 0], width: 2, color: '#334155' }],
      shapes: [{ points: [[-2.4, 0.4], [2.4, 0.4], [2.2, 1.2], [-1, 1.2], [-1.4, 1.8], [-2.4, 1.2]], fill: '#fde68a' }],
      arrows: [{ from: [-1.5, 0.9], to: [-3.3, 0.9], label: 'a = 4g', color: '#b91c1c' }],
      labels: [{ text: 'm = 690 kg, 300 km/h', x: 0, y: 2.5 }] } },
]
