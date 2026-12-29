import Panel from '../../components/Panel.jsx'
import GatewayHistory from './GatewayHistory.jsx'

// The live half of the AI gateway page: everything comes from one snapshot the backend read
// over SSH, so this component only draws it. Names on busy slots are joins, not tags: the
// mark says how sure it is, and the note next to it says why.

const fmt = (n) => (n == null ? '—' : Math.round(n).toLocaleString('en-US'))
const one = (n) => (n == null ? '—' : n.toFixed(1))
const hold = (ms) => (ms >= 1000 ? `${(ms / 1000).toFixed(1)} s` : `${ms} ms`)
const count = (n) => <span className="panel-count">{n}</span>

export default function GatewayLive({ view, settings }) {
  const { header: h, memory, cpu, gpus, slots, queues, services, totals } = view
  const swap = memory?.swapTotal > 0 ? memory.swapUsed / memory.swapTotal : null

  return (
    <>
      <div className="board stretch">
        <Panel title="Speed" info="Tokens per second over the last reads. The dashed line is the average.">
          <div className="gw-speed">
            <span className="stat-lg">{h?.tokS > 0.05 ? fmt(h.tokS) : '—'}</span>
            <span className="text-secondary">tok/s</span>
            {h?.running > 0 && <span className="tag gw-warn">{h.phase}</span>}
          </div>
          <Spark points={view.history} />
          {h ? (
            <dl className="facts">
              <div><dt>Slots in use</dt><dd>{h.running} of {h.slots}</dd></div>
              <div><dt>Requests since start</dt><dd>{fmt(h.requests)}</dd></div>
              <div><dt>Waiting in the engine</dt><dd>{h.strataQueue}</dd></div>
              {h.model && <div><dt>Model</dt><dd>{h.model}</dd></div>}
              {h.engine && <div><dt>Engine</dt><dd>{h.engine}</dd></div>}
            </dl>
          ) : <div className="text-secondary">The engine reported nothing.</div>}
        </Panel>

        <Panel title="Hardware">
          {cpu && (
            <Meter label="CPU" value={cpu.usagePct / 100}
              tone={cpu.usagePct > 85 ? 'gw-bad' : cpu.usagePct > 60 ? 'gw-warn' : ''}
              text={`${one(cpu.usagePct)}%`} />
          )}
          {memory && (
            <Meter label="RAM" value={memory.ramUsed / Math.max(1, memory.ramTotal)}
              text={`${one(memory.ramUsed)} of ${one(memory.ramTotal)} GiB, ${one(memory.ramAvail)} free`} />
          )}
          {swap !== null && (
            <Meter label="Swap" value={swap} tone={swap > 0.5 ? 'gw-bad' : memory.swapUsed > 0.1 ? 'gw-warn' : ''}
              text={`${one(memory.swapUsed)} of ${one(memory.swapTotal)} GiB`} />
          )}
          {gpus.map((g, i) => <Gpu key={g.index ?? i} gpu={g} />)}
          {!memory && !cpu && gpus.length === 0 && <div className="text-secondary">Not reported.</div>}
        </Panel>

        <Panel title="Queues" info="What waits in front of the engine. A request held by a limit has not failed: it is served as soon as a slot is free.">
          {queues.length > 0 && (
            <table className="gw-table">
              <thead><tr><th>Queue</th><th>Running</th><th>Waiting</th><th title="Since the last reload">Longest</th></tr></thead>
              <tbody>
                {queues.map((q) => (
                  <tr key={q.name}><td>{q.name}</td><td>{q.running}/{q.limit}</td><td className={q.waiting > 0 ? 'gw-warn' : ''}>{q.waiting}</td><td>{q.deepest}</td></tr>
                ))}
              </tbody>
            </table>
          )}
          {queues.length === 0 && <div className="text-secondary">Not reported.</div>}
          <dl className="facts">
            <div><dt>Requests today</dt><dd>{fmt(totals.requestsToday)}</dd></div>
            <div><dt>Held by a limit</dt><dd>{fmt(totals.heldByCap)}</dd></div>
            {totals.longestHoldMs > 0 && <div><dt>Longest hold</dt><dd>{hold(totals.longestHoldMs)}</dd></div>}
          </dl>
        </Panel>
      </div>

      <div className="gw-gap">
        <Panel title={<>Slots{count(slots.length)}</>}>
          <div className="gw-slots">{slots.map((s) => <Slot key={s.title} slot={s} />)}</div>
          {slots.length === 0 && <div className="text-secondary">No slots in this read.</div>}
        </Panel>
      </div>

      <div className="board gw-gap stretch">
        <GatewayHistory today={view.today} clients={view.clientsDay} />
        <Clients view={view} minutes={settings.trafficMinutes} />
        <Panel title="Services">
          <div className="panel-list">
            {services.map((s) => (
              <div key={s.name} className="panel-item">
                <span className="panel-item-name">{s.name}</span>
                <span className={s.ok ? 'gw-ok' : 'gw-bad'}>{s.state || 'gone'}</span>
              </div>
            ))}
          </div>
          {services.length === 0 && <div className="text-secondary">Not reported.</div>}
          {view.monitor && <div className="hint mono">{view.monitor}</div>}
        </Panel>
      </div>
    </>
  )
}

// Who is connected and who sent requests lately, one row per address.
function Clients({ view, minutes }) {
  const rows = new Map()
  for (const c of view.clients) rows.set(c.ip, { ip: c.ip, name: c.name, sockets: c.sockets })
  for (const t of view.traffic) rows.set(t.ip, { ip: t.ip, sockets: 0, ...rows.get(t.ip), name: rows.get(t.ip)?.name || t.name, count: t.count, lastAt: t.lastAt })
  const list = [...rows.values()].sort((a, b) => (b.count ?? 0) - (a.count ?? 0) || b.sockets - a.sockets)
  return (
    <Panel title={<>Clients{count(list.length)}</>} info={`Requests are counted over the last ${minutes} minutes.`}>
      {list.length > 0 ? (
        <table className="gw-table">
          <thead><tr><th>Client</th><th>Connections</th><th>Requests</th><th>Last</th></tr></thead>
          <tbody>
            {list.map((c) => (
              <tr key={c.ip}><td>{c.name && <>{c.name} </>}<span className="hint mono">{c.ip}</span></td><td>{c.sockets}</td><td>{c.count ?? 0}</td><td>{c.lastAt ?? '—'}</td></tr>
            ))}
          </tbody>
        </table>
      ) : <div className="text-secondary">None.</div>}
    </Panel>
  )
}

function Slot({ slot }) {
  return (
    <article className={`item-card gw-slot${slot.busy ? '' : ' gw-idle'}`}>
      <header>
        <strong>{slot.title}</strong>
        <span className={`tag gw-${slot.tone}`}>{slot.state}</span>
      </header>
      {slot.busy ? (
        <>
          {/* The bar comes first, right under the header, so it sits on the same line as the
              idle cards' bar; the token count follows on the line where the idle cards show
              "tokens cached", and the rate rides under them. */}
          <Track value={slot.speedPct / 100} />
          <div className="hint">{fmt(slot.promptTokens)} in · {fmt(slot.generated)} out · {Math.round(slot.elapsedS ?? 0)} s</div>
          <div><span className="stat">{one(slot.tokS)}</span> <span className="hint">tok/s</span></div>
        </>
      ) : (
        <>
          <Track value={slot.kvPct / 100} quiet />
          <div className="hint">{fmt(slot.heldTokens)} tokens cached</div>
        </>
      )}
      {slot.attrib && <Attrib attrib={slot.attrib} />}
    </article>
  )
}

// The name on a slot, coloured by how sure the join is: = for a strong one, ? for a guess.
function Attrib({ attrib }) {
  const tone = attrib.level === 'confident' ? 'gw-ok' : attrib.level === 'unknown' ? 'gw-dim' : 'gw-warn'
  const mark = attrib.level === 'confident' ? '=' : attrib.level === 'not' ? '≠' : '?'
  return (
    <div className={`gw-attrib ${tone}`} title={[attrib.name, attrib.note].filter(Boolean).join(': ')}>
      {attrib.name && <strong>{mark} {attrib.name}{attrib.alt ? ` or ${attrib.alt}?` : ''} </strong>}
      <span className="hint">{attrib.note}</span>
    </div>
  )
}

const Track = ({ value, quiet }) => (
  <div className={`usage-bar gw-track${quiet ? ' quiet' : ''}`}><div className="usage-bar-fill" style={{ width: `${Math.max(0, Math.min(1, value || 0)) * 100}%` }} /></div>
)

function Meter({ label, value, text, tone = '' }) {
  return (
    <div>
      <div className="gw-meter"><span>{label}</span><span className={`hint ${tone}`}>{text}</span></div>
      <Track value={value} />
    </div>
  )
}

// One GPU as the driver reports it. A value the card does not report is left out instead of guessed, and a nearly
// full memory or a hot card is coloured, nothing else is.
function Gpu({ gpu }) {
  const gib = (mib) => (mib / 1024).toFixed(1)
  const memory = gpu.memUsedMiB != null && gpu.memTotalMiB > 0 ? gpu.memUsedMiB / gpu.memTotalMiB : null
  return (
    <div className="gw-gpu">
      <div className="gw-meter">
        <strong>{gpu.index != null ? `GPU ${gpu.index} · ${gpu.name}` : gpu.name}</strong>
        <span className="hint">
          {gpu.tempC != null && <span className={gpu.tempC >= 85 ? 'gw-warn' : ''}>{Math.round(gpu.tempC)} °C</span>}
          {gpu.tempC != null && gpu.powerW != null && ' · '}
          {gpu.powerW != null && `${Math.round(gpu.powerW)} W`}
        </span>
      </div>
      {gpu.utilPct != null && <Meter label="Load" value={gpu.utilPct / 100} text={`${Math.round(gpu.utilPct)}%`} />}
      {memory !== null && <Meter label="Memory" value={memory} tone={memory > 0.9 ? 'gw-warn' : ''} text={`${gib(gpu.memUsedMiB)} of ${gib(gpu.memTotalMiB)} GiB`} />}
    </div>
  )
}

function Spark({ points }) {
  const W = 600
  const H = 60
  const values = points.map((p) => p.tokS)
  const max = Math.max(100, ...values) * 1.15
  const at = (v) => H - (H * v) / max
  const xy = values.map((v, i) => `${(W * i) / Math.max(1, values.length - 1)},${at(v).toFixed(1)}`)
  const avg = values.length ? values.reduce((a, b) => a + b, 0) / values.length : 0
  if (xy.length < 2) return null
  return (
    <div>
      <svg className="gw-spark" viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" role="img" aria-label="Tokens per second over time">
        <polygon className="gw-spark-area" points={`0,${H} ${xy.join(' ')} ${W},${H}`} />
        {avg > 0.05 && <line className="gw-spark-avg" x1="0" y1={at(avg)} x2={W} y2={at(avg)} />}
        <polyline className="gw-spark-line" points={xy.join(' ')} />
      </svg>
      <div className="hint">Average {fmt(avg)} tok/s</div>
    </div>
  )
}
