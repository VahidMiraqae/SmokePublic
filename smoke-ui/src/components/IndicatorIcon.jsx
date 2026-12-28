import { useLayoutEffect, useRef, useState } from 'react'

// How one indicator looks, wherever it is drawn: the dock (TopBarStrip.jsx) and the top bar (TopBar.jsx).
// Shapes and colours match the indicator model in TopBarStore.cs.

const SHAPES = {
  Circle: 'M 7,0 A 7,7 0 1 1 7,14 A 7,7 0 1 1 7,0 Z',
  Triangle: 'M 7,1 L 13,13 L 1,13 Z',
  Square: 'M 1,1 L 13,1 L 13,13 L 1,13 Z',
  Diamond: 'M 7,0 L 14,7 L 7,14 L 0,7 Z',
  Hexagon: 'M 7,0 L 13,3.5 L 13,10.5 L 7,14 L 1,10.5 L 1,3.5 Z',
  Arrow: 'M 5,0 L 9,0 L 9,6 L 13,6 L 7,14 L 1,6 L 5,6 Z',
}

const COLORS = {
  Ok: '#22C55E',
  Warn: '#F59E0B',
  Alert: '#EF4444',
  Neutral: '#6B7280',
  Info: '#60A5FA',
}

// Progress is drawn as 5 dots, each standing for 20%. Dot 0 is the bottom one and lights first.
// A dot is either off (grey) or on. An on dot's colour follows where progress sits inside its 20%:
// green above 2/3 of the way through, yellow from 1/3 to 2/3, red below 1/3.
const DOTS = 5
const DOT_R = 1.5
const DOT_PITCH = 4.5
const DOT_CX = 23
const DOT_OFF = '#374151'
const DOT_COLORS = { green: '#22C55E', yellow: '#F59E0B', red: '#EF4444' }

const dotColor = (within) => (within > 2 / 3 ? DOT_COLORS.green : within >= 1 / 3 ? DOT_COLORS.yellow : DOT_COLORS.red)

function ProgressDots({ progress }) {
  // The stack of dots is centred in the 22px icon row.
  const stack = (DOTS - 1) * DOT_PITCH + 2 * DOT_R
  const top = (22 - stack) / 2
  const segment = 100 / DOTS
  return (
    <g>
      {Array.from({ length: DOTS }, (_, i) => {
        const cy = top + DOT_R + (DOTS - 1 - i) * DOT_PITCH
        const start = i * segment
        const on = progress > start
        const within = Math.min(1, (progress - start) / segment)
        return (
          <circle key={i} cx={DOT_CX} cy={cy} r={DOT_R}
            fill={on ? dotColor(within) : DOT_OFF} />
        )
      })}
    </g>
  )
}

// A glyph is the icon path when set, otherwise the shape. An icon is cropped to its own outline,
// so artwork drawn with padding fills its box and matches the height of the progress bar.
// A line icon (iconStroke set) is stroked with round ends, and its box is padded by half the stroke so nothing is cut off.
function Glyph({ item, color, size, x = 0, y = 0 }) {
  const pathRef = useRef(null)
  const [viewBox, setViewBox] = useState('0 0 24 24')
  const stroke = item.iconStroke ?? 0

  useLayoutEffect(() => {
    if (!item.icon) return
    const box = pathRef.current?.getBBox()
    if (!box || box.width <= 0 || box.height <= 0) return
    const pad = stroke / 2
    setViewBox(`${box.x - pad} ${box.y - pad} ${box.width + 2 * pad} ${box.height + 2 * pad}`)
  }, [item.icon, stroke])

  const paint = stroke > 0
    ? { fill: 'none', stroke: color, strokeWidth: stroke, strokeLinecap: 'round', strokeLinejoin: 'round' }
    : { fill: color }

  return (
    <svg x={x} y={y} width={size} height={size} viewBox={item.icon ? viewBox : '0 0 14 14'} aria-hidden="true">
      <path ref={pathRef} d={item.icon || SHAPES[item.shape] || SHAPES.Arrow} {...paint} />
    </svg>
  )
}

// What an indicator says on hover.
export function indicatorTitle(item) {
  return [item.label, item.detail, typeof item.progress === 'number' ? `${progressOf(item)}%` : null].filter(Boolean).join('\n')
}

const progressOf = (item) => Math.min(100, Math.max(0, item.progress))

export default function IndicatorIcon({ item, vertical = false }) {
  const color = item.tint ?? COLORS[item.severity] ?? COLORS.Info
  return item.value ? (
    <span className="tbs-value" style={{ color }}>{vertical && item.initials ? item.initials : item.value}</span>
  ) : typeof item.progress === 'number' ? (
    <svg width="27" height="22" viewBox="0 0 27 22" overflow="visible" aria-hidden="true">
      <Glyph item={item} color={color} size={17} x={0} y={2.5} />
      <ProgressDots progress={progressOf(item)} />
    </svg>
  ) : item.badge ? (
    // Icon with a count badge: a small circle at the top right, the number inside it.
    <svg width="22" height="22" viewBox="0 0 22 22" overflow="visible" aria-hidden="true">
      <Glyph item={item} color={color} size={17} x={0} y={5} />
      <circle cx="17" cy="5" r="7" fill="#FC6D26" />
      <text x="17" y="5.4" textAnchor="middle" dominantBaseline="central" fontSize="10.5" fontWeight="700" fill="#000">{item.badge}</text>
    </svg>
  ) : (
    <Glyph item={item} color={color} size={item.icon ? 17 : 13} />
  )
}
