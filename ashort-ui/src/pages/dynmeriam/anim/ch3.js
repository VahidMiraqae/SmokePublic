// Animated diagrams for the extra Chapter 3 problems (id -> { params, build }).
import { blockOnIncline } from '../../meriam/diagrams/helpers.js'

const G = '#334155'
const tP = (max, value = 0, step = 0.01) => ({ key: 't', label: 't', min: 0, max, value, step, unit: ' s' })
const box = (x, y, w, h) => [[x, y], [x + w, y], [x + w, y + h], [x, y + h]]
const wheels = (x, w, r) => [{ cx: x + w * 0.2, cy: r, r, fill: '#1f2937' }, { cx: x + w * 0.8, cy: r, r, fill: '#1f2937' }]

export const animated = {
  // Truck + trailer from rest, a = 0.667 m/s^2.
  'd3-4': {
    params: [tP(6)],
    build: ({ t }) => {
      const x = 0.5 * 0.667 * t * t
      return {
        view: { xMin: -2, xMax: 32, yMin: -1.5, yMax: 7 }, axes: false,
        lines: [{ from: [-2, 0], to: [32, 0], width: 2, color: G }, { from: [x + 8, 1.6], to: [x + 10, 1.6], width: 3, color: '#b91c1c' }],
        shapes: [{ points: box(x, 0.6, 8, 3), fill: '#bfdbfe' }, { points: box(x + 10, 0.6, 5, 2.4), fill: '#fde68a' }],
        circles: [...wheels(x, 8, 0.6), ...wheels(x + 10, 5, 0.6)],
        arrows: [{ from: [x + 15, 4.8], to: [x + 18.5, 4.8], label: 'a', color: '#1d4ed8' }],
        labels: [{ text: '20 Mg', x: x + 4, y: 2.1 }, { text: '10 Mg', x: x + 12.5, y: 1.8 }, { text: 'x = ' + x.toFixed(1) + ' m', x: 16, y: 6.3 }],
      }
    },
  },
  // Car braking from 100 km/h in 50 m: a = 7.716 m/s^2, stops at t = 3.6 s.
  'd3-6': {
    params: [tP(4)],
    build: ({ t }) => {
      const ts = Math.min(t, 3.6)
      const x = 27.78 * ts - 0.5 * 7.716 * ts * ts
      const v = 27.78 - 7.716 * ts
      return {
        view: { xMin: -6, xMax: 62, yMin: -3, yMax: 8 }, axes: false,
        lines: [{ from: [-6, 0], to: [62, 0], width: 2, color: G }, { from: [0, -1], to: [0, 4], dashed: true, color: '#94a3b8' }, { from: [50, -1], to: [50, 4], dashed: true, color: '#94a3b8' }],
        shapes: [{ points: box(x - 4.5, 0.6, 4.5, 1.6), fill: '#bfdbfe' }],
        circles: wheels(x - 4.5, 4.5, 0.6),
        labels: [{ text: 'v = ' + (v * 3.6).toFixed(0) + ' km/h', x: 25, y: 6 }, { text: '50 m', x: 25, y: -1.8 }],
      }
    },
  },
  // Skier on 40-degree slope: a = 6.01 m/s^2 down slope.
  'd3-7': {
    params: [tP(2.58)],
    build: ({ t }) => {
      const s = 23 - 0.5 * 6.009 * t * t
      const b = blockOnIncline(40, s, 1.2, 1.8)
      return {
        view: { xMin: -2, xMax: 22, yMin: -2, yMax: 17 }, axes: false,
        lines: [{ from: [0, 0], to: [23 * 0.766, 23 * 0.643], width: 3, color: G }, { from: [0, 0], to: [20, 0], color: '#94a3b8' }],
        shapes: [{ points: b.pts, fill: '#fde68a' }],
        arrows: [{ from: b.center, to: [b.center[0] - 4 * b.u[0], b.center[1] - 4 * b.u[1]], label: 'a', color: '#1d4ed8' }],
        labels: [{ text: '40\u00B0', x: 3, y: 1 }, { text: 'd = ' + (23 - s).toFixed(1) + ' m', x: 16, y: 14 }],
      }
    },
  },
  // Jet takeoff roll uphill, a = 2.314 m/s^2, reaches 220 km/h at t = 26.4 s.
  'd3-9': {
    params: [tP(26.4, 0, 0.1)],
    build: ({ t }) => {
      const x = 0.5 * 2.314 * t * t
      return {
        view: { xMin: -60, xMax: 900, yMin: -40, yMax: 60 }, axes: false,
        lines: [{ from: [-60, 0], to: [900, 0], width: 3, color: G }, { from: [807, -12], to: [807, 25], dashed: true, color: '#b91c1c' }],
        shapes: [{ points: [[x, 3], [x + 45, 3], [x + 52, 9], [x + 45, 14], [x, 14]], fill: '#bfdbfe' }],
        labels: [{ text: 'v = ' + (2.314 * t * 3.6).toFixed(0) + ' km/h', x: 400, y: 40 }, { text: 's = 807 m', x: 807, y: -22 }],
      }
    },
  },
  // Truck decelerating at mu_s g with crate on bed: a = 2.943 m/s^2, stops at 6.61 s.
  'd3-19': {
    params: [tP(6.61, 0, 0.01)],
    build: ({ t }) => {
      const x = 19.44 * t - 0.5 * 2.943 * t * t
      return {
        view: { xMin: -10, xMax: 76, yMin: -3, yMax: 9 }, axes: false,
        lines: [{ from: [-10, 0], to: [76, 0], width: 2, color: G }, { from: [64.2, -1], to: [64.2, 4], dashed: true, color: '#94a3b8' }],
        shapes: [{ points: box(x - 9, 0.9, 9, 0.5), fill: '#94a3b8' }, { points: box(x - 12, 0.9, 3, 3), fill: '#bfdbfe' }, { points: box(x - 7, 1.4, 1.8, 1.8), fill: '#fca5a5' }],
        circles: [{ cx: x - 10.5, cy: 0.6, r: 0.6, fill: '#1f2937' }, { cx: x - 2, cy: 0.6, r: 0.6, fill: '#1f2937' }],
        labels: [{ text: 'v = ' + (19.44 - 2.943 * t).toFixed(1) + ' m/s', x: 30, y: 7 }],
      }
    },
  },
  // Spring-restrained cylinder: x(t) = 50 (1 - cos 10t) mm, figure units = mm.
  'd3-29': {
    params: [tP(0.63)],
    build: ({ t }) => {
      const x = 50 * (1 - Math.cos(10 * t))
      const left = 120 + x
      return {
        view: { xMin: -20, xMax: 330, yMin: -60, yMax: 100 }, axes: false,
        ground: [{ from: [0, -10], to: [0, 60], side: 'above' }],
        lines: [{ from: [0, 0], to: [320, 0], width: 2, color: G }, { from: [120, -5], to: [120, 60], dashed: true, color: '#94a3b8' }],
        springs: [{ from: [0, 25], to: [left, 25], coils: 8 }],
        shapes: [{ points: box(left, 0, 60, 50), fill: '#fde68a' }],
        arrows: [{ from: [left + 60, 25], to: [left + 110, 25], label: '10 N', color: '#b91c1c' }],
        labels: [{ text: '2 kg', x: left + 30, y: 25 }, { text: 'x = ' + x.toFixed(0) + ' mm', x: 160, y: 80 }, { text: '200 N/m', x: 50, y: 50 }],
      }
    },
  },
  // Ball with quadratic drag, numerically integrated (Euler, dt = 1 ms), figure units = m.
  'd3-31': {
    params: [tP(3.6)],
    build: ({ t }) => {
      let y = 0, v = 50
      for (let s = 0; s < t - 1e-9; s += 0.001) {
        v += (-9.81 - (0.002 / 0.15) * v * Math.abs(v)) * 0.001
        y += v * 0.001
      }
      return {
        view: { xMin: -30, xMax: 60, yMin: -10, yMax: 140 }, axes: false,
        lines: [{ from: [-20, 0], to: [20, 0], width: 3, color: G }, { from: [-20, 55.5], to: [20, 55.5], dashed: true, color: '#b91c1c' }, { from: [-20, 127.4], to: [20, 127.4], dashed: true, color: '#94a3b8' }],
        circles: [{ cx: 0, cy: Math.max(y, 0) + 2, r: 2, fill: '#1d4ed8' }],
        arrows: [{ from: [10, Math.max(y, 0) + 2], to: [10, Math.max(y, 0) + 2 + Math.max(Math.min(v, 50), -50) * 0.3], label: 'v', color: '#1d4ed8' }],
        labels: [{ text: 'h = ' + Math.max(y, 0).toFixed(1) + ' m', x: 38, y: Math.max(y, 0) + 2 }, { text: 'with drag 55.5 m', x: 38, y: 62 }, { text: 'no drag 127.4 m', x: 38, y: 134 }],
      }
    },
  },
}
