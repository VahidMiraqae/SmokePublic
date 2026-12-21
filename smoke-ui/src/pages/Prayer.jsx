import { useEffect, useState } from 'react'
import { Search, Plus } from 'lucide-react'
import { LEAD_OPTIONS, loadCards, saveCards } from '../lib/prayerWatcher.js'
import { DAY, localDate, formatTime, fetchPrayerDays } from '../lib/prayerTimes.js'
import { PrayerIcon } from '../lib/prayerIcons.js'
import PageShell from '../components/PageShell.jsx'
import ResizablePage from '../components/ResizablePage.jsx'
import Loading from '../components/Loading.jsx'
import ItemMenu from '../components/ItemMenu.jsx'

const card = { border: '1px solid var(--border)', borderRadius: 8, padding: 16, background: 'var(--surface)' }

function useNow(ms = 30000) {
  const [now, setNow] = useState(Date.now())
  useEffect(() => { const i = setInterval(() => setNow(Date.now()), ms); return () => clearInterval(i) }, [ms])
  return now
}

// "in 2h 05m" / "in 40m"
function until(ms) {
  const m = Math.max(0, Math.round(ms / 60000))
  const h = Math.floor(m / 60)
  return h > 0 ? `in ${h}h ${String(m % 60).padStart(2, '0')}m` : `in ${m}m`
}

async function searchCities(q) {
  const url = `https://geocoding-api.open-meteo.com/v1/search?name=${encodeURIComponent(q)}&count=8&language=en&format=json`
  const res = await fetch(url)
  if (!res.ok) throw new Error('Search failed.')
  const body = await res.json()
  return (body.results || []).map((r) => ({
    name: r.name, region: [r.admin1, r.country].filter(Boolean).join(', '),
    lat: r.latitude, lon: r.longitude, tz: r.timezone,
  }))
}

function LocationCard({ location, now, onChange, onRemove }) {
  const { city } = location
  const alerts = location.alerts || {}
  // Times come from the backend for the city's local date; refetched when that date changes.
  const day = localDate(now, city.tz)
  const dateKey = `${day.y}-${day.m}-${day.d}`
  const [days, setDays] = useState(null)
  useEffect(() => {
    let live = true
    const [y, m, d] = dateKey.split('-').map(Number)
    fetchPrayerDays(city, { y, m, d }).then((r) => { if (live) setDays(r) }).catch(() => {})
    return () => { live = false }
  }, [city, dateKey])

  const rows = days ? DAY.map((p) => ({ ...p, at: days.today[p.key] ?? null })) : []
  let next = rows.find((p) => p.at !== null && p.at > now)
  let nextIsTomorrow = false
  if (!next && days) {
    next = { ...DAY[0], at: days.tomorrow[DAY[0].key] ?? null }
    nextIsTomorrow = true
  }
  // Select values: 'off', or minutes before the prayer as a string.
  const setAlert = (key, value) => onChange({ alerts: { ...alerts, [key]: value === 'off' ? null : Number(value) } })
  const leadLabel = (lead) => (lead === 0 ? 'At time' : `${lead} min before`)

  return (
    <div style={card}>
      <div className="flex gap-6 items-center" style={{ justifyContent: 'space-between' }}>
        <span>
          {city.name}
          {city.region && <span className="text-secondary" style={{ fontSize: 12, marginLeft: 6 }}>{city.region}</span>}
        </span>
        {/* The page holds the cards, so a move takes the card out once the copy has landed. */}
        <ItemMenu item={{ kind: 'prayerCard', id: location.id, title: city.name }} deleteLabel="Remove" onDelete={onRemove} />
      </div>

      {next && (
        <>
          <div className="text-secondary" style={{ fontSize: 12, marginTop: 10 }}>
            Next{nextIsTomorrow ? ' · tomorrow' : ''}
          </div>
          <div className="flex gap-12 items-center" style={{ marginTop: 4, justifyContent: 'space-between' }}>
            <span style={{ fontSize: 22, fontWeight: 600 }}>{next.name}</span>
            <span style={{ fontSize: 22, fontWeight: 600, fontVariantNumeric: 'tabular-nums' }}>{formatTime(next.at, city.tz)}</span>
          </div>
          <div className="text-secondary" style={{ fontSize: 12, marginTop: 4 }}>{until(next.at - now)}</div>
        </>
      )}

      {!days && <Loading label="prayer times" className="mt-8" />}
      <div style={{ marginTop: 10 }}>
        {rows.map((p) => {
          const isNext = p === next && !nextIsTomorrow
          const isPast = p.at !== null && p.at <= now
          return (
            <div key={p.key} className="list-row"
              style={{
                display: 'flex', justifyContent: 'space-between', alignItems: 'center',
                opacity: isPast && !isNext ? 0.5 : 1,
                fontWeight: isNext ? 600 : 400,
                color: isNext ? 'var(--accent)' : (p.prayer ? undefined : 'var(--text-secondary)'),
              }}>
              <span className="flex gap-8 items-center">
                <PrayerIcon name={p.key} />
                <span>{p.name}</span>
              </span>
              <span className="flex gap-8 items-center">
                {p.alert && (
                  <select className="input" style={{ width: 130, padding: '2px 6px', fontSize: 12 }}
                    value={alerts[p.key] == null ? 'off' : String(alerts[p.key])}
                    onChange={(e) => setAlert(p.key, e.target.value)}>
                    <option value="off">Off</option>
                    {LEAD_OPTIONS.filter((x) => x !== null).map((x) => <option key={x} value={x}>{leadLabel(x)}</option>)}
                  </select>
                )}
                <span style={{ fontVariantNumeric: 'tabular-nums', minWidth: 40, textAlign: 'right' }}>{formatTime(p.at, city.tz)}</span>
              </span>
            </div>
          )
        })}
      </div>
    </div>
  )
}

export default function Prayer() {
  const now = useNow()
  const [locations, setLocations] = useState(loadCards)
  const [adding, setAdding] = useState(false)
  const [q, setQ] = useState('')
  const [results, setResults] = useState(null)
  const [error, setError] = useState('')
  const [searching, setSearching] = useState(false)

  const update = (next) => { setLocations(next); saveCards(next) }
  const change = (id, patch) => update(locations.map((l) => (l.id === id ? { ...l, ...patch } : l)))
  const remove = (id) => update(locations.filter((l) => l.id !== id))

  async function search(e) {
    e.preventDefault()
    if (!q.trim()) return
    setError('')
    setSearching(true)
    try { setResults(await searchCities(q.trim())) } catch (err) { setError(err.message); setResults(null) } finally { setSearching(false) }
  }

  function add(city) {
    update([...locations, { id: Math.random().toString(36).slice(2, 10), city, alerts: {} }])
    setAdding(false)
    setResults(null)
    setQ('')
  }

  return (
    <ResizablePage storageKey="pages.width.prayer" defaultWidth={640}>
      <PageShell title="Prayer times" subtitle="Tehran Geophysics Institute"
        actions={!adding ? <button className="btn btn-primary" onClick={() => setAdding(true)}><Plus /> Add location</button> : null}>

      {adding && (
        <div style={{ marginBottom: 16 }}>
          <form onSubmit={search} className="flex gap-6 items-center">
            <div style={{ position: 'relative', flex: '0 1 320px' }}>
              <Search style={{ position: 'absolute', left: 10, top: '50%', transform: 'translateY(-50%)', width: 14, height: 14, color: 'var(--text-secondary)' }} />
              <input className="input w-full" placeholder="City" style={{ paddingLeft: 32 }} value={q} autoFocus
                onChange={(e) => setQ(e.target.value)} />
            </div>
            <button className="btn btn-primary" type="submit">Search</button>
            <button className="btn btn-ghost" type="button" onClick={() => { setAdding(false); setResults(null); setError('') }}>Cancel</button>
          </form>
          {searching && <Loading label="cities" className="mt-8" />}
          {error && <p className="text-error" style={{ marginTop: 8 }}>{error}</p>}
          {results && results.length === 0 && <p className="text-secondary" style={{ marginTop: 8 }}>No match.</p>}
          {results && results.length > 0 && (
            <div className="list" style={{ marginTop: 8, maxWidth: 420 }}>
              {results.map((r) => (
                <button key={`${r.lat},${r.lon}`} className="list-row" style={{ textAlign: 'left' }} onClick={() => add(r)}>
                  <span className="list-title">{r.name}</span>
                  <span className="list-sub" style={{ marginTop: 0, marginLeft: 8 }}>{r.region}</span>
                </button>
              ))}
            </div>
          )}
        </div>
      )}

      {locations.length === 0 && !adding && <p className="text-secondary">No locations yet.</p>}

      <div style={{ display: 'grid', gap: 12, maxWidth: 480 }}>
        {locations.map((l) => (
          <LocationCard key={l.id} location={l} now={now}
            onChange={(patch) => change(l.id, patch)} onRemove={() => remove(l.id)} />
        ))}
      </div>
      </PageShell>
    </ResizablePage>
  )
}
