// Diagram catalogue: problem id -> <PlateCanvas/> scene data. Merged into the
// problems by chapters.js. See AGENTS.md "Diagram framework" for the primitives.
import { pol, rect, arcPts, polyline, arrowTo, arrowFrom, blockOnIncline, rectWithCap } from '../diagrams/helpers.js'

const D = Math.PI / 180
const RED = '#b91c1c'
const BLUE = '#2563eb'
const GREEN = '#059669'

// ---- 5-6 geometry: rod in a smooth bowl ----
const bowl = (() => {
  const r = 0.5
  const L = 1.2
  const c = (L / 2 + Math.sqrt((L * L) / 4 + 32 * r * r)) / (8 * r)
  const th = Math.acos(c) / D
  const B = [r, 0]
  const A = [r - 2 * r * c * c, -2 * r * c * Math.sin(th * D)]
  return { r, L, th, A, B, tip: pol(A[0], A[1], L, th) }
})()

// ---- 5-7 geometry: slider crank ----
const crank = (() => {
  const a = 0.6
  const b = 0.9
  const t = 40 * D
  const A = [a * Math.cos(t), a * Math.sin(t)]
  const B = [A[0] + Math.sqrt(b * b - A[1] * A[1]), 0]
  return { A, B }
})()

const inc4 = blockOnIncline(30, 2, 1.4, 0.8)
const lad7 = (() => {
  const t = 65 * D
  const foot = [4 * Math.cos(t), 0]
  const at = (s) => [foot[0] - s * Math.cos(t), s * Math.sin(t)]
  return { foot, at }
})()
const inc8 = (() => {
  const x0 = 1.2
  const y0 = (6 - x0) * Math.tan(25 * D)
  return { c: [x0 + 0.7 * Math.sin(25 * D), y0 + 0.7 * Math.cos(25 * D)] }
})()

export const diagrams = {
  // ---------------- Chapter 1 ----------------
  '1-9': {
    view: { xMin: -0.5, xMax: 6, yMin: -0.5, yMax: 4 },
    lines: [
      { from: [3, 0], to: [3, 2], dashed: true, color: '#94a3b8', width: 1 },
      { from: [0, 2], to: [3, 2], dashed: true, color: '#94a3b8', width: 1 },
    ],
    arrows: [arrowFrom([3, 2], 30, 2, 'F = 400 N', RED)],
    arcs: [{ cx: 3, cy: 2, r: 0.7, fromDeg: 0, toDeg: 30, label: '30\u00B0' }],
    dots: [{ x: 0, y: 0, label: 'O' }, { x: 3, y: 2 }],
    labels: [{ text: '3 m', x: 1.5, y: -0.25 }, { text: '2 m', x: 3.4, y: 1 }],
  },
  '1-10': {
    view: { xMin: -0.3, xMax: 3, yMin: -0.3, yMax: 2.3 },
    lines: [
      { from: [1.2, 0], to: [1.2, 0.5], dashed: true, color: '#94a3b8', width: 1 },
      { from: [0, 0.5], to: [1.2, 0.5], dashed: true, color: '#94a3b8', width: 1 },
    ],
    arrows: [{ from: [1.2, 0.5], to: [1.2 + 0.72, 0.5 + 0.96], label: 'F = 600 N', color: RED }],
    dots: [{ x: 0, y: 0, label: 'O' }, { x: 1.2, y: 0.5 }],
    labels: [{ text: '1.2 m', x: 0.6, y: -0.15 }, { text: '0.5 m', x: 1.6, y: 0.25 }, { text: '3', x: 2.45, y: 1.0 }, { text: '4', x: 2.0, y: 1.9 }],
  },

  // ---------------- Chapter 2 ----------------
  '2-7': {
    axes: false,
    view: { xMin: -6.5, xMax: 4, yMin: -2.8, yMax: 3.8 },
    ground: [{ from: [-6, 3.2], to: [3.5, 3.2], side: 'above' }],
    lines: [
      { from: [0, 0], to: [-3.2 / Math.tan(30 * D), 3.2], width: 3 },
      { from: [0, 0], to: [3.2 / Math.tan(50 * D), 3.2], width: 3 },
    ],
    arrows: [arrowFrom([0, 0], 270, 2.2, 'W = 800 N', RED)],
    arcs: [
      { cx: 0, cy: 0, r: 1.3, fromDeg: 150, toDeg: 180, label: '30\u00B0' },
      { cx: 0, cy: 0, r: 1.3, fromDeg: 0, toDeg: 50, label: '50\u00B0' },
    ],
    dots: [{ x: 0, y: 0, r: 5 }],
    labels: [{ text: 'T1', x: -2.6, y: 1.9, bold: true }, { text: 'T2', x: 1.4, y: 2.2, bold: true }],
  },
  '2-8': {
    axes: false,
    view: { xMin: -1, xMax: 7, yMin: -0.8, yMax: 4 },
    shapes: [{ points: [[0, 0], [6, 0], [0, 6 * Math.tan(25 * D)]], fill: '#e2e8f0' }],
    circles: [{ cx: inc8.c[0], cy: inc8.c[1], r: 0.7, fill: '#fde68a' }],
    ground: [{ from: [-0.8, 0], to: [6.6, 0] }, { from: [0, -0.1], to: [0, 3.8], side: 'above' }],
    lines: [{ from: [0, inc8.c[1]], to: inc8.c, width: 2.5, color: GREEN }],
    arrows: [arrowFrom(inc8.c, 270, 1.4, 'W = 500 N', RED)],
    arcs: [{ cx: 6, cy: 0, r: 1.2, fromDeg: 155, toDeg: 180, label: '25\u00B0' }],
    labels: [{ text: 'cable', x: 0.75, y: inc8.c[1] + 0.25, color: GREEN }],
  },
  '2-9': {
    axes: false,
    view: { xMin: -1, xMax: 7, yMin: -1.2, yMax: 4.2 },
    lines: [{ from: [0, 0], to: [6, 0], width: 7 }],
    supports: [{ type: 'pin', x: 0, y: 0 }, { type: 'roller', x: 6, y: 0 }],
    arrows: [arrowTo([2, 0.1], 270, 1.3, '900 N', RED), arrowTo([4.5, 0.1], 270, 1.3, '1200 N', RED)],
    dims: [
      { from: [0, 0], to: [2, 0], offset: 2.0, text: '2 m' },
      { from: [0, 0], to: [4.5, 0], offset: 2.7, text: '4.5 m' },
      { from: [0, 0], to: [6, 0], offset: 3.4, text: '6 m' },
    ],
    labels: [{ text: 'A', x: -0.4, y: 0.4, bold: true }, { text: 'B', x: 6.4, y: 0.4, bold: true }],
  },
  '2-10': {
    axes: false,
    view: { xMin: -1, xMax: 4, yMin: -1.8, yMax: 2.8 },
    ground: [{ from: [0, -1], to: [0, 2.6], side: 'above' }],
    lines: [
      { from: [0, 0], to: [3, 0], width: 7 },
      { from: [3, 0], to: [0, 3 * Math.tan(35 * D)], width: 2.5, color: GREEN },
    ],
    arrows: [arrowTo([3, -0.05], 270, 1.2, '500 N', RED), arrowTo([1.5, -0.05], 270, 1, '300 N', RED)],
    arcs: [{ cx: 3, cy: 0, r: 0.9, fromDeg: 145, toDeg: 180, label: '35\u00B0' }],
    dots: [{ x: 0, y: 0, r: 5, label: 'A' }, { x: 3, y: 0, r: 4, label: 'B' }],
    dims: [{ from: [0, 0], to: [3, 0], offset: -1.5, text: '3 m' }],
  },

  // ---------------- Chapter 3 ----------------
  '3-2': {
    view: { xMin: -20, xMax: 125, yMin: -25, yMax: 115 },
    axes: true,
    solids: [{ type: 'polygon', points: [[0, 0], [100, 0], [100, 20], [20, 20], [20, 100], [0, 100]] }],
    dims: [
      { from: [0, 0], to: [100, 0], offset: -14, text: '100' },
      { from: [0, 0], to: [0, 100], offset: -14, text: '100' },
    ],
    labels: [{ text: '20', x: 60, y: 28 }, { text: '20', x: 30, y: 60 }],
  },
  '3-3': {
    view: { xMin: -90, xMax: 90, yMin: -25, yMax: 160 },
    solids: [{ type: 'polygon', points: rectWithCap(60, 80, 60) }],
    dims: [{ from: [-60, 0], to: [60, 0], offset: -14, text: '120' }, { from: [60, 0], to: [60, 80], offset: -14, text: '80' }],
    labels: [{ text: 'R60', x: 0, y: 105 }],
    dots: [{ x: 0, y: 0 }],
  },
  '3-4': {
    view: { xMin: -20, xMax: 140, yMin: -25, yMax: 110 },
    solids: [{ type: 'polygon', points: [[0, 0], [120, 0], [0, 90]] }],
    cutouts: [{ type: 'circle', cx: 30, cy: 25, r: 15 }],
    dims: [{ from: [0, 0], to: [120, 0], offset: -14, text: '120' }, { from: [0, 0], to: [0, 90], offset: -14, text: '90' }],
    labels: [{ text: 'R15', x: 30, y: 25 }],
  },
  '3-5': {
    view: { xMin: -20, xMax: 125, yMin: -20, yMax: 125 },
    solids: [{ type: 'polygon', points: [...arcPts(0, 0, 100, 0, 90), ...arcPts(0, 0, 40, 90, 0)] }],
    labels: [{ text: 'R100', x: 82, y: 72 }, { text: 'R40', x: 20, y: 20 }],
  },
  '3-6': {
    view: { xMin: -25, xMax: 235, yMin: -25, yMax: 145 },
    solids: [{ type: 'polygon', points: [[0, 0], [200, 0], ...Array.from({ length: 40 }, (_, i) => { const x = 200 - ((i + 1) * 200) / 40; return [x, (120 * x * x) / 40000] })] }],
    dims: [{ from: [0, 0], to: [200, 0], offset: -14, text: 'a = 200' }, { from: [200, 0], to: [200, 120], offset: -14, text: 'b = 120' }],
    labels: [{ text: 'y = b x\u00B2 / a\u00B2', x: 90, y: 100 }],
  },
  '3-7': {
    view: { xMin: -110, xMax: 110, yMin: -25, yMax: 230 },
    solids: [{ type: 'polygon', points: rectWithCap(80, 120, 80) }],
    lines: [{ from: [-80, 120], to: [80, 120], dashed: true, color: '#64748b', width: 1 }],
    dims: [{ from: [80, 0], to: [80, 120], offset: -20, text: '120' }, { from: [-80, 0], to: [80, 0], offset: -14, text: '160' }],
    labels: [{ text: 'R80', x: 0, y: 160 }],
  },
  '3-8': {
    view: { xMin: -90, xMax: 90, yMin: -25, yMax: 275 },
    solids: [{ type: 'polygon', points: [[-60, 0], [60, 0], [60, 100], [0, 250], [-60, 100]] }],
    lines: [{ from: [-60, 100], to: [60, 100], dashed: true, color: '#64748b', width: 1 }],
    dims: [{ from: [60, 0], to: [60, 100], offset: -20, text: '100' }, { from: [60, 100], to: [0, 250], offset: -20, text: '' }, { from: [-60, 0], to: [60, 0], offset: -14, text: '120' }],
    labels: [{ text: 'h = 150', x: 0, y: 160 }],
  },
  '3-9': {
    view: { xMin: -75, xMax: 75, yMin: -25, yMax: 75 },
    lines: [...polyline(arcPts(0, 0, 50, 0, 180), { width: 3.5, color: '#334155' }), { from: [-50, 0], to: [50, 0], width: 3.5, color: '#334155' }],
    dims: [{ from: [-50, 0], to: [50, 0], offset: -14, text: '2R = 100' }],
    labels: [{ text: 'R = 50', x: 0, y: 25 }],
    dots: [{ x: 0, y: 0 }],
  },
  '3-10': {
    view: { xMin: -80, xMax: 80, yMin: -25, yMax: 115 },
    solids: [{ type: 'polygon', points: [[-10, 0], [10, 0], [10, 80], [60, 80], [60, 100], [-60, 100], [-60, 80], [-10, 80]] }],
    dims: [{ from: [-60, 100], to: [60, 100], offset: 10, text: '120' }, { from: [60, 0], to: [60, 80], offset: -14, text: '80' }, { from: [-10, 0], to: [10, 0], offset: -14, text: '20' }],
    labels: [{ text: '20', x: 72, y: 90 }],
  },

  // ---------------- Chapter 4 ----------------
  '4-4': {
    axes: false,
    view: { xMin: -1, xMax: 7, yMin: -0.8, yMax: 4.6 },
    shapes: [{ points: [[0, 0], [6, 0], [6, 6 * Math.tan(30 * D)]], fill: '#e2e8f0' }, { points: inc4.pts, fill: '#fde68a' }],
    ground: [{ from: [-0.5, 0], to: [6.5, 0] }],
    arrows: [arrowFrom(inc4.center, 270, 1.3, 'W', RED), arrowFrom(inc4.center, 30, 1.8, 'P', BLUE)],
    arcs: [{ cx: 0, cy: 0, r: 1.3, fromDeg: 0, toDeg: 30, label: '30\u00B0' }],
    labels: [{ text: '50 kg, \u03BCs = 0.4', x: 3.2, y: 3.3 }],
  },
  '4-5': {
    axes: false,
    view: { xMin: -3.2, xMax: 3.2, yMin: -4.6, yMax: 1.8 },
    circles: [{ cx: 0, cy: 0, r: 1, fill: '#e2e8f0' }],
    lines: [
      ...polyline(arcPts(0, 0, 1.04, 0, 180), { width: 3, color: '#92400e' }),
      { from: [-1.04, 0], to: [-1.04, -2.2], width: 3, color: '#92400e' },
      { from: [1.04, 0], to: [1.04, -2.2], width: 3, color: '#92400e' },
    ],
    shapes: [{ points: rect(-1.6, -3.4, 1.12, 1.2), fill: '#fde68a' }],
    arrows: [arrowFrom([1.04, -2.2], 270, 1.2, 'F = ?', BLUE)],
    dots: [{ x: 0, y: 0, r: 4 }],
    labels: [{ text: '500 N', x: -1.04, y: -2.8 }, { text: '\u03BCs = 0.3', x: 0, y: 0 }],
  },
  '4-6': {
    axes: false,
    view: { xMin: -1, xMax: 8, yMin: -1.2, yMax: 3.6 },
    ground: [{ from: [-0.5, 0], to: [7.5, 0] }],
    shapes: [{ points: rect(2, 0, 2, 1.2), fill: '#fde68a' }],
    arrows: [arrowFrom([4, 0.6], 25, 2.6, 'P', BLUE), arrowFrom([3, 0.6], 270, 1.3, 'W', RED)],
    arcs: [{ cx: 4, cy: 0.6, r: 1.1, fromDeg: 0, toDeg: 25, label: '25\u00B0' }],
    labels: [{ text: '60 kg, \u03BCs = 0.35', x: 3, y: 1.6 }],
  },
  '4-7': {
    axes: false,
    view: { xMin: -1.4, xMax: 4.4, yMin: -0.8, yMax: 4.8 },
    ground: [{ from: [-1, 0], to: [4, 0] }, { from: [0, 0], to: [0, 4.5], side: 'above' }],
    lines: [{ from: lad7.foot, to: lad7.at(4), width: 5, color: '#92400e' }],
    circles: [{ cx: lad7.at(3.7)[0] + 0.22, cy: lad7.at(3.7)[1] + 0.1, r: 0.2, fill: '#fecaca' }],
    arrows: [arrowFrom(lad7.at(2), 270, 1.2, '15 kg', RED), arrowFrom([lad7.at(3.7)[0] + 0.22, lad7.at(3.7)[1] - 0.1], 270, 1, '80 kg', RED)],
    arcs: [{ cx: lad7.foot[0], cy: 0, r: 0.9, fromDeg: 115, toDeg: 180, label: '65\u00B0' }],
    labels: [{ text: 'L = 4 m', x: lad7.at(1.4)[0] + 0.5, y: lad7.at(1.4)[1] + 0.2 }, { text: '\u03BCs = 0.4', x: 3, y: -0.5 }, { text: 'smooth', x: -0.7, y: 2.2 }],
  },
  '4-8': {
    axes: false,
    view: { xMin: -3, xMax: 5, yMin: -3.8, yMax: 1.6 },
    circles: [{ cx: 0, cy: 0, r: 0.6, fill: '#e2e8f0' }, { cx: 0, cy: 0, r: 0.72, fill: null, stroke: '#92400e', width: 3 }, { cx: 0, cy: 0, r: 0.84, fill: null, stroke: '#92400e', width: 3 }],
    lines: [{ from: [-0.84, 0], to: [-0.84, -2], width: 3, color: '#92400e' }, { from: [0.84, 0], to: [2.8, 0], width: 3, color: '#92400e' }],
    shapes: [{ points: rect(-1.5, -3.2, 1.3, 1.2), fill: '#fde68a' }],
    arrows: [{ from: [2.8, 0], to: [4.2, 0], label: '100 N', color: BLUE }],
    labels: [{ text: 'load = ?', x: -0.84, y: -2.6 }, { text: '2 turns', x: 0, y: 1.3 }],
  },
  '4-9': {
    axes: false,
    view: { xMin: -1.8, xMax: 2.4, yMin: -1.0, yMax: 2.4 },
    ground: [{ from: [-1.2, 0], to: [1.8, 0] }],
    shapes: [{ points: rect(0, 0, 0.6, 1.2), fill: '#fde68a' }],
    arrows: [arrowTo([0, 1.0], 0, 1.1, 'P', BLUE), arrowFrom([0.3, 0.6], 270, 0.8, 'W', RED)],
    dims: [{ from: [0.6, 0], to: [0.6, 1.2], offset: -0.5, text: '1.2 m' }, { from: [0, 1.2], to: [0.6, 1.2], offset: 0.4, text: '0.6 m' }],
    labels: [{ text: 'P at 1.0 m', x: -0.8, y: 1.3 }, { text: '\u03BCs = 0.5', x: 1.2, y: -0.4 }],
  },
  '4-10': {
    axes: false,
    view: { xMin: -2, xMax: 2.4, yMin: -0.5, yMax: 4.4 },
    ground: [{ from: [-1.2, 0], to: [1.2, 0] }],
    shapes: [{ points: rect(-0.2, 0.5, 0.4, 2.4), fill: '#cbd5e1' }, { points: rect(-1, 0, 2, 0.5), fill: '#e2e8f0' }],
    lines: [0.8, 1.2, 1.6, 2.0, 2.4].map((y) => ({ from: [-0.2, y], to: [0.2, y + 0.2], width: 1.5, color: '#475569' })),
    arrows: [arrowTo([0, 3.0], 270, 1.0, 'W = 8 kN', RED)],
    arcs: [{ cx: 0, cy: 2.4, r: 0.8, fromDeg: 30, toDeg: 300, moment: true, color: BLUE, label: 'M' }],
    dims: [{ from: [-0.2, 2.0], to: [0.2, 2.0], offset: -0.0, text: '' }],
    labels: [{ text: 'r = 20 mm, lead 6 mm', x: 1.2, y: 1.6 }],
  },

  // ---------------- Chapter 5 ----------------
  '5-3': {
    axes: false,
    view: { xMin: -1, xMax: 5, yMin: -0.8, yMax: 4.4 },
    ground: [{ from: [-0.5, 0], to: [4.5, 0] }, { from: [0, 0], to: [0, 4.0], side: 'above' }],
    lines: [{ from: [2, 0], to: [0, 4 * Math.sin(60 * D)], width: 5, color: '#92400e' }],
    arrows: [arrowFrom([4.3, 0.1], 180, 1.6, 'P', BLUE), arrowFrom([1, 4 * Math.sin(60 * D) / 2], 270, 1.1, 'W = 300 N', RED)],
    arcs: [{ cx: 2, cy: 0, r: 0.8, fromDeg: 120, toDeg: 180, label: '60\u00B0' }],
    dots: [{ x: 2, y: 0, label: 'A' }, { x: 0, y: 4 * Math.sin(60 * D), label: 'B' }],
  },
  '5-4': {
    axes: false,
    view: { xMin: -1.6, xMax: 3.4, yMin: -1.4, yMax: 2.2 },
    ground: [{ from: [0.3, -0.45], to: [1.5, -0.45] }],
    lines: [
      ...polyline([[0, 0], [0.906, 0.423], [1.813, 0], [0.906, -0.423], [0, 0]], { width: 3.5 }),
      { from: [0.2, 0.423], to: [1.6, 0.423], width: 4, color: '#334155' },
      { from: [0.3, -0.423], to: [1.5, -0.423], width: 4, color: '#334155' },
    ],
    arrows: [arrowTo([0.906, 0.45], 270, 0.9, 'W = 2000 N', RED), arrowFrom([-1.3, 0], 0, 1.2, 'P', BLUE), arrowFrom([3.1, 0], 180, 1.2, 'P', BLUE)],
    arcs: [{ cx: 0, cy: 0, r: 0.5, fromDeg: 0, toDeg: 25, label: '25\u00B0' }],
    dots: [{ x: 0, y: 0 }, { x: 1.813, y: 0 }, { x: 0.906, y: 0.423 }, { x: 0.906, y: -0.423 }],
    labels: [{ text: 'L', x: 0.35, y: 0.38 }],
  },
  '5-5': {
    axes: false,
    view: { xMin: -1, xMax: 2.2, yMin: -0.7, yMax: 1.4 },
    ground: [{ from: [1.6, -0.2], to: [1.6, 1.1], side: 'below' }],
    lines: [{ from: [0, 0], to: [0, 0.8], width: 6, color: '#92400e' }],
    springs: [{ from: [0, 0.8], to: [1.6, 0.8], label: 'k = 500 N/m' }],
    supports: [{ type: 'pin', x: 0, y: 0 }],
    arrows: [arrowFrom([0, 0.4], 270, 0.45, 'W', RED)],
    dims: [{ from: [0, 0], to: [0, 0.8], offset: 0.35, text: 'L = 0.8 m' }],
  },
  '5-6': {
    axes: false,
    view: { xMin: -0.9, xMax: 1.2, yMin: -0.8, yMax: 0.9 },
    lines: [
      ...polyline(arcPts(0, 0, bowl.r, 180, 360), { width: 3.5, color: '#334155' }),
      { from: [-0.8, 0], to: [-0.5, 0], width: 3.5, color: '#334155' },
      { from: [0.5, 0], to: [0.8, 0], width: 3.5, color: '#334155' },
      { from: bowl.A, to: bowl.tip, width: 5, color: '#92400e' },
    ],
    dots: [{ x: bowl.A[0], y: bowl.A[1], label: 'A' }, { x: bowl.B[0], y: 0, label: 'B' }],
    arcs: [{ cx: bowl.A[0], cy: bowl.A[1], r: 0.35, fromDeg: 0, toDeg: bowl.th, label: '\u03B8' }],
    labels: [{ text: 'r = 0.5 m', x: -0.45, y: -0.55 }, { text: 'L = 1.2 m', x: 0.5, y: 0.5 }],
  },
  '5-7': {
    axes: false,
    view: { xMin: -0.6, xMax: 2.2, yMin: -0.6, yMax: 1 },
    ground: [{ from: [-0.2, -0.15], to: [2.0, -0.15] }],
    lines: [
      { from: [0, 0], to: crank.A, width: 5, color: '#92400e' },
      { from: crank.A, to: crank.B, width: 4, color: '#475569' },
      { from: [0, 0], to: [crank.B[0] + 0.35, 0], dashed: true, color: '#94a3b8', width: 1 },
    ],
    shapes: [{ points: rect(crank.B[0] - 0.12, -0.1, 0.24, 0.2), fill: '#fde68a' }],
    arrows: [arrowFrom([crank.B[0] + 0.15, 0], 0, 0.55, 'F = 500 N', BLUE)],
    arcs: [{ cx: 0, cy: 0, r: 0.3, fromDeg: 0, toDeg: 40, label: '40\u00B0' }, { cx: 0, cy: 0, r: 0.15, fromDeg: 30, toDeg: 320, moment: true, color: GREEN }],
    dots: [{ x: 0, y: 0, label: 'O' }, { x: crank.A[0], y: crank.A[1], label: 'A' }, { x: crank.B[0], y: 0, label: 'B' }],
    labels: [{ text: '0.6 m', x: 0.12, y: 0.4 }, { text: '0.9 m', x: 0.85, y: 0.35 }],
  },
  '5-8': {
    axes: false,
    view: { xMin: -0.6, xMax: 1, yMin: -0.9, yMax: 0.4 },
    ground: [{ from: [0, -0.5], to: [0, 0.4], side: 'above' }],
    lines: [
      { from: [0, 0], to: pol(0, 0, 0.5, -30), width: 4, color: '#334155' },
      { from: [0, 0], to: [0.8, 0], dashed: true, color: '#94a3b8', width: 1 },
    ],
    circles: [{ cx: pol(0, 0, 0.5, -30)[0], cy: pol(0, 0, 0.5, -30)[1], r: 0.06, fill: '#fde68a' }],
    arrows: [arrowFrom(pol(0, 0, 0.5, -30), 270, 0.4, 'W', RED)],
    arcs: [{ cx: 0, cy: 0, r: 0.22, fromDeg: 0, toDeg: -30, label: '\u03B8' }, { cx: 0, cy: 0, r: 0.1, fromDeg: 20, toDeg: 300, moment: true, color: '#7c3aed' }],
    labels: [{ text: 'torsional spring k', x: -0.3, y: 0.28, color: '#7c3aed' }, { text: 'L = 0.5 m, 10 kg', x: 0.55, y: -0.5 }],
  },
  '5-9': {
    axes: false,
    view: { xMin: -2, xMax: 2.4, yMin: -0.2, yMax: 4.6 },
    ground: [{ from: [-1.4, 4.1], to: [1.6, 4.1], side: 'above' }],
    circles: [-0.35, 0.35].flatMap((x) => [{ cx: x, cy: 3.5, r: 0.3, fill: '#e2e8f0' }, { cx: x, cy: 1.6, r: 0.3, fill: '#e2e8f0' }]),
    lines: [
      ...[-0.65, -0.05, 0.05, 0.65].map((x) => ({ from: [x, 1.6], to: [x, 3.5], width: 2.5, color: '#92400e' })),
      { from: [0.35, 3.8], to: [1.1, 3.8], width: 2.5, color: '#92400e' },
      { from: [1.1, 3.8], to: [1.1, 3.1], width: 2.5, color: '#92400e' },
      { from: [0, 4.1], to: [0, 3.8], width: 3 },
      { from: [0, 1.3], to: [0, 0.9], width: 3 },
    ],
    shapes: [{ points: rect(-0.7, 0.2, 1.4, 0.7), fill: '#fde68a' }],
    arrows: [arrowFrom([1.1, 3.1], 270, 0.8, 'P', BLUE), arrowFrom([0, 0.2], 270, 0.2, '', RED)],
    labels: [{ text: 'W = 1600 N', x: 0, y: 0.55 }],
  },
  '5-10': {
    axes: false,
    view: { xMin: -2, xMax: 5.2, yMin: -3, yMax: 2.6 },
    ground: [{ from: [3.3, -2.4], to: [4.7, -2.4] }],
    lines: [{ from: [-1, 0], to: [4, 0], width: 7 }],
    springs: [{ from: [4, 0], to: [4, -2.4], label: 'k = 2000 N/m' }],
    supports: [{ type: 'pin', x: 0, y: 0 }],
    arrows: [arrowTo([-1, 0.1], 270, 1.2, 'load', RED)],
    dims: [{ from: [-1, 0], to: [0, 0], offset: 0.5, text: '0.1 m' }, { from: [0, 0], to: [4, 0], offset: 0.5, text: '0.4 m' }],
  },
}
