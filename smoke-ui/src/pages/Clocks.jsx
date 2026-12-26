import { useEffect, useMemo, useState } from 'react'
import { Play, Pause, RotateCcw, Plus, Flag } from 'lucide-react'
import { kvGet, kvSet } from '../lib/serverStore.js'
import PageShell from '../components/PageShell.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import { loadTimers, saveTimers, TIMERS_EVENT } from '../lib/timerWatcher.js'

const LS = (k, d) => kvGet(k, d)
const store = (k, v) => kvSet(k, v)
const uid = () => Math.random().toString(36).slice(2, 10)

function useNow(ms = 200) {
  const [now, setNow] = useState(Date.now())
  useEffect(() => { const i = setInterval(() => setNow(Date.now()), ms); return () => clearInterval(i) }, [ms])
  return now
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

const big = { fontSize: 28, fontWeight: 600, fontVariantNumeric: 'tabular-nums' }
const card = { border: '1px solid var(--border)', borderRadius: 8, padding: 14, background: 'var(--surface)' }
const grid = { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: 12 }

function Clocks() {
  const now = new Date(useNow(500))
  const local = Intl.DateTimeFormat().resolvedOptions().timeZone
  const [zones, setZones] = useState(() => LS('smoke.clocks.zones', ['Europe/London', 'America/New_York', 'Asia/Tokyo']))
  const [format, setFormat] = useState(() => LS('smoke.clocks.format', '24h'))
  const [pick, setPick] = useState('')
  const all = useMemo(() => (Intl.supportedValuesOf ? Intl.supportedValuesOf('timeZone') : []), [])
  useEffect(() => store('smoke.clocks.zones', zones), [zones])
  useEffect(() => store('smoke.clocks.format', format), [format])
  const f = FORMATS[format].f
  const add = () => { if (pick && !zones.includes(pick)) setZones([...zones, pick]); setPick('') }
  // The page holds the zone list, so a move takes its card out once the copy has landed.
  const remove = (z) => setZones(zones.filter((x) => x !== z))
  const Item = ({ title, tz, menu }) => (
    <div style={card}>
      <div className="flex gap-6 items-center" style={{ justifyContent: 'space-between' }}>
        <span className="text-secondary">{title}</span>
        {menu}
      </div>
      <div style={{ ...big, fontSize: format === 'long' || format === 'date' ? 16 : 28, marginTop: 6 }}>{f(now, tz)}</div>
      <div className="text-secondary" style={{ fontSize: 12 }}>{tz === 'UTC' ? 'UTC' : `UTC${offsetOf(now, tz) === 'Z' ? '' : offsetOf(now, tz)}`}</div>
    </div>
  )
  return (
    <>
      <div className="flex gap-6 items-center" style={{ marginBottom: 12, flexWrap: 'wrap' }}>
        <select className="input" style={{ width: 160 }} value={format} onChange={(e) => setFormat(e.target.value)}>
          {Object.entries(FORMATS).map(([k, v]) => <option key={k} value={k}>{v.label}</option>)}
        </select>
        <input className="input" list="tzs" placeholder="Add region, e.g. Europe/London" style={{ width: 260 }} value={pick}
          onChange={(e) => setPick(e.target.value)} onKeyDown={(e) => e.key === 'Enter' && add()} />
        <datalist id="tzs">{all.map((z) => <option key={z} value={z} />)}</datalist>
        <button className="btn btn-primary" onClick={add} disabled={!all.includes(pick)}><Plus /> Add</button>
      </div>
      <div style={grid}>
        <Item title={`Local (${local})`} tz={local} />
        <Item title="UTC" tz="UTC" />
        {zones.map((z) => {
          const name = z.replace(/_/g, ' ')
          // A zone is stored as the region itself, so the region is its id.
          return <Item key={z} title={name} tz={z} menu={<ItemMenu item={{ kind: 'clockZone', id: z, title: name }} deleteLabel="Remove" onDelete={() => remove(z)} />} />
        })}
      </div>
    </>
  )
}

function Timers() {
  const [list, setList] = useState(loadTimers)
  const now = useNow()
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
  const num = { className: 'input', type: 'number', min: 0, style: { width: 64 } }
  return (
    <>
      <div className="flex gap-6 items-center" style={{ marginBottom: 12, flexWrap: 'wrap' }}>
        <input className="input" placeholder="Name" style={{ width: 180 }} value={name} onChange={(e) => setName(e.target.value)} />
        <input {...num} value={h} onChange={(e) => setH(e.target.value)} /><span>h</span>
        <input {...num} value={m} onChange={(e) => setM(e.target.value)} /><span>m</span>
        <input {...num} value={s} onChange={(e) => setS(e.target.value)} /><span>s</span>
        <button className="btn btn-primary" disabled={total <= 0} onClick={() => create(true)}><Play /> Start</button>
        <button className="btn btn-secondary" disabled={total <= 0} onClick={() => create(false)}>Save</button>
      </div>
      <div style={grid}>
        {list.map((t) => {
          const running = !!t.endsAt
          const left = running ? t.endsAt - now : t.left
          return (
            <div key={t.id} style={{ ...card, ...(t.finished ? { borderColor: 'var(--accent)' } : {}) }}>
              <div className="text-secondary">{t.name} · {hms(t.total)}</div>
              <div style={{ ...big, margin: '6px 0 10px' }}>{t.finished ? 'Done' : hms(Math.ceil(left / 1000) * 1000)}</div>
              <div className="flex gap-6">
                {running
                  ? <button className="btn btn-secondary btn-sm" onClick={() => update(t.id, (x) => ({ ...x, endsAt: null, left: x.endsAt - Date.now() }))}><Pause /> Pause</button>
                  : <button className="btn btn-primary btn-sm" onClick={() => update(t.id, (x) => ({ ...x, finished: false, left: x.left > 0 ? x.left : x.total, endsAt: Date.now() + (x.left > 0 ? x.left : x.total) }))}><Play /> {t.finished ? 'Restart' : 'Start'}</button>}
                <button className="btn btn-ghost btn-sm btn-icon" title="Reset" onClick={() => update(t.id, (x) => ({ ...x, endsAt: null, left: x.total, finished: false }))}><RotateCcw /></button>
                <ItemMenu item={{ kind: 'timer', id: t.id, title: t.name }} onDelete={() => saveTimers(loadTimers().filter((x) => x.id !== t.id))} />
              </div>
            </div>
          )
        })}
      </div>
      {list.length === 0 && <p className="text-secondary">No timers yet.</p>}
    </>
  )
}

function Stopwatches() {
  const [list, setList] = useState(() => LS('smoke.stopwatches', [{ id: uid(), name: 'Stopwatch', startedAt: null, elapsed: 0, laps: [] }]))
  const now = useNow(50)
  useEffect(() => store('smoke.stopwatches', list), [list])
  const upd = (id, fn) => setList((l) => l.map((x) => (x.id === id ? fn(x) : x)))
  const el = (x) => x.elapsed + (x.startedAt ? now - x.startedAt : 0)
  return (
    <>
      <div style={{ marginBottom: 12 }}>
        <button className="btn btn-primary" onClick={() => setList([...list, { id: uid(), name: `Stopwatch ${list.length + 1}`, startedAt: null, elapsed: 0, laps: [] }])}><Plus /> Add stopwatch</button>
      </div>
      <div style={grid}>
        {list.map((x) => {
          const t = el(x)
          return (
            <div key={x.id} style={card}>
              <input className="input" value={x.name} onChange={(e) => upd(x.id, (o) => ({ ...o, name: e.target.value }))} style={{ border: 'none', background: 'none', padding: 0, fontWeight: 500 }} />
              <div style={{ ...big, margin: '6px 0 10px' }}>{hms(t, true)}</div>
              <div className="flex gap-6">
                {x.startedAt
                  ? <button className="btn btn-secondary btn-sm" onClick={() => upd(x.id, (o) => ({ ...o, elapsed: o.elapsed + Date.now() - o.startedAt, startedAt: null }))}><Pause /> Stop</button>
                  : <button className="btn btn-primary btn-sm" onClick={() => upd(x.id, (o) => ({ ...o, startedAt: Date.now() }))}><Play /> Start</button>}
                <button className="btn btn-secondary btn-sm" disabled={!x.startedAt} onClick={() => upd(x.id, (o) => ({ ...o, laps: [...o.laps, o.elapsed + Date.now() - o.startedAt] }))}><Flag /> Lap</button>
                <button className="btn btn-ghost btn-sm btn-icon" title="Reset" onClick={() => upd(x.id, (o) => ({ ...o, startedAt: null, elapsed: 0, laps: [] }))}><RotateCcw /></button>
                {/* The page holds the list, so a move takes the card out once the copy has landed; the Add button
                    is still there when the last one goes. */}
                <ItemMenu item={{ kind: 'stopwatch', id: x.id, title: x.name }} onDelete={() => setList(list.filter((o) => o.id !== x.id))} />
              </div>
              {x.laps.length > 0 && (
                <div style={{ marginTop: 10, maxHeight: 160, overflow: 'auto', fontVariantNumeric: 'tabular-nums', fontSize: 13 }}>
                  {x.laps.map((l, i) => ({ l, i })).reverse().map(({ l, i }) => (
                    <div key={i} className="flex" style={{ justifyContent: 'space-between' }}>
                      <span className="text-secondary">Lap {i + 1}</span>
                      <span>+{hms(l - (x.laps[i - 1] || 0), true)}</span>
                      <span>{hms(l, true)}</span>
                    </div>
                  ))}
                </div>
              )}
            </div>
          )
        })}
      </div>
    </>
  )
}

export default function ClocksPage() {
  const [tab, setTab] = useState(() => LS('smoke.clocks.tab', 'clocks'))
  useEffect(() => store('smoke.clocks.tab', tab), [tab])
  return (
    <PageShell
      title="Clocks"
      subtitle="World clocks, timers and stopwatches."
      sections={[{ key: 'clocks', label: 'Clocks' }, { key: 'timers', label: 'Timers' }, { key: 'stopwatches', label: 'Stopwatches' }]}
      activeSection={tab}
      onSectionChange={setTab}
    >
      {tab === 'clocks' && <Clocks />}
      {tab === 'timers' && <Timers />}
      {tab === 'stopwatches' && <Stopwatches />}
    </PageShell>
  )
}
