import { useEffect, useMemo, useState } from 'react'
import { Play, Pause, RotateCcw, Plus, Flag } from 'lucide-react'
import { kvGet, kvSet } from '../lib/serverStore.js'
import PageShell from '../components/PageShell.jsx'
import Panel from '../components/Panel.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import { loadTimers, saveTimers, TIMERS_EVENT } from '../lib/timerWatcher.js'

const uid = () => Math.random().toString(36).slice(2, 10)

// The time now, read again every `ms`. With `on` false nothing ticks, so a stopped stopwatch costs nothing.
function useNow(ms, on = true) {
  const [now, setNow] = useState(Date.now())
  useEffect(() => {
    if (!on) return undefined
    setNow(Date.now())
    const i = setInterval(() => setNow(Date.now()), ms)
    return () => clearInterval(i)
  }, [ms, on])
  return now
}

// A stored value, saved only when it is changed here. Opening the page writes nothing: a save nobody made would come
// back as a conflict in another window.
function useStored(key, fallback) {
  const [value, setValue] = useState(() => kvGet(key, fallback))
  return [value, (next) => { setValue(next); kvSet(key, next) }]
}

const FORMATS = {
  '24h': { label: '24-hour', f: (d, tz) => fmt(d, tz, { hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23' }) },
  '12h': { label: '12-hour', f: (d, tz) => fmt(d, tz, { hour: 'numeric', minute: '2-digit', second: '2-digit', hour12: true }) },
  date: { label: 'Date + time', f: (d, tz) => fmt(d, tz, { dateStyle: 'medium', timeStyle: 'medium', hourCycle: 'h23' }) },
  long: { label: 'Long', f: (d, tz) => fmt(d, tz, { dateStyle: 'full', timeStyle: 'long', hourCycle: 'h23' }) },
  iso: { label: 'ISO 8601', f: (d, tz) => isoIn(d, tz) },
  unix: { label: 'Unix seconds', f: (d) => String(Math.floor(d.getTime() / 1000)) },
}
function fmt(d, tz, opts) { return new Intl.DateTimeFormat('en-GB', { timeZone: tz, ...opts }).format(d) }
function isoIn(d, tz) {
  const p = Object.fromEntries(new Intl.DateTimeFormat('en-CA', { timeZone: tz, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' }).formatToParts(d).map((x) => [x.type, x.value]))
  const off = tz === 'UTC' ? 'Z' : offsetOf(d, tz)
  return `${p.year}-${p.month}-${p.day}T${p.hour}:${p.minute}:${p.second}${off}`
}
function offsetOf(d, tz) {
  const s = new Intl.DateTimeFormat('en-US', { timeZone: tz, timeZoneName: 'longOffset' }).formatToParts(d).find((x) => x.type === 'timeZoneName')?.value || 'GMT'
  return s === 'GMT' ? 'Z' : s.replace('GMT', '')
}

function hms(ms, cs = false) {
  ms = Math.max(0, ms)
  const t = Math.floor(ms / 1000)
  const s = `${String(Math.floor(t / 3600)).padStart(2, '0')}:${String(Math.floor(t / 60) % 60).padStart(2, '0')}:${String(t % 60).padStart(2, '0')}`
  return cs ? `${s}.${String(Math.floor((ms % 1000) / 10)).padStart(2, '0')}` : s
}

function ClockRow({ title, tz, now, format, menu }) {
  const offset = tz === 'UTC' ? '' : offsetOf(now, tz)
  return (
    <div className="line" data-item>
      <div className="row-text">
        <div>{title}</div>
        <div className="list-sub">UTC{offset === 'Z' ? '' : offset}</div>
      </div>
      <span className={format === '24h' || format === '12h' ? 'stat' : 'num'}>{FORMATS[format].f(now, tz)}</span>
      {menu ?? <span className="menu-gap" />}
    </div>
  )
}

function Clocks() {
  const now = new Date(useNow(500))
  const local = Intl.DateTimeFormat().resolvedOptions().timeZone
  const [zones, setZones] = useStored('smoke.clocks.zones', ['Europe/London', 'America/New_York', 'Asia/Tokyo'])
  const [format, setFormat] = useStored('smoke.clocks.format', '24h')
  const [pick, setPick] = useState('')
  const all = useMemo(() => (Intl.supportedValuesOf ? Intl.supportedValuesOf('timeZone') : []), [])
  const add = () => {
    if (!all.includes(pick)) return
    if (!zones.includes(pick)) setZones([...zones, pick])
    setPick('')
  }
  return (
    <Panel title="Clocks" actions={
      <select className="select-sm" aria-label="Format" title="Format" value={format} onChange={(e) => setFormat(e.target.value)}>
        {Object.entries(FORMATS).map(([k, v]) => <option key={k} value={k}>{v.label}</option>)}
      </select>}>
      <div className="panel-form">
        <input aria-label="Add region" list="tzs" placeholder="Add a region, e.g. Europe/London" value={pick}
          onChange={(e) => setPick(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') add() }} />
        <datalist id="tzs">{all.map((z) => <option key={z} value={z} />)}</datalist>
        <button className="btn btn-secondary btn-icon" title="Add region" aria-label="Add region" onClick={add} disabled={!all.includes(pick)}><Plus /></button>
      </div>
      <div className="lines one">
        <ClockRow title={`Local (${local.replace(/_/g, ' ')})`} tz={local} now={now} format={format} />
        <ClockRow title="UTC" tz="UTC" now={now} format={format} />
        {zones.map((z) => {
          const name = z.replace(/_/g, ' ')
          // A zone is stored as the region itself, so the region is its id. The page holds the list, so a move takes
          // its row out once the copy has landed.
          return <ClockRow key={z} title={name} tz={z} now={now} format={format} menu={
            <ItemMenu item={{ kind: 'clockZone', id: z, title: name }} deleteLabel="Remove" onDelete={() => setZones(zones.filter((x) => x !== z))} />} />
        })}
      </div>
    </Panel>
  )
}

function Timers() {
  const [list, setList] = useState(loadTimers)
  const now = useNow(200, list.some((t) => t.endsAt))
  const [name, setName] = useState('')
  const [h, setH] = useState(0)
  const [m, setM] = useState(5)
  const [s, setS] = useState(0)
  useEffect(() => { const r = () => setList(loadTimers()); window.addEventListener(TIMERS_EVENT, r); return () => window.removeEventListener(TIMERS_EVENT, r) }, [])
  const update = (id, fn) => saveTimers(loadTimers().map((t) => (t.id === id ? fn(t) : t)))
  const total = (+h || 0) * 3600 + (+m || 0) * 60 + (+s || 0)
  const create = (start) => {
    const ms = total * 1000
    saveTimers([...loadTimers(), { id: uid(), name: name.trim() || 'Timer', total: ms, left: ms, endsAt: start ? Date.now() + ms : null }])
    setName('')
  }
  const part = (label, unit, value, set) => (
    <label className="timer-part"><input type="number" min={0} aria-label={label} value={value} onChange={(e) => set(e.target.value)} />{unit}</label>
  )
  return (
    <Panel title="Timers" info="A timer keeps running on every page, and Windows shows a message when it ends.">
      <div className="panel-form">
        <input placeholder="Name" aria-label="Timer name" value={name} onChange={(e) => setName(e.target.value)} />
        {part('Hours', 'h', h, setH)}{part('Minutes', 'm', m, setM)}{part('Seconds', 's', s, setS)}
        <button className="btn btn-primary" disabled={total <= 0} onClick={() => create(true)}><Play /> Start</button>
        <button className="btn btn-secondary" disabled={total <= 0} title="Add it without starting it" onClick={() => create(false)}>Save</button>
      </div>
      {list.length === 0 && <div className="text-secondary">No timers yet.</div>}
      <div className="lines one">
        {list.map((t) => {
          const running = !!t.endsAt
          // Between two ticks a timer started just now would show more than its whole time.
          const left = running ? Math.min(t.total, t.endsAt - now) : t.left
          return (
            <div key={t.id} className={`line${t.finished ? ' finished' : ''}`} data-item>
              <div className="row-text"><div>{t.name}</div><div className="list-sub">{hms(t.total)}</div></div>
              <span className="stat">{t.finished ? 'Done' : hms(Math.ceil(left / 1000) * 1000)}</span>
              {running
                ? <button className="btn btn-secondary btn-sm btn-icon" title="Pause" aria-label="Pause" onClick={() => update(t.id, (x) => ({ ...x, endsAt: null, left: x.endsAt - Date.now() }))}><Pause /></button>
                : <button className="btn btn-secondary btn-sm btn-icon" title={t.finished ? 'Restart' : 'Start'} aria-label={t.finished ? 'Restart' : 'Start'} onClick={() => update(t.id, (x) => ({ ...x, finished: false, left: x.left > 0 ? x.left : x.total, endsAt: Date.now() + (x.left > 0 ? x.left : x.total) }))}><Play /></button>}
              <button className="btn btn-ghost btn-sm btn-icon" title="Reset" aria-label="Reset" onClick={() => update(t.id, (x) => ({ ...x, endsAt: null, left: x.total, finished: false }))}><RotateCcw /></button>
              <ItemMenu item={{ kind: 'timer', id: t.id, title: t.name }} onDelete={() => saveTimers(loadTimers().filter((x) => x.id !== t.id))} />
            </div>
          )
        })}
      </div>
    </Panel>
  )
}

const newStopwatch = (name) => ({ id: uid(), name, startedAt: null, elapsed: 0, laps: [] })

function Stopwatches() {
  const [list, setList] = useStored('smoke.stopwatches', [newStopwatch('Stopwatch')])
  const now = useNow(50, list.some((x) => x.startedAt))
  const upd = (id, fn) => setList(list.map((x) => (x.id === id ? fn(x) : x)))
  const elapsed = (x) => x.elapsed + (x.startedAt ? Math.max(0, now - x.startedAt) : 0)
  return (
    <Panel title="Stopwatches" actions={
      <button className="btn btn-ghost btn-sm btn-icon" title="Add stopwatch" aria-label="Add stopwatch"
        onClick={() => setList([...list, newStopwatch(`Stopwatch ${list.length + 1}`)])}><Plus /></button>}>
      <div className="lines one">
        {list.map((x) => (
          <div key={x.id} data-item>
            <div className="line">
              <input className="name-input" aria-label="Name" title="Click to rename" value={x.name} onChange={(e) => upd(x.id, (o) => ({ ...o, name: e.target.value }))} />
              <span className="stat">{hms(elapsed(x), true)}</span>
              {x.startedAt
                ? <button className="btn btn-secondary btn-sm btn-icon" title="Stop" aria-label="Stop" onClick={() => upd(x.id, (o) => ({ ...o, elapsed: o.elapsed + Date.now() - o.startedAt, startedAt: null }))}><Pause /></button>
                : <button className="btn btn-secondary btn-sm btn-icon" title="Start" aria-label="Start" onClick={() => upd(x.id, (o) => ({ ...o, startedAt: Date.now() }))}><Play /></button>}
              <button className="btn btn-ghost btn-sm btn-icon" title="Lap" aria-label="Lap" disabled={!x.startedAt} onClick={() => upd(x.id, (o) => ({ ...o, laps: [...o.laps, o.elapsed + Date.now() - o.startedAt] }))}><Flag /></button>
              <button className="btn btn-ghost btn-sm btn-icon" title="Reset" aria-label="Reset" onClick={() => upd(x.id, (o) => ({ ...o, startedAt: null, elapsed: 0, laps: [] }))}><RotateCcw /></button>
              {/* The page holds the list, so a move takes the row out once the copy has landed; the Add button is still
                  there when the last one goes. */}
              <ItemMenu item={{ kind: 'stopwatch', id: x.id, title: x.name }} onDelete={() => setList(list.filter((o) => o.id !== x.id))} />
            </div>
            {x.laps.length > 0 && (
              <div className="laps">
                {x.laps.map((l, i) => ({ l, i })).reverse().map(({ l, i }) => (
                  <div key={i}>
                    <span>Lap {i + 1}</span>
                    <span>+{hms(l - (x.laps[i - 1] || 0), true)}</span>
                    <span>{hms(l, true)}</span>
                  </div>
                ))}
              </div>
            )}
          </div>
        ))}
      </div>
    </Panel>
  )
}

export default function ClocksPage() {
  return (
    <PageShell title="Clocks">
      <div className="board wide">
        <Clocks />
        <Timers />
        <Stopwatches />
      </div>
    </PageShell>
  )
}
