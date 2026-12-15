import { useState } from 'react'
import { Plus, X, Minus } from 'lucide-react'
import ErrorText from '../../components/ErrorText.jsx'
import { gatewayApi } from '../../api.js'

// The admission page: the operator IPs (clients haproxy routes to the uncapped operator backend)
// and the shared cap (how many of the other clients may hold an engine connection at once). Both
// ride every snapshot; both changes are one SSH command the server validates with "haproxy -c"
// before it reloads. Nothing here sends a model request.

const IP = /^\d{1,3}(\.\d{1,3}){3}$/

export default function GatewayOperators({ view, settings, busy, setBusy, onApplied }) {
  const operators = view?.operators ?? []
  const listed = new Set(operators)

  // The shared cap is the maxconn of the shared backend. haproxy reports it on that row's limit,
  // so the page reads the live value rather than assuming what the config says. A limit of 0 means
  // haproxy says "no maxconn" - as unknown as a missing row.
  const sharedRow = (view?.queues ?? []).find((q) => q.name.startsWith('gateway_shared'))
  const sharedMax = sharedRow && sharedRow.limit > 0 ? sharedRow.limit : null
  const [cap, setCap] = useState('')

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

  const setCapTo = async (n) => {
    if (!(n >= 1 && n <= 64)) return
    setBusy(true)
    setChangeError(null)
    try {
      const r = await gatewayApi.setSharedMax(n)
      onApplied(r)
      setCap('')
    } catch (e) {
      setChangeError(e.message)
    } finally {
      setBusy(false)
    }
  }

  const typedOk = IP.test(typed) && typed.split('.').every((p) => Number(p) <= 255)
  const capOk = /^\d+$/.test(cap) && Number(cap) >= 1 && Number(cap) <= 64

  return (
    <>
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
      </section>

      <section className="section" style={{ maxWidth: 620 }}>
        <h2 className="section-title">
          Shared clients at once
          <span className="gw-sub">{sharedMax == null ? 'unknown' : `now ${sharedMax}`}</span>
        </h2>
        <p className="gw-sub" style={{ marginBottom: 10 }}>
          How many of the other (non-operator) clients may hold an engine connection at the same
          time; the rest of the slots stay free for the operators. Lower it and the shared clients
          queue more but the operators stay responsive; raise it and they share more of the engine.
        </p>

        <div className="flex gap-6 items-center wrap">
          <button className="btn btn-secondary" title="one fewer" disabled={busy || sharedMax == null || sharedMax <= 1}
            onClick={() => setCapTo(sharedMax - 1)}>
            <Minus />
          </button>
          <span className="mono" style={{ minWidth: 2, textAlign: 'center' }}>{sharedMax ?? '—'}</span>
          <button className="btn btn-secondary" title="one more" disabled={busy || sharedMax == null || sharedMax >= 64}
            onClick={() => setCapTo(sharedMax + 1)}>
            <Plus />
          </button>
          <input className="input mono" style={{ width: 90 }} placeholder="set…"
            value={cap} disabled={busy}
            onChange={(e) => setCap(e.target.value.trim())}
            onKeyDown={(e) => e.key === 'Enter' && capOk && setCapTo(Number(cap))} />
          <button className="btn btn-primary" disabled={busy || !capOk} onClick={() => setCapTo(Number(cap))}>
            Set
          </button>
        </div>
        <p className="gw-sub" style={{ marginTop: 8 }}>
          A change reloads HAProxy and may take a couple of seconds. The number is read from
          HAProxy's own stats: after a press the new value shows at once, and the next read
          confirms it from the engine.
        </p>
      </section>

      <ErrorText message={changeError ?? ''} />
    </>
  )
}
