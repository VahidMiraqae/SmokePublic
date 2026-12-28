import { useCallback, useEffect, useRef, useState } from 'react'
import { useLocation } from 'react-router-dom'
import { RefreshCw } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import { kvGet, kvRefresh, kvSet } from '../lib/serverStore.js'
import { useVisibilityRefresh } from '../lib/useVisibilityRefresh.js'
import {
  DAY_NAMES, DEFAULT, USAGE_KEY as KEY, WINDOWS, analyse, fmt, hm, pad, toneColor, wholeUsage,
} from '../lib/usagePlanner.js'
import Panel, { PanelRow } from '../components/Panel.jsx'
import UsageBar from '../components/UsageBar.jsx'

const REFRESH_MS = 30 * 1000

// Mouse wheel over a field steps its value (up = next, down = previous).
// Attached natively with passive:false so the page does not scroll meanwhile.
function useWheel(ref, onStep) {
  const step = useRef(onStep)
  step.current = onStep
  useEffect(() => {
    const el = ref.current
    if (!el) return undefined
    const handle = (e) => { e.preventDefault(); step.current(e.deltaY < 0 ? 1 : -1) }
    el.addEventListener('wheel', handle, { passive: false })
    return () => el.removeEventListener('wheel', handle)
  }, [ref])
}

// Hour or minute box: wheel or arrow keys step it, wrapping at the ends.
function ClockField({ text, label, onStep }) {
  const ref = useRef(null)
  useWheel(ref, onStep)
  const onKeyDown = (e) => {
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return
    e.preventDefault()
    onStep(e.key === 'ArrowUp' ? 1 : -1)
  }
  return (
    <input ref={ref} className="usage-num" readOnly aria-label={label} title="Scroll or use the arrow keys to change it" value={text} onKeyDown={onKeyDown} />
  )
}

// "HH:mm" made of an hour box and a minute box. Empty starts from the current time.
function TimeField({ value, now, onChange }) {
  const start = new Date(now)
  const [h, m] = value ? value.split(':').map(Number) : [start.getHours(), start.getMinutes()]
  const wrap = (n, dir, max) => (n + dir + max + 1) % (max + 1)
  const set = (nh, nm) => onChange(`${pad(nh)}:${pad(nm)}`)
  return (
    <div className="flex gap-6 items-center">
      <ClockField label="Hour" text={value ? pad(h) : '--'} onStep={(d) => set(wrap(h, d, 23), m)} />
      <span>:</span>
      <ClockField label="Minute" text={value ? pad(m) : '--'} onStep={(d) => set(h, wrap(m, d, 59))} />
    </div>
  )
}

// Day of week select that also steps with the mouse wheel. Empty starts from today.
function DayField({ value, now, onChange }) {
  const ref = useRef(null)
  useWheel(ref, (d) => {
    const base = value === '' ? new Date(now).getDay() : Number(value)
    onChange(String((base + d + 7) % 7))
  })
  return (
    <select ref={ref} aria-label="Day of the reset" value={value} onChange={(e) => onChange(e.target.value)}>
      <option value="">Choose a day</option>
      {DAY_NAMES.map((name, i) => <option key={name} value={i}>{name}</option>)}
    </select>
  )
}

function WindowPanel({ win, cfg, onChange, now, sched }) {
  const a = analyse(win, cfg, now, sched)
  const weekly = win.key === 'week'
  const set = (patch) => onChange({ ...cfg, ...patch })
  return (
    <Panel title={win.label}>
      {weekly && <PanelRow label="Resets on"><DayField value={cfg.day} now={now} onChange={(day) => set({ day })} /></PanelRow>}
      <PanelRow label="Resets at"><TimeField value={cfg.time} now={now} onChange={(time) => set({ time })} /></PanelRow>
      <PanelRow label="Used so far, %">
        <input type="number" className="usage-num" min="0" max="100" step="1" aria-label="Used so far, in percent" value={cfg.used}
          onChange={(e) => set({ used: e.target.value })} />
      </PanelRow>
      {a && a.tooFar && (
        <div className="text-warning">{weekly ? 'Reset is over a week away. Check it.' : 'Reset is over 5 hours away. Enter the new one.'}</div>
      )}
      {a && a.noActive && <div className="text-warning">No active hours in this window.</div>}
      {a && !a.tooFar && !a.noActive && (
        <div className="usage-result">
          <div className="flex-between gap-8">
            <span className="stat" style={{ color: toneColor[a.now ? 'ok' : 'warn'] }}
              title="When the window's passed share covers your usage plus a 10% reserve. Only active hours count.">
              {a.now ? 'Use now' : `From ${fmt(a.resumeAt, now)}`}
            </span>
            <span className={`usage-status ${a.status.tone}`}>{a.status.text}</span>
          </div>
          <UsageBar used={a.used} pace={a.elapsedPct} tone={a.status.tone} />
          <dl className="facts">
            <div><dt>Left</dt><dd>{a.remaining}%</dd></div>
            <div title="Share of the window's active time that has passed. Idle days do not count."><dt>On pace</dt><dd>{a.elapsedPct.toFixed(0)}%</dd></div>
            <div title="Share of the allowance you can use per active hour, keeping the 10% reserve."><dt>Per hour</dt><dd>{a.perHour.toFixed(1)}%</dd></div>
            <div title={`Resets ${fmt(a.resetAt, now)}`}><dt>Reset in</dt><dd>{hm(a.left)}</dd></div>
          </dl>
        </div>
      )}
    </Panel>
  )
}

// Days and hours you actually work. Pace and budget count only time inside them.
function ActiveHours({ value, now, onChange }) {
  const set = (patch) => onChange({ ...value, ...patch })
  const toggle = (day) => set({
    days: value.days.includes(day) ? value.days.filter((d) => d !== day) : [...value.days, day],
  })
  return (
    <Panel title="Active hours" info="The days and hours you work. Pace and budget count only this time.">
      <div className="chips">
        {DAY_NAMES.map((name, i) => (
          <button key={name} type="button" className="chip" aria-pressed={value.days.includes(i)} title={name} onClick={() => toggle(i)}>{name.slice(0, 3)}</button>
        ))}
      </div>
      <PanelRow label="From"><TimeField value={value.start} now={now} onChange={(start) => set({ start })} /></PanelRow>
      <PanelRow label="To"><TimeField value={value.end} now={now} onChange={(end) => set({ end })} /></PanelRow>
    </Panel>
  )
}

function loadData() {
  const saved = kvGet(KEY, {})
  return {
    five: { ...DEFAULT.five, ...saved.five },
    week: { ...DEFAULT.week, ...saved.week },
    active: { ...DEFAULT.active, ...saved.active },
  }
}

export default function Usage() {
  const [data, setData] = useState(loadData)
  // The text last loaded from, or saved to, the store. Only different content is a change to save, so opening
  // the page or loading a newer server value never writes anything back.
  const synced = useRef(null)
  if (synced.current === null) synced.current = JSON.stringify(data)
  const [now, setNow] = useState(Date.now())
  const { pathname } = useLocation()
  const refresh = useCallback(() => {
    setNow(Date.now())
    // Pick up values reported through /api/usage/report or saved from another window.
    kvRefresh(KEY).then((changed) => {
      if (!changed) return
      const fresh = loadData()
      synced.current = JSON.stringify(fresh)
      setData(fresh)
    })
  }, [])

  useEffect(() => {
    const text = JSON.stringify(data)
    if (text === synced.current) return
    synced.current = text
    kvSet(KEY, data)
  }, [data])
  // Refresh when the section is opened, every 30 seconds while the page is visible,
  // and when the page becomes visible again.
  useEffect(() => { refresh() }, [pathname, refresh])
  const whole = wholeUsage(WINDOWS.map((win) => ({ win, a: analyse(win, data[win.key], now, data.active) })))
  useVisibilityRefresh(refresh, { ms: REFRESH_MS, focus: false })

  return (
    <PageShell title="Usage" subtitle="When to use the allowance again, so it lasts until each reset. Scroll over an hour or a minute to change it."
      status={whole && <span className={`usage-status ${whole.status.tone}`} title={`Set by the ${whole.label.toLowerCase()}, the one furthest ahead of its pace`}>
        {whole.used}% used, on pace {whole.onPace.toFixed(0)}% ({whole.gap > 0 ? '+' : ''}{whole.gap.toFixed(0)})</span>}
      actions={<>
        <button className="btn btn-ghost btn-icon" onClick={refresh} title={`Refresh. Updated ${fmt(now, now)}`} aria-label="Refresh"><RefreshCw /></button>
        <button className="btn btn-secondary" title="Empty the numbers and keep the active hours" onClick={() => setData({ ...DEFAULT, active: data.active })}>Clear</button>
      </>}>
      <div className="board">
        {WINDOWS.map((win) => (
          <WindowPanel key={win.key} win={win} now={now} cfg={data[win.key]} sched={data.active}
            onChange={(cfg) => setData({ ...data, [win.key]: cfg })} />
        ))}
        <ActiveHours value={data.active} now={now} onChange={(active) => setData({ ...data, active })} />
      </div>
    </PageShell>
  )
}
