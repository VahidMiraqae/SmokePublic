// Extra Chapter 1 problems (Meriam & Kraige, Dynamics). Numbers from the book's Problem Answers.
import { P } from '../p.js'

const car = {
  view: { xMin: -1, xMax: 11, yMin: -2, yMax: 5 },
  axes: false,
  lines: [{ from: [0, -0.6], to: [10, -0.6], width: 2, color: '#334155' }],
  shapes: [{ points: [[1, 0], [9, 0], [9, 1.6], [6.5, 1.6], [5.5, 2.8], [3, 2.8], [2, 1.6], [1, 1.6]], fill: '#fde68a' }],
  circles: [{ cx: 3, cy: 0, r: 0.6 }, { cx: 7.2, cy: 0, r: 0.6 }],
  labels: [{ text: 'm = 1500 kg', x: 5, y: 0.8 }],
}

export const problems = [
  { ...P(1, '2a', 'Weight of a 1500-kg car (newtons)',
    ['A car has a mass of 1500 kg. Use g = 9.81 m/s\u00B2.'],
    'Determine the weight of the car in newtons.',
    14720, 150, 'N', 'W',
    'W = m g.'), diagram: car },
  { ...P(1, '2b', 'Weight of a 1500-kg car (pounds)',
    ['A car has a mass of 1500 kg. Convert the weight to U.S. units (1 lb = 4.448 N).'],
    'Determine the weight of the car in pounds.',
    3310, 35, 'lb', 'W',
    'Find W = m g in newtons, then divide by 4.448 N/lb.'), diagram: car },
  { ...P(1, '2c', 'Mass of a 1500-kg car in slugs',
    ['A car has a mass of 1500 kg (1 slug = 14.594 kg).'],
    'Convert the mass of the car to slugs.',
    102.8, 1, 'slug', 'm',
    'Divide the mass in kg by 14.594 kg per slug.'), diagram: car },
  { ...P(1, '4a', 'Average mass of an apple',
    ['The weight of one dozen apples is 5 lb.'],
    'Determine the average mass of one apple in kilograms.',
    0.1888, 0.002, 'kg', 'm',
    'Weight of one apple = 5/12 lb; convert to newtons (4.448 N/lb) and divide by g = 9.81 m/s\u00B2.') },
  { ...P(1, '4b', 'Average weight of an apple in newtons',
    ['The weight of one dozen apples is 5 lb.'],
    'Determine the average weight of one apple in newtons.',
    1.853, 0.02, 'N', 'W',
    'W = (5/12) lb \u00D7 4.448 N/lb.') },
]
