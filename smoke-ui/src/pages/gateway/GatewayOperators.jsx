import { useState } from 'react'
import { Plus, X } from 'lucide-react'
import ErrorText from '../../components/ErrorText.jsx'
import { gatewayApi } from '../../api.js'

// The operator list: the client IPs haproxy routes to the uncapped gateway_operator backend,
// so those never queue behind everyone else. The current list rides every snapshot; a change
// is one SSH command the server validates with "haproxy -c" before it reloads. Nothing here
// sends a model request.

const IP = /^\d{1,3}(\.\d{1,3}){3}$/

export default function GatewayOperators({ view, settings, busy, setBusy, onApplied }) {
  const operators = view?.operators ?? []
  const listed = new Set(operators)

  // The dropdown: who sent requests inside the traffic window (the Settings tab's window,
  // 20 min by default), minus the ones already listed. Names come from the client map.
  const candidates = (view?.traffic ?? [])
    .filter((t) => t.ip && !listed.has(t.ip))
    .sort((a, b) => b.count - a.count)

  const [pick, setPick] = useState('')
  const [typed, setTyped] = useState('')
  const [changeError, setChangeError] = useState(null)

  const change = async (action, ip) => {
    if (!ip) return
    setBusy(true)
    setChangeError(null)
    try {
      const r = await gatewayApi.setOperators({ action, ip })
      onApplied(r)
      setPick('')
      setTyped('')
    } catch (e) {
      setChangeError(e.message)
    } finally {
      setBusy(false)
    }
  }

  const typedOk = IP.test(typed) && typed.split('.').every((p) => Number(p) <= 255)

  return (
    <section className="section" style={{ maxWidth: 620 }}>
      <h2 className="section-title">
        Operator IPs
        <span className="gw-sub">{operators.length} of them</span>
      </h2>
      <p className="gw-sub" style={{ marginBottom: 10 }}>
        These clients reach the model without ever queueing behind the others. One press adds or
        removes one IP; the server refuses a change haproxy would not take, and always keeps at
        least one operator.
      </p>

      <div className="gw-rows">
        <div className="gw-row gw-cols-operator gw-head"><span>address</span><span>client</span><span /></div>
        {operators.map((ip) => {
          const known = (view?.traffic ?? []).find((t) => t.ip === ip)
          return (
            <div key={ip} className="gw-row gw-cols-operator">
              <span className="mono">{ip}</span>
              <span className="gw-sub">{known?.name || ''}</span>
              <button className="btn btn-secondary" title={`remove ${ip}`} disabled={busy}
                onClick={() => change('rm', ip)}>
                <X /> remove
              </button>
            </div>
          )
        })}
        {operators.length === 0 && <p className="gw-sub">the snapshot carried no operator list.</p>}
      </div>

      <div className="flex gap-6 items-center wrap" style={{ marginTop: 14 }}>
        <select className="input" style={{ width: 300 }} value={pick} disabled={busy}
          onChange={(e) => setPick(e.target.value)}>
          <option value="">IP seen in the last {settings?.trafficMinutes ?? 20} min…</option>
          {candidates.map((t) => (
            <option key={t.ip} value={t.ip}>
              {t.ip}{t.name ? ` — ${t.name}` : ''} · {t.count} req
            </option>
          ))}
        </select>
        <button className="btn btn-primary" disabled={busy || !pick} onClick={() => change('add', pick)}>
          <Plus /> Add
        </button>
      </div>

      <div className="flex gap-6 items-center wrap" style={{ marginTop: 10 }}>
        <input className="input mono" style={{ width: 300 }} placeholder="or any IPv4 address"
          value={typed} disabled={busy}
          onChange={(e) => setTyped(e.target.value.trim())}
          onKeyDown={(e) => e.key === 'Enter' && typedOk && change('add', typed)} />
        <button className="btn btn-secondary" disabled={busy || !typedOk} onClick={() => change('add', typed)}>
          <Plus /> Add
        </button>
      </div>

      <ErrorText message={changeError ?? ''} />
    </section>
  )
}
