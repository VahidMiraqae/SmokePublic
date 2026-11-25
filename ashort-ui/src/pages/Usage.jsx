import { useCallback, useEffect, useRef, useState } from 'react'
import { useLocation } from 'react-router-dom'
import { RefreshCw } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import { kvGet, kvRefresh, kvSet } from '../lib/serverStore.js'
import {
  DAY_NAMES, DEFAULT, USAGE_KEY as KEY, WINDOWS, analyse, fmt, hm, pad, toneColor, wholeUsage,
} from '../lib/usagePlanner.js'

const REFRESH_MS = 30 * 1000

const big = { fontSize: 28, fontWeight: 600, fontVariantNumeric: 'tabular-nums' }
const card = { border: '1px solid var(--border)', borderRadius: 8, padding: 14, background: 'var(--surface)' }
const bar = { height: 8, borderRadius: 4, background: 'var(--border)', overflow: 'hidden' }
const fill = (pct, color) => ({ width: `${pct}%`, height: '100%', background: color })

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
    <input ref={ref} className="input" readOnly aria-label={label} value={text} onKeyDown={onKeyDown}
      style={{ width: 64, textAlign: 'center' }} />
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
    <select ref={ref} className="input" value={value} onChange={(e) => onChange(e.target.value)}>
      <option value="">Choose a day</option>
      {DAY_NAMES.map((name, i) => <option key={name} value={i}>{name}</option>)}
    </select>
  )
}

function WindowCard({ win, cfg, onChange, now, sched }) {
  const a = analyse(win, cfg, now, sched)
  const weekly = win.key === 'week'
  const set = (patch) => onChange({ ...cfg, ...patch })
  return (
    <div style={card}>
      <div style={{ fontWeight: 600, marginBottom: 10 }}>{win.label}</div>
      {weekly && (
        <div className="field">
          <label>Resets on</label>
          <DayField value={cfg.day} now={now} onChange={(day) => set({ day })} />
        </div>
      )}
      <div className="field">
        <label title="Scroll over the hour or minute to change it.">Resets at</label>
        <TimeField value={cfg.time} now={now} onChange={(time) => set({ time })} />
      </div>
      <div className="field">
        <label>Used so far (%)</label>
        <input className="input" type="number" min="0" max="100" step="1" placeholder="e.g. 40" value={cfg.used}
          onChange={(e) => set({ used: e.target.value })} />
      </div>
      {a && a.tooFar && (
        <div className="text-secondary">
          {weekly
            ? 'Reset is over a week away. Check it.'
            : 'Reset is over 5 hours away. Enter the new one.'}
        </div>
      )}
      {a && a.noActive && <div className="text-secondary">No active hours in window.</div>}
      {a && !a.tooFar && !a.noActive && (
        <>
          <div className="text-secondary">Resets {fmt(a.resetAt, now)}</div>
          <div style={big}>{hm(a.left)}</div>
          <div className="text-secondary" style={{ margin: '10px 0 4px' }}>Used {a.used}% · {a.remaining}% left</div>
          <div style={bar}><div style={fill(a.used, toneColor[a.status.tone])} /></div>
          <div className="text-secondary" style={{ margin: '10px 0 4px' }} title="Share of the window's active time that has passed. Idle days do not count.">On pace: {a.elapsedPct.toFixed(0)}%</div>
          <div style={{ ...bar, marginBottom: 12 }}><div style={fill(a.elapsedPct, 'var(--accent)')} /></div>
          <div className="text-secondary" title="Share of the allowance you can use per active hour, keeping the 10% reserve.">Per active hour</div>
          <div style={{ ...big, fontSize: 22 }}>{a.perHour.toFixed(1)}%</div>
          <div className="text-secondary" style={{ marginTop: 12 }} title="Suggested time: when the window's passed share covers your usage plus a 10% reserve. Only active hours count.">{a.now ? 'Continue now' : 'Start using next'}</div>
          <div style={{ ...big, fontSize: 22, color: toneColor[a.now ? 'ok' : 'warn'] }}>
            {a.now ? 'Now' : fmt(a.resumeAt, now)}
          </div>
          <div style={{ color: toneColor[a.status.tone], fontWeight: 500, marginTop: 8 }}>{a.status.text}</div>
        </>
      )}
    </div>
  )
}

// Days and hours you actually work. Pace and budget count only time inside them.
function ActiveHours({ value, now, onChange }) {
  const set = (patch) => onChange({ ...value, ...patch })
  const toggle = (day) => set({
    days: value.days.includes(day) ? value.days.filter((d) => d !== day) : [...value.days, day],
  })
  return (
    <div style={{ ...card, alignSelf: 'start' }}>
      <div style={{ fontWeight: 600, marginBottom: 10 }} title="Scroll over a box to change it.">Active hours</div>
      <div className="field">
        <label>Days</label>
        <div style={{ display: 'flex', flexWrap: 'wrap', gap: 10 }}>
          {DAY_NAMES.map((name, i) => (
            <label key={name} style={{ display: 'flex', alignItems: 'center', gap: 4 }}>
              <input type="checkbox" checked={value.days.includes(i)} onChange={() => toggle(i)} />
              {name.slice(0, 3)}
            </label>
          ))}
        </div>
      </div>
      <div style={{ display: 'flex', flexWrap: 'wrap', gap: 12 }}>
        <div className="field">
          <label>From</label>
          <TimeField value={value.start} now={now} onChange={(start) => set({ start })} />
        </div>
        <div className="field">
          <label>To</label>
          <TimeField value={value.end} now={now} onChange={(end) => set({ end })} />
        </div>
      </div>
    </div>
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
  useEffect(() => {
    const onVisible = () => { if (document.visibilityState === 'visible') refresh() }
    const tick = setInterval(onVisible, REFRESH_MS)
    document.addEventListener('visibilitychange', onVisible)
    return () => {
      clearInterval(tick)
      document.removeEventListener('visibilitychange', onVisible)
    }
  }, [refresh])

  return (
    <>
      <PageHeader title="Usage"
        actions={<>
          <button className="btn btn-secondary" onClick={refresh} title={`Updated ${fmt(now, now)}`}><RefreshCw /> Refresh</button>
          <button className="btn btn-secondary" onClick={() => setData({ ...DEFAULT, active: data.active })}>Clear</button>
        </>} />
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: 12 }}>
        <div style={{ ...card, gridColumn: '1 / -1' }}>
          <div style={{ fontWeight: 600, marginBottom: 10 }} title="Gap is real usage minus on pace, for the window furthest ahead. Above 0 is ahead.">Whole usage</div>
          {!whole && <div className="text-secondary">No data yet.</div>}
          {whole && (
            <>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 32, alignItems: 'end' }}>
                <div>
                  <div className="text-secondary">Real usage</div>
                  <div style={big}>{whole.used}%</div>
                </div>
                <div>
                  <div className="text-secondary">On pace</div>
                  <div style={big}>{whole.onPace.toFixed(0)}%</div>
                </div>
                <div>
                  <div className="text-secondary">Gap</div>
                  <div style={{ ...big, color: toneColor[whole.status.tone] }}>
                    {whole.gap > 0 ? '+' : ''}{whole.gap.toFixed(0)}
                  </div>
                </div>
              </div>
              <div style={{ color: toneColor[whole.status.tone], fontWeight: 500, marginTop: 8 }}>
                <span title={`Set by ${whole.label.toLowerCase()}`}>{whole.status.text}</span>
              </div>
            </>
          )}
        </div>
        {WINDOWS.map((win) => (
          <WindowCard key={win.key} win={win} now={now} cfg={data[win.key]} sched={data.active}
            onChange={(cfg) => setData({ ...data, [win.key]: cfg })} />
        ))}
        <ActiveHours value={data.active} now={now} onChange={(active) => setData({ ...data, active })} />
      </div>
    </>
  )
}
