import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { shortcutsApi } from '../api.js'
import { DOCK_KEYS, getDockDisplay, getDockIds, getDockItemDisplay, setDockItemDisplay } from '../lib/topbar.js'
import { kvRefresh } from '../lib/serverStore.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import ShortcutIcon from './ShortcutIcon.jsx'

// Icon-only top bar, drawn inside the WPF top bar window (WebView2 at /topbar).
// The host pushes the indicator list; a click sends the key back to the host.
// Shortcuts pinned to the dock are read from the backend by this page and run from here.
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
// What a dock shortcut can be set to show, in the order the strip's menu offers them.
const DISPLAY_MODES = [['name', 'Name'], ['icon', 'Icon'], ['both', 'Both']]

const post = (message) => window.chrome?.webview?.postMessage(message)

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

const STYLE = `
  html, body { margin: 0; overflow: hidden; background: #111827; }
  .tbs { display: flex; align-items: center; width: 100%; height: 29px; padding: 0 4px; box-sizing: border-box;
    background: #111827; color: #fff; font: 12px 'Segoe UI', sans-serif; user-select: none; cursor: move; }
  .tbs-row { display: inline-flex; align-items: center; height: 22px; flex: none; }
  .tbs-icon { all: unset; cursor: pointer; width: 22px; height: 22px; margin: 0 4px; display: flex;
    align-items: center; justify-content: center; }
  .tbs-icon:focus-visible { outline: 1px solid #60A5FA; }
  .tbs-more { margin-left: 4px; font-size: 11px; }
  .tbs-split { width: 1px; height: 16px; margin: 0 4px; background: #374151; flex: none; }
  .tbs-icon.tbs-shortcut { width: auto; padding: 0 5px; gap: 5px; }
  .tbs-name { font-size: 12px; line-height: 22px; white-space: nowrap; }
  .tbs-vertical .tbs-split { width: 16px; height: 1px; margin: 4px 0; }
  /* The question a shortcut asks is answered inside the strip: the window is 29px tall, so a dialog
     would not fit in it. The host sizes the window to the strip, so the field widens it as needed. */
  .tbs-ask { display: inline-flex; align-items: center; gap: 6px; padding: 0 4px; }
  .tbs-ask-label { font-size: 12px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 220px; }
  .tbs-ask input { width: 170px; font: 12px 'Segoe UI', sans-serif; color: #fff; background: #1F2937;
    border: 1px solid #374151; border-radius: 4px; padding: 2px 6px; outline: none; }
  .tbs-ask button { all: unset; cursor: pointer; font-size: 12px; color: #93C5FD; white-space: nowrap; }
  /* The display menu of one dock shortcut, drawn in the strip the same way its question is. */
  .tbs-menu { display: inline-flex; align-items: center; gap: 6px; padding: 0 4px; }
  .tbs-menu-opt { all: unset; cursor: pointer; font-size: 12px; color: #93C5FD; white-space: nowrap; padding: 0 4px; }
  .tbs-menu-opt.on { color: #fff; font-weight: 600; }
  .tbs-menu-opt:focus-visible { outline: 1px solid #60A5FA; }
  .tbs-error { font-size: 11px; color: #FCA5A5; white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
    max-width: 340px; padding: 0 6px; }
  .tbs-value { font-weight: 700; font-size: 13px; line-height: 22px; font-variant-numeric: tabular-nums; white-space: nowrap; }
  .tbs-grip { display: flex; margin-right: 4px; opacity: 0.6; }
  .tbs-row.tbs-vertical { flex-direction: column; height: auto; }
  .tbs-vertical .tbs-icon { margin: 4px 0; }
  .tbs-vertical .tbs-more { margin: 4px 0 0; }
  .tbs-vertical .tbs-grip { margin: 0 0 4px; height: 6px; width: 14px; justify-content: center; }
  .tbs-vertical .tbs-value { font-size: 16px; }
  .tbs-vertical .tbs-grip svg { transform: rotate(90deg); flex: none; }
  @keyframes tbs-fade { 0%, 100% { opacity: 1 } 50% { opacity: 0.2 } }
`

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

function Icon({ item, vertical }) {
  const color = item.tint ?? COLORS[item.severity] ?? COLORS.Info
  const motion = item.motion === 'Blink'
    ? 'tbs-fade 1s ease-in-out infinite'
    : item.motion === 'Pulse' ? 'tbs-fade 1.6s ease-in-out 10' : undefined
  const hasProgress = typeof item.progress === 'number'
  const progress = hasProgress ? Math.min(100, Math.max(0, item.progress)) : 0
  const title = [item.label, item.detail, hasProgress ? `${progress}%` : null].filter(Boolean).join('\n')

  return (
    // A text value (such as a turn name) takes the width its text needs; icons keep their fixed box.
    <button type="button" className="tbs-icon" title={title} style={{ animation: motion, width: item.value ? 'auto' : hasProgress ? 27 : undefined, padding: item.value ? (vertical ? '4px 0' : '0 4px') : undefined }}
      onClick={() => post({ type: 'icon', key: item.key })}
      // Right-clicking an icon asks the host for that icon's menu (hide it), instead of the bar's own menu.
      onContextMenu={(e) => { e.preventDefault(); e.stopPropagation(); post({ type: 'iconmenu', key: item.key }) }}>
      {item.value ? (
        <span className="tbs-value" style={{ color }}>{vertical && item.initials ? item.initials : item.value}</span>
      ) : hasProgress ? (
        <svg width="27" height="22" viewBox="0 0 27 22" overflow="visible" aria-hidden="true">
          <Glyph item={item} color={color} size={17} x={0} y={2.5} />
          <ProgressDots progress={progress} />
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
      )}
    </button>
  )
}

export default function TopBarStrip() {
  const [items, setItems] = useState([])
  const [vertical, setVertical] = useState(false)
  const [shortcuts, setShortcuts] = useState([])
  const [dockIds, setDockIds] = useState(getDockIds)
  const [display, setDisplay] = useState(getDockDisplay)
  const [itemDisplay, setItemDisplay] = useState(getDockItemDisplay)
  const [menuId, setMenuId] = useState(null) // the shortcut whose display menu is open
  const [asking, setAsking] = useState(null) // the shortcut waiting for its answer
  const [answer, setAnswer] = useState('')
  const [failure, setFailure] = useState('') // what the strip says when a run or an answer did not take
  const running = useRef(false) // blocks a second launch while one is in flight
  const answerBox = useRef(null)
  const ref = useRef(null)

  useEffect(() => {
    const onMessage = (e) => {
      if (e.data?.type === 'indicators') {
        setItems(e.data.items)
        setVertical(!!e.data.vertical)
      }
    }
    window.chrome?.webview?.addEventListener('message', onMessage)
    // Ask the host for the indicators now that the listener exists. The host's first push can arrive earlier and be lost.
    post({ type: 'ready' })
    return () => window.chrome?.webview?.removeEventListener('message', onMessage)
  }, [])

  // The dock is a window of its own, so it cannot hear the Shortcuts page: it pulls the two dock keys,
  // and the shortcut list when something is pinned to it, on a timer.
  const loadDock = async () => {
    await Promise.all(DOCK_KEYS.map((key) => kvRefresh(key)))
    const ids = getDockIds()
    setDockIds(ids)
    setDisplay(getDockDisplay())
    setItemDisplay(getDockItemDisplay())
    if (ids.length === 0) return // nothing pinned: the list would only be thrown away
    const list = await shortcutsApi.list().then((r) => r.shortcuts).catch(() => null)
    if (list) setShortcuts(list) // a failed read keeps what is on screen
  }

  useEffect(() => { loadDock() }, []) // eslint-disable-line react-hooks/exhaustive-deps
  usePollWhenVisible(loadDock, 5000)

  // Runs a shortcut, with the answer when it asked one. The guard covers the call only, so a shortcut
  // waiting for its answer does not block the others.
  const launch = async (s, input) => {
    if (running.current) return
    running.current = true
    setFailure('')
    setMenuId(null)
    try {
      await shortcutsApi.run(s.id, input)
      setAsking(null)
      setAnswer('')
    } catch (e) {
      // A toast would be drawn outside this 29px window, so the strip says it instead.
      setFailure(e.message)
      setAsking(null)
    } finally { running.current = false }
  }

  // A shortcut with a question is asked inside the strip first; the others run at once.
  const click = (s) => {
    if (!s.prompt) { launch(s); return }
    setFailure('')
    setAnswer('')
    setMenuId(null)
    setAsking(s)
  }

  // The per-shortcut display choice from the strip's own menu, stored on the backend like the other dock keys.
  const chooseDisplay = (id, mode) => {
    setItemDisplay({ ...getDockItemDisplay(), [id]: mode })
    setDockItemDisplay(id, mode)
    setMenuId(null)
  }

  // Escape leaves the question or clears what the strip is saying.
  useEffect(() => {
    if (!asking && !failure && !menuId) return undefined
    const onKey = (e) => {
      if (e.key !== 'Escape') return
      setAsking(null)
      setAnswer('')
      setFailure('')
      setMenuId(null)
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [asking, failure, menuId])

  useEffect(() => { if (asking) answerBox.current?.focus() }, [asking])

  // The host sizes the window to the strip, so report the strip's width whenever it changes.
  useLayoutEffect(() => {
    const el = ref.current
    if (!el) return undefined
    const report = () => {
      const box = el.getBoundingClientRect()
      post({ type: 'size', width: box.width, height: box.height })
    }
    report()
    const observer = new ResizeObserver(report)
    observer.observe(el)
    return () => observer.disconnect()
  }, [])

  const sorted = [...items].sort((a, b) => (RANK[b.severity] ?? 0) - (RANK[a.severity] ?? 0))
  const shown = sorted.slice(0, MAX_VISIBLE)
  const hidden = sorted.slice(MAX_VISIBLE)

  // Shortcuts pinned to the dock, in the order they were pinned. A shortcut that was deleted is skipped.
  const pinned = dockIds.map((id) => shortcuts.find((s) => s.id === id)).filter(Boolean)
  const dockShown = pinned.slice(0, MAX_VISIBLE)
  const dockHidden = pinned.slice(MAX_VISIBLE)
  // The shortcut whose display menu is open, or null: a pin deleted elsewhere, or the bar moved to a side edge
  // where the row cannot fit, closes the menu on its own.
  const menuShortcut = menuId && !vertical ? dockShown.find((s) => s.id === menuId) ?? null : null

  // A pin that disappears while its menu is open closes the menu instead of leaving a dangling id.
  useEffect(() => { if (menuId && !menuShortcut) setMenuId(null) }, [menuId, menuShortcut])

  // The bar fills the window, so a drag can start on any blank area; the interactive rows (icons, the question,
  // the display menu) are excluded, because a drag hands the mouse to the WPF caption loop and would eat the click.
  // The row holds the icons and sets the width.
  return (
    <div className="tbs"
      style={vertical ? { height: '100%', width: '100%', flexDirection: 'column', padding: 0 } : undefined}
      onMouseDown={(e) => { if (e.button === 0 && !e.target.closest('.tbs-icon') && !e.target.closest('.tbs-ask') && !e.target.closest('.tbs-menu')) post({ type: 'drag' }) }}
      onContextMenu={(e) => { e.preventDefault(); post({ type: 'menu' }) }}>
      <style>{STYLE}</style>
      <div ref={ref} className={vertical ? 'tbs-row tbs-vertical' : 'tbs-row'}>
        <span className="tbs-grip" title="Drag to move" aria-hidden="true">
          <svg width="6" height="14" viewBox="0 0 6 14">
            <g fill="#9CA3AF">
              <circle cx="1.5" cy="2" r="1.2" /><circle cx="4.5" cy="2" r="1.2" />
              <circle cx="1.5" cy="7" r="1.2" /><circle cx="4.5" cy="7" r="1.2" />
              <circle cx="1.5" cy="12" r="1.2" /><circle cx="4.5" cy="12" r="1.2" />
            </g>
          </svg>
        </span>
        {asking ? (
          // The question and its answer live in the strip itself: this window is 29px tall, so a dialog
          // would fall outside it. The host sizes the window to the row, so the field makes it wider.
          <span className="tbs-ask">
            <ShortcutIcon s={asking} size={15} />
            <span className="tbs-ask-label" title={asking.prompt}>{asking.prompt}</span>
            <input ref={answerBox} value={answer} onChange={(e) => setAnswer(e.target.value)}
              onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); launch(asking, answer) } }} />
            <button type="button" onClick={() => launch(asking, answer)}>Run</button>
            <button type="button" onClick={() => { setAsking(null); setAnswer('') }}>Cancel</button>
          </span>
        ) : failure ? (
          // What the strip has to say, because a toast would be drawn outside this window.
          <span className="tbs-error" title={failure}>{failure}</span>
        ) : menuShortcut ? (
          // The display choice of one shortcut, asked inside the strip like its question: the window is 29px
          // tall, so a dialog would not fit in it.
          <span className="tbs-menu" onContextMenu={(e) => { e.preventDefault(); e.stopPropagation(); setMenuId(null) }}>
            <ShortcutIcon s={menuShortcut} size={15} />
            <span className="tbs-ask-label" title={menuShortcut.name}>{menuShortcut.name}</span>
            {DISPLAY_MODES.map(([mode, label]) => (
              <button key={mode} type="button"
                className={`tbs-menu-opt${(itemDisplay[menuShortcut.id] ?? display) === mode ? ' on' : ''}`}
                aria-pressed={(itemDisplay[menuShortcut.id] ?? display) === mode}
                onClick={() => chooseDisplay(menuShortcut.id, mode)}>{label}</button>
            ))}
          </span>
        ) : (
          <>
            {shown.map((item) => (
              // A new key restarts the motion when the owner sends an update (updatedAt changes) on a moving icon.
              <Icon key={`${item.key}:${item.motion === 'Steady' ? '' : item.updatedAt}`} item={item} vertical={vertical} />
            ))}
            {hidden.length > 0 && (
              <span className="tbs-more" title={hidden.map((i) => i.label).join('\n')}>+{hidden.length}</span>
            )}
            {dockShown.length > 0 && (
              <>
                {(shown.length > 0 || hidden.length > 0) && <span className="tbs-split" aria-hidden="true" />}
                {dockShown.map((s) => {
                  // A shortcut keeps its own choice; one without an entry follows the dock-wide setting. In a
                  // vertical dock a name would not fit, so the icon stands in for it there too.
                  const mode = itemDisplay[s.id] ?? display
                  const names = mode !== 'icon' && !vertical
                  return (
                    <button key={s.id} type="button" className="tbs-icon tbs-shortcut" title={s.name}
                      onClick={() => click(s)}
                      // A vertical dock is 34px wide and shows an icon for every mode, so a menu there
                      // could offer nothing the drawing would honour.
                      onContextMenu={(e) => { e.preventDefault(); e.stopPropagation(); if (!vertical) setMenuId(s.id) }}>
                      {(mode !== 'name' || !names) && <ShortcutIcon s={s} size={15} />}
                      {names && <span className="tbs-name">{s.name}</span>}
                    </button>
                  )
                })}
                {dockHidden.length > 0 && (
                  <span className="tbs-more" title={dockHidden.map((s) => s.name).join('\n')}>+{dockHidden.length}</span>
                )}
              </>
            )}
          </>
        )}
      </div>
    </div>
  )
}
