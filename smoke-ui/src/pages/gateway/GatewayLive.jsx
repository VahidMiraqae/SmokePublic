import ErrorText from '../../components/ErrorText.jsx'

// The live half of the AI gateway page: everything comes from one snapshot the backend read
// over SSH, so this component only draws it. Names on busy slots are joins, not tags: the
// badge says how sure it is, and the note next to it says why.

const fmt = (n) => (n == null ? '—' : Math.round(n).toLocaleString('en-US'))
const one = (n) => (n == null ? '—' : n.toFixed(1))

export default function GatewayLive({ view, error, settings }) {
  const h = view?.header

  return (
    <>
      <ErrorText message={error ?? ''} prefix="Last read failed: " />

      <section className="section">
        <div className="flex gap-12 items-center wrap">
          <div>
            <div className="gw-kpi">
              <b>{h && h.tokS > 0.05 ? fmt(h.tokS) : '—'}</b>
              <span>tok/s</span>
              {h && h.running > 0 && <span className="gw-badge gw-warn">{h.phase}</span>}
            </div>
            <div className="gw-sub">
              {h
                ? `${h.running} of ${h.slots} slots decoding · ${fmt(h.requests)} requests since start · strata queue ${h.strataQueue}`
                : 'the engine reported nothing'}
            </div>
            {h?.model && <div className="gw-sub">model {h.model}{h.engine ? ` · engine ${h.engine}` : ''}</div>}
          </div>
          <div className="gw-spark-box">
            <Spark points={view?.history ?? []} />
          </div>
        </div>

        {view?.memory && (
          <div className="flex gap-12 wrap" style={{ marginTop: 10 }}>
            <Bar
              label="RAM"
              pct={(view.memory.ramUsed / Math.max(1, view.memory.ramTotal)) * 100}
              text={`${view.memory.ramUsed.toFixed(1)} / ${view.memory.ramTotal.toFixed(1)} GiB used (${view.memory.ramAvail.toFixed(1)} free)`}
            />
            {view.memory.swapTotal > 0 && (
              <Bar
                label="Swap"
                pct={(view.memory.swapUsed / view.memory.swapTotal) * 100}
                text={`${view.memory.swapUsed.toFixed(1)} / ${view.memory.swapTotal.toFixed(1)} GiB used`}
                tone={view.memory.swapUsed / view.memory.swapTotal > 0.5 ? 'gw-bad' : view.memory.swapUsed > 0.1 ? 'gw-warn' : 'gw-ok'}
              />
            )}
          </div>
        )}
      </section>

      {(view?.gpus ?? []).length > 0 && (
        <section className="section">
          <h2 className="section-title">
            GPUs on the server
            <span className="gw-sub">{view.gpus.length} of them · what the driver reports</span>
          </h2>
          <div className="gw-cards">
            {view.gpus.map((g, i) => <GpuCard key={g.index ?? i} gpu={g} />)}
          </div>
        </section>
      )}

      <section className="section">
        <h2 className="section-title">
          Engine slots
          <span className="gw-sub">
            updated {view?.fetchedAt ?? '—'} · {settings?.intervalSeconds ? `refreshes every ${settings.intervalSeconds} s` : 'auto-refresh is off'}
          </span>
        </h2>
        <div className="gw-cards">
          {(view?.slots ?? []).map((s) => <SlotCard key={s.title} slot={s} />)}
        </div>
        {(view?.slots ?? []).length === 0 && <p className="gw-sub">no slots in this snapshot.</p>}
      </section>

      <div className="split">
        <div>
          <section className="section">
            <h2 className="section-title">Queues in front of the engine</h2>
            <div className="gw-rows">
              <div className="gw-row gw-head gw-cols-queue">
                <span>frontend</span><span className="gw-num-right">running</span>
                <span className="gw-num-right">waiting</span><span className="gw-num-right">deepest since reload</span>
              </div>
              {(view?.queues ?? []).map((q) => (
                <div key={q.name} className="gw-row gw-cols-queue">
                  <span>{q.name}</span>
                  <span className="gw-num-right">{q.running}/{q.limit}</span>
                  <span className={`gw-num-right${q.waiting > 0 ? ' gw-warn' : ''}`}>{q.waiting}</span>
                  <span className="gw-num-right">{q.deepest}</span>
                </div>
              ))}
              {(view?.queues ?? []).length === 0 && <p className="gw-sub">no stats socket data.</p>}
            </div>
          </section>

          <section className="section">
            <h2 className="section-title">Gateway today</h2>
            <div className="detail-grid">
              <span className="detail-label">Requests</span><span>{fmt(view?.totals.requestsToday)}</span>
              <span className="detail-label">Held by a cap</span>
              <span>{fmt(view?.totals.heldByCap)}{view?.totals.longestHoldMs ? ` · longest hold ${view.totals.longestHoldMs >= 1000 ? `${(view.totals.longestHoldMs / 1000).toFixed(1)} s` : `${view.totals.longestHoldMs} ms`}` : ''}</span>
            </div>
            <p className="gw-sub" style={{ marginTop: 8 }}>
              A held request is not a failure: it is served as soon as a shared slot frees.
            </p>
          </section>

          <section className="section">
            <h2 className="section-title">Services on the server</h2>
            <div className="gw-rows">
              {(view?.services ?? []).map((s) => (
                <div key={s.name} className="gw-row gw-cols-service">
                  <span>{s.name}</span>
                  <span className={s.ok ? 'gw-ok' : 'gw-bad'}>{s.state || 'gone'}</span>
                </div>
              ))}
            </div>
            {view?.monitor && <p className="gw-sub mono" style={{ marginTop: 8 }}>{view.monitor}</p>}
          </section>
        </div>

        <div>
          <section className="section">
            <h2 className="section-title">
              Clients with a socket open
              <span className="gw-sub">{(view?.clients ?? []).length} of them</span>
            </h2>
            <div className="gw-rows">
              <div className="gw-row gw-cols-clients gw-head"><span>client</span><span>address</span><span className="gw-num-right">sockets</span></div>
              {(view?.clients ?? []).map((c) => (
                <div key={c.ip} className="gw-row gw-cols-clients">
                  <span>{c.name}</span><span className="gw-sub mono">{c.ip}</span>
                  <span className="gw-num-right">{c.sockets}</span>
                </div>
              ))}
              {(view?.clients ?? []).length === 0 && <p className="gw-sub">none.</p>}
            </div>
          </section>

          <section className="section">
            <h2 className="section-title">
              Requests per client
              <span className="gw-sub">last {settings?.trafficMinutes ?? 20} min</span>
            </h2>
            <div className="gw-rows">
              <div className="gw-row gw-cols-traffic gw-head"><span>client</span><span>address</span><span className="gw-num-right">requests</span><span className="gw-num-right">last</span></div>
              {(view?.traffic ?? []).map((t) => (
                <div key={t.ip} className="gw-row gw-cols-traffic">
                  <span>{t.name}</span><span className="gw-sub mono">{t.ip}</span>
                  <span className="gw-num-right">{t.count}</span><span className="gw-num-right">{t.lastAt}</span>
                </div>
              ))}
              {(view?.traffic ?? []).length === 0 && <p className="gw-sub">none in this window.</p>}
            </div>
          </section>
        </div>
      </div>
    </>
  )
}

function SlotCard({ slot }) {
  return (
    <article className={`gw-card${slot.busy ? '' : ' gw-idle'}`}>
      <header className="gw-card-head">
        <span className="gw-card-title">{slot.title}</span>
        <span className={`gw-badge gw-${slot.tone}`}>{slot.state}</span>
      </header>

      {slot.busy ? (
        <>
          <div className="gw-num">{one(slot.tokS)} <span>tok/s</span></div>
          <div className="gw-bar"><i style={{ width: `${slot.speedPct}%` }} /></div>
          <div className="gw-sub">
            {fmt(slot.promptTokens)} tok in · {fmt(slot.generated)} out · {Math.round(slot.elapsedS ?? 0)} s in
          </div>
        </>
      ) : (
        <>
          <div className="gw-sub" style={{ marginTop: 6 }}>KV cached {fmt(slot.heldTokens)} tok</div>
          <div className="gw-bar gw-kv"><i style={{ width: `${slot.kvPct}%` }} /></div>
        </>
      )}

      {slot.attrib && <Attrib attrib={slot.attrib} />}
    </article>
  )
}

// The name on a slot, coloured by how sure the join is: = for a strong one, ? for a guess.
function Attrib({ attrib }) {
  const cls = attrib.level === 'confident' ? 'gw-ok' : attrib.level === 'unknown' ? 'gw-dim' : 'gw-warn'
  const mark = attrib.level === 'confident' ? '=' : attrib.level === 'not' ? '≠' : '?'
  return (
    <p className={`gw-attrib ${cls}`}>
      {attrib.name && (
        <span className="gw-attrib-name">
          {mark} {attrib.name}
          {attrib.alt ? ` or ${attrib.alt}?` : ''}
        </span>
      )}
      <span className="gw-attrib-note">({attrib.note})</span>
    </p>
  )
}

function Bar({ label, pct, text, tone = '' }) {
  const w = Math.max(0, Math.min(100, pct))
  return (
    <div className="gw-mem">
      <div className="gw-sub">{label}: <span className={tone}>{text}</span></div>
      <div className="gw-bar"><i style={{ width: `${w}%` }} /></div>
    </div>
  )
}

// One GPU as the driver reports it: utilization and VRAM as bars, temperature and power as text.
// A value the card does not report is left out instead of guessed, and a nearly full VRAM or a
// hot card is coloured, nothing else is.
function GpuCard({ gpu }) {
  const gib = (mib) => (mib / 1024).toFixed(1)
  const hasVram = gpu.memUsedMiB != null && gpu.memTotalMiB > 0
  const vramPct = hasVram ? Math.min(100, (gpu.memUsedMiB / gpu.memTotalMiB) * 100) : 0
  const vramTone = vramPct > 90 ? 'gw-warn' : ''
  const title = gpu.index != null ? `GPU ${gpu.index} · ${gpu.name}` : gpu.name

  return (
    <article className="gw-card">
      <header className="gw-card-head">
        <span className="gw-card-title">{title}</span>
        {gpu.utilPct != null && <span className="gw-badge gw-pct">{Math.round(gpu.utilPct)}%</span>}
      </header>
      <div className="gw-sub" style={{ marginTop: 6 }}>utilization</div>
      <div className="gw-bar"><i style={{ width: `${gpu.utilPct ?? 0}%` }} /></div>
      {hasVram ? (
        <>
          <div className="gw-sub">vram <span className={vramTone}>{gib(gpu.memUsedMiB)} / {gib(gpu.memTotalMiB)} GiB</span></div>
          <div className="gw-bar gw-kv"><i style={{ width: `${vramPct}%` }} /></div>
        </>
      ) : (
        <div className="gw-sub">vram not reported</div>
      )}
      {(gpu.tempC != null || gpu.powerW != null) && (
        <div className="gw-sub" style={{ marginTop: 4 }}>
          {gpu.tempC != null && <span className={gpu.tempC >= 85 ? 'gw-warn' : ''}>{Math.round(gpu.tempC)} °C</span>}
          {gpu.tempC != null && gpu.powerW != null && ' · '}
          {gpu.powerW != null && <span>{Math.round(gpu.powerW)} W</span>}
        </div>
      )}
    </article>
  )
}

// tok/s over the recent snapshots. The dashed line is the average, so a slow stretch is visible
// against the run rate instead of only against the peak.
function Spark({ points }) {
  const W = 600
  const H = 60
  const values = points.map((p) => p.tokS)
  const max = Math.max(100, ...values) * 1.15
  const at = (v) => H - (H * v) / max
  const xy = values.map((v, i) => `${(W * i) / Math.max(1, values.length - 1)},${at(v).toFixed(1)}`)
  const avg = values.length ? values.reduce((a, b) => a + b, 0) / values.length : 0

  return (
    <div>
      <svg className="gw-spark" viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" role="img" aria-label="tokens per second over time">
        {xy.length > 1 && (
          <>
            <polygon className="gw-spark-area" points={`0,${H} ${xy.join(' ')} ${W},${H}`} />
            {avg > 0.05 && <line className="gw-spark-avg" x1="0" y1={at(avg)} x2={W} y2={at(avg)} />}
            <polyline className="gw-spark-line" points={xy.join(' ')} />
          </>
        )}
      </svg>
      <div className="gw-sub">scale {fmt(max)} tok/s{avg > 0.05 ? ` · avg ${fmt(avg)} tok/s` : ''}</div>
    </div>
  )
}
