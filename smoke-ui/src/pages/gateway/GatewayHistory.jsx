import Panel from '../../components/Panel.jsx'

// The day so far, from the monitor's own log: the snapshot script downsamples it into
// five-minute buckets, so this panel draws the busiest in-flight count of each bucket as
// bars and each card's average utilisation as lines. Below the chart, who sent what today,
// counted from the monitor's per-minute client log - the day's total, not the recent window
// the Clients table shows next to it.

const W = 720
const H = 90

export default function GatewayHistory({ today, clients }) {
  const rows = today ?? []
  if (rows.length < 2) {
    return (
      <Panel title="Today" info="The monitor's log of today, downsampled to five minutes: in-flight requests as bars, GPU utilisation as lines.">
        <div className="text-secondary">The monitor has no log for today yet.</div>
      </Panel>
    )
  }

  const maxIn = Math.max(1, ...rows.map((r) => r.inFlight ?? 0))
  const x = (i) => (W * i) / (rows.length - 1)
  const yUtil = (u) => H - (Math.min(100, Math.max(0, u ?? 0)) / 100) * H
  const yIn = (v) => H - ((v ?? 0) / maxIn) * H
  const barW = Math.max(1, W / rows.length - 1)
  const line0 = rows.map((r, i) => `${x(i).toFixed(1)},${yUtil(r.gpu0Util).toFixed(1)}`).join(' ')
  const line1 = rows.map((r, i) => `${x(i).toFixed(1)},${yUtil(r.gpu1Util).toFixed(1)}`).join(' ')

  return (
    <Panel title="Today"
      info="The monitor's log of today, downsampled to five minutes: the busiest in-flight count of each bucket as bars, and each card's average utilisation as lines.">
      <svg className="gw-history" viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" role="img"
        aria-label="In-flight requests and GPU utilisation today">
        {rows.map((r, i) => (r.inFlight ?? 0) > 0 && (
          <rect key={i} className="gw-history-bar" x={Math.max(0, x(i) - barW / 2).toFixed(1)}
            y={yIn(r.inFlight).toFixed(1)} width={barW.toFixed(1)} height={(H - yIn(r.inFlight)).toFixed(1)} />
        ))}
        <polyline className="gw-history-line0" points={line0} />
        <polyline className="gw-history-line1" points={line1} />
      </svg>
      <div className="gw-history-legend hint">
        <span><span className="gw-history-key bar" /> in-flight (peak {maxIn})</span>
        <span><span className="gw-history-key line0" /> GPU 0 util</span>
        <span><span className="gw-history-key line1" /> GPU 1 util</span>
      </div>
      <div className="gw-history-times hint"><span>{rows[0].t}</span><span>{rows[rows.length - 1].t}</span></div>
      {clients?.length > 0 && (
        <table className="gw-table">
          <thead><tr><th>Client</th><th>Requests today</th></tr></thead>
          <tbody>
            {clients.map((c) => (
              <tr key={c.ip}>
                <td>{c.name && <>{c.name} </>}<span className="hint mono">{c.ip}</span></td>
                <td>{c.requests}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Panel>
  )
}