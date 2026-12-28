import { useEffect, useState } from 'react'
import { BellRing, Clock, Plus } from 'lucide-react'
import { LEAD_OPTIONS, loadCards, saveCards } from '../lib/prayerWatcher.js'
import { DAY, localDate, formatTime, fetchPrayerDays } from '../lib/prayerTimes.js'
import { PrayerIcon } from '../lib/prayerIcons.js'
import PageShell from '../components/PageShell.jsx'
import Panel from '../components/Panel.jsx'
import Dialog from '../components/Dialog.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import Loading from '../components/Loading.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import { clickable } from '../lib/clickable.js'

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

function LocationPanel({ location, now, onChange, onRemove }) {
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
    <Panel title={city.name} actions={
      <>
        {city.region && <span className="list-sub">{city.region}</span>}
        {/* The page holds the cards, so a move takes the card out once the copy has landed. */}
        <ItemMenu item={{ kind: 'prayerCard', id: location.id, title: city.name }} deleteLabel="Remove" onDelete={onRemove} />
      </>}>
      {next && (
        <div className="prayer-next">
          <span className="stat">{next.name}</span>
          <span className="text-secondary">{until(next.at - now)}{nextIsTomorrow ? ', tomorrow' : ''}</span>
          <span className="stat">{formatTime(next.at, city.tz)}</span>
        </div>
      )}
      {!days && <Loading label="prayer times" />}
      <div className="lines one">
        {rows.map((p) => {
          const isNext = p === next && !nextIsTomorrow
          const isPast = p.at !== null && p.at <= now
          const on = alerts[p.key] != null
          return (
            <div key={p.key} className={`line prayer-row${isNext ? ' next' : ''}${isPast && !isNext ? ' past' : ''}${p.prayer ? '' : ' minor'}`}>
              <PrayerIcon name={p.key} />
              <div className="row-text"><div>{p.name}</div></div>
              {p.alert && on && <BellRing className="line-icon" aria-hidden="true" />}
              {p.alert && (
                <select className="select-sm" aria-label={`Reminder for ${p.name}`} title="Reminder"
                  value={on ? String(alerts[p.key]) : 'off'}
                  onChange={(e) => setAlert(p.key, e.target.value)}>
                  <option value="off">No reminder</option>
                  {LEAD_OPTIONS.filter((x) => x !== null).map((x) => <option key={x} value={x}>{leadLabel(x)}</option>)}
                </select>
              )}
              <span className="num prayer-time">{formatTime(p.at, city.tz)}</span>
            </div>
          )
        })}
      </div>
    </Panel>
  )
}

// Finds a city by name and hands the picked one back.
function AddLocationDialog({ onAdd, onClose }) {
  const [q, setQ] = useState('')
  const [results, setResults] = useState(null)
  const [error, setError] = useState('')
  const [searching, setSearching] = useState(false)

  async function search(e) {
    e.preventDefault()
    if (!q.trim()) return
    setError('')
    setSearching(true)
    try { setResults(await searchCities(q.trim())) } catch (err) { setError(err.message); setResults(null) } finally { setSearching(false) }
  }

  return (
    <Dialog title="Add location" onClose={onClose}>
      <form onSubmit={search} className="panel-form">
        <input placeholder="City" aria-label="City" value={q} autoFocus onChange={(e) => setQ(e.target.value)} />
        <button className="btn btn-primary" type="submit" disabled={!q.trim() || searching}>Search</button>
      </form>
      {searching && <Loading label="cities" className="mt-8" />}
      <ErrorText message={error} className="mt-8" />
      {results?.length === 0 && <p className="text-secondary mt-8">No match.</p>}
      {results?.length > 0 && (
        <div className="lines one mt-8">
          {results.map((r) => (
            <div key={`${r.lat},${r.lon}`} className="line clickable" {...clickable(() => onAdd(r))}>
              <div className="row-text"><div>{r.name}</div><div className="list-sub">{r.region}</div></div>
            </div>
          ))}
        </div>
      )}
    </Dialog>
  )
}

export default function Prayer() {
  const now = useNow()
  const [locations, setLocations] = useState(loadCards)
  const [adding, setAdding] = useState(false)

  const update = (next) => { setLocations(next); saveCards(next) }
  const change = (id, patch) => update(locations.map((l) => (l.id === id ? { ...l, ...patch } : l)))
  const remove = (id) => update(locations.filter((l) => l.id !== id))
  const add = (city) => {
    update([...locations, { id: Math.random().toString(36).slice(2, 10), city, alerts: {} }])
    setAdding(false)
  }
  const addButton = <button className="btn btn-primary" onClick={() => setAdding(true)}><Plus /> Add location</button>

  return (
    <PageShell title="Prayer times" actions={locations.length > 0 && addButton}>
      {locations.length === 0 && <EmptyState icon={Clock} title="No locations yet" action={addButton}>Add your city to see its times and set reminders.</EmptyState>}
      <div className="board">
        {locations.map((l) => (
          <LocationPanel key={l.id} location={l} now={now}
            onChange={(patch) => change(l.id, patch)} onRemove={() => remove(l.id)} />
        ))}
      </div>
      {adding && <AddLocationDialog onAdd={add} onClose={() => setAdding(false)} />}
    </PageShell>
  )
}
