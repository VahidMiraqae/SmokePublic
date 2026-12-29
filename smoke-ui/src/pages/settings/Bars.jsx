import { Fragment, useEffect, useMemo, useState } from 'react'
import { barItems } from '../../sections.js'
import Panel, { PanelRow } from '../../components/Panel.jsx'
import Segmented from '../../components/Segmented.jsx'
import Info from '../../components/Info.jsx'
import { getClock, setClock } from '../../lib/barClock.js'
import { DATES, readClock, TIMES } from '../../lib/clockText.js'
import { getDockDisplay, getTopbarAlign, onTopbarChanged, setDockDisplay, setTopbarAlign } from '../../lib/topbar.js'

const ALIGN = [{ value: 'left', label: 'Left' }, { value: 'center', label: 'Center' }, { value: 'right', label: 'Right' }]
const DISPLAY = [{ value: 'icon', label: 'Icon' }, { value: 'both', label: 'Both' }, { value: 'name', label: 'Name' }]

// Everything about the top bar (the strip in this window) and the dock (the small window that stays on top), each item
// with its own switch for either place.
export default function Bars({ strip, muted, toggle, hidden, toggleIcon, busy }) {
  const [clock, setClockState] = useState(getClock)
  const [align, setAlign] = useState(getTopbarAlign)
  const [display, setDisplay] = useState(getDockDisplay)
  useEffect(() => onTopbarChanged(() => { setAlign(getTopbarAlign()); setDisplay(getDockDisplay()) }), [])
  const zones = useMemo(() => Intl.supportedValuesOf?.('timeZone') ?? [], [])
  const change = (patch) => {
    const next = readClock({ ...clock, ...patch })
    setClockState(next)
    setClock(next)
  }
  const options = (map, other) => Object.entries(map).filter(([k]) => k !== 'none' || other !== 'none')
    .map(([k, v]) => <option key={k} value={k}>{v.label}</option>)

  return (
    <Panel title="Top bar and dock"
      info="The top bar is the strip at the top of this window. The dock is the small bar that stays on top of other windows.">
      <div className="bar-items">
        <span /><span className="hint">Top bar</span><span className="hint">Dock</span>
        {barItems.map((item) => (
          <Fragment key={item.owner}>
            <span>{item.label}</span>
            <input type="checkbox" aria-label={`${item.label} in the top bar`} checked={strip.includes(item.owner)}
              disabled={busy} onChange={(e) => toggle('strip', item.owner, e.target.checked)} />
            <input type="checkbox" aria-label={`${item.label} in the dock`} checked={!muted.includes(item.owner)}
              disabled={busy} onChange={(e) => toggle('dock', item.owner, e.target.checked)} />
          </Fragment>
        ))}
      </div>

      <div className="panel-group">Date and time</div>
      <div className="bar-clock">
        <select aria-label="Date" value={clock.date} onChange={(e) => change({ date: e.target.value })}>{options(DATES, clock.time)}</select>
        <select aria-label="Time" value={clock.time} onChange={(e) => change({ time: e.target.value })}>{options(TIMES, clock.date)}</select>
        <select aria-label="Region" value={clock.zone} onChange={(e) => change({ zone: e.target.value })}>
          <option value="">This PC's region</option>
          {zones.map((z) => <option key={z} value={z}>{z.replaceAll('_', ' ')}</option>)}
        </select>
      </div>

      <div className="panel-group">Pinned shortcuts<Info>Pin a shortcut from its menu on the Shortcuts page.</Info></div>
      <PanelRow label="Place in the top bar"><Segmented label="Place in the top bar" options={ALIGN} value={align} onChange={setTopbarAlign} /></PanelRow>
      <PanelRow label="Look in the dock"><Segmented label="Look in the dock" options={DISPLAY} value={display} onChange={setDockDisplay} /></PanelRow>

      {hidden.length > 0 && (
        <>
          <div className="panel-group">Hidden dock icons<Info>Right-click an icon in the dock to hide it.</Info></div>
          {hidden.map((h) => (
            <PanelRow key={h.key} label={h.label}>
              <button className="btn btn-secondary btn-sm" onClick={() => toggleIcon(h.key, true)} disabled={busy}>Show</button>
            </PanelRow>
          ))}
        </>
      )}
    </Panel>
  )
}
