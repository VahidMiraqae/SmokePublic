import { useEffect, useLayoutEffect, useRef, useState } from 'react'

// Icon-only top bar, drawn inside the WPF top bar window (WebView2 at /topbar).
// The host pushes the indicator list; a click sends the key back to the host.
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

const RANK = { Alert: 4, Warn: 3, Ok: 2, Info: 1, Neutral: 0 }
const MAX_VISIBLE = 8

const post = (message) => window.chrome?.webview?.postMessage(message)

const STYLE = `
  html, body { margin: 0; overflow: hidden; background: #111827; }
  .tbs { display: inline-flex; align-items: center; height: 24px; padding: 0 4px; box-sizing: border-box;
    background: #111827; color: #fff; font: 12px 'Segoe UI', sans-serif; user-select: none; cursor: move; }
  .tbs-icon { all: unset; cursor: pointer; width: 24px; height: 24px; margin: 0 1px; display: flex;
    align-items: center; justify-content: center; }
  .tbs-icon:focus-visible { outline: 1px solid #60A5FA; }
  .tbs-more { margin-left: 4px; font-size: 11px; }
  .tbs-grip { display: flex; margin-right: 4px; opacity: 0.6; }
  @keyframes tbs-fade { 0%, 100% { opacity: 1 } 50% { opacity: 0.2 } }
`

function Icon({ item }) {
  const color = COLORS[item.severity] ?? COLORS.Info
  const motion = item.motion === 'Blink'
    ? 'tbs-fade 1s ease-in-out infinite'
    : item.motion === 'Pulse' ? 'tbs-fade 1.6s ease-in-out 10' : undefined
  const title = item.detail ? `${item.label}\n${item.detail}` : item.label

  return (
    <button type="button" className="tbs-icon" title={title} style={{ animation: motion }}
      onClick={() => post({ type: 'icon', key: item.key })}>
      {item.icon
        ? <svg width="22" height="22" viewBox="0 0 24 24" aria-hidden="true"><path d={item.icon} fill={color} /></svg>
        : <svg width="14" height="14" viewBox="0 0 14 14" aria-hidden="true"><path d={SHAPES[item.shape] ?? SHAPES.Arrow} fill={color} /></svg>}
    </button>
  )
}

export default function TopBarStrip() {
  const [items, setItems] = useState([])
  const ref = useRef(null)

  useEffect(() => {
    const onMessage = (e) => {
      if (e.data?.type === 'indicators') setItems(e.data.items)
    }
    window.chrome?.webview?.addEventListener('message', onMessage)
    // Ask the host for the indicators now that the listener exists. The host's first push can arrive earlier and be lost.
    post({ type: 'ready' })
    return () => window.chrome?.webview?.removeEventListener('message', onMessage)
  }, [])

  // The host sizes the window to the strip, so report the strip's width whenever it changes.
  useLayoutEffect(() => {
    const el = ref.current
    if (!el) return undefined
    const report = () => post({ type: 'size', width: el.getBoundingClientRect().width })
    report()
    const observer = new ResizeObserver(report)
    observer.observe(el)
    return () => observer.disconnect()
  }, [])

  const sorted = [...items].sort((a, b) => (RANK[b.severity] ?? 0) - (RANK[a.severity] ?? 0))
  const shown = sorted.slice(0, MAX_VISIBLE)
  const hidden = sorted.slice(MAX_VISIBLE)

  return (
    <div ref={ref} className="tbs"
      onMouseDown={(e) => { if (e.button === 0 && !e.target.closest('.tbs-icon')) post({ type: 'drag' }) }}
      onContextMenu={(e) => { e.preventDefault(); post({ type: 'menu' }) }}>
      <style>{STYLE}</style>
      <span className="tbs-grip" title="Drag to move" aria-hidden="true">
        <svg width="6" height="14" viewBox="0 0 6 14">
          <g fill="#9CA3AF">
            <circle cx="1.5" cy="2" r="1.2" /><circle cx="4.5" cy="2" r="1.2" />
            <circle cx="1.5" cy="7" r="1.2" /><circle cx="4.5" cy="7" r="1.2" />
            <circle cx="1.5" cy="12" r="1.2" /><circle cx="4.5" cy="12" r="1.2" />
          </g>
        </svg>
      </span>
      {shown.map((item) => (
        // A new key restarts the motion when the owner sends an update (updatedAt changes) on a moving icon.
        <Icon key={`${item.key}:${item.motion === 'Steady' ? '' : item.updatedAt}`} item={item} />
      ))}
      {hidden.length > 0 && (
        <span className="tbs-more" title={hidden.map((i) => i.label).join('\n')}>+{hidden.length}</span>
      )}
    </div>
  )
}
