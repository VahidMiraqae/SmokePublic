import { useState } from 'react'
import { Minus, Plus, X } from 'lucide-react'
import ErrorText from '../../components/ErrorText.jsx'
import Panel, { PanelRow } from '../../components/Panel.jsx'
import { gatewayApi } from '../../api.js'

// The admission page: the operator IPs (clients haproxy routes to the uncapped operator backend)
// and the shared cap (how many of the other clients may hold an engine connection at once). Both
// ride every snapshot; both changes are one SSH command the server validates with "haproxy -c"
// before it reloads. Nothing here sends a model request.

const isIp = (text) => /^\d{1,3}(\.\d{1,3}){3}$/.test(text) && text.split('.').every((p) => Number(p) <= 255)
const MAX = 64

export default function GatewayOperators({ view, settings, busy, setBusy, onApplied }) {
  const [typed, setTyped] = useState('')
  const [cap, setCap] = useState('')
  const [listError, setListError] = useState('')
  const [capError, setCapError] = useState('')
  const operators = view?.operators ?? []
  const traffic = view?.traffic ?? []

  // The shared cap is the maxconn of the shared backend. haproxy reports it on that row's limit,
  // so the page reads the live value rather than assuming what the config says. A limit of 0 means
  // haproxy says "no maxconn" - as unknown as a missing row.
  const sharedRow = (view?.queues ?? []).find((q) => q.name.startsWith('gateway_shared'))
  const sharedMax = sharedRow?.limit > 0 ? sharedRow.limit : null

  // Who sent requests lately and is not on the list yet, the busiest first.
  const candidates = traffic.filter((t) => t.ip && !operators.includes(t.ip)).sort((a, b) => b.count - a.count)

  const run = async (setError, call, done) => {
    setBusy(true)
    setError('')
    try {
      onApplied(await call())
      done()
    } catch (e) {
      setError(e.message)
    } finally {
      setBusy(false)
    }
  }
  const change = (action, ip) => run(setListError, () => gatewayApi.setOperators({ action, ip }), () => setTyped(''))
  const setCapTo = (n) => run(setCapError, () => gatewayApi.setSharedMax(n), () => setCap(''))
  const capOk = /^\d+$/.test(cap) && Number(cap) >= 1 && Number(cap) <= MAX

  return (
    <div className="board wide">
      <Panel title={<>Operators<span className="panel-count">{operators.length}</span></>}
        info="These clients never wait behind the others. The server checks every change before it takes it. An empty list is fine: no one matches the operator rule, so every request goes to the shared backend.">
        <form className="panel-form" onSubmit={(e) => { e.preventDefault(); if (isIp(typed)) change('add', typed) }}>
          <input className="mono" list="gw-seen" placeholder="IPv4 address" aria-label="IPv4 address" spellCheck={false}
            value={typed} disabled={busy} onChange={(e) => setTyped(e.target.value.trim())} />
          <button className="btn btn-secondary btn-icon" title="Add operator" aria-label="Add operator" disabled={busy || !isIp(typed)}><Plus /></button>
          <datalist id="gw-seen">{candidates.map((t) => <option key={t.ip} value={t.ip}>{t.name}</option>)}</datalist>
        </form>
        <ErrorText message={listError} />
        <div className="panel-list">
          {operators.map((ip) => (
            <div key={ip} className="panel-item">
              <span className="panel-item-name"><span className="mono">{ip}</span> <span className="hint">{traffic.find((t) => t.ip === ip)?.name}</span></span>
              <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Remove" aria-label={`Remove ${ip}`} disabled={busy} onClick={() => change('rm', ip)}><X /></button>
            </div>
          ))}
        </div>
        {operators.length === 0 && <div className="text-secondary">The last read had no list of operators.</div>}
        {candidates.length > 0 && (
          <>
            <div className="panel-group">Seen in the last {settings.trafficMinutes} minutes</div>
            <div className="chips">
              {candidates.map((t) => (
                <button key={t.ip} className="chip" title={`${t.ip}, ${t.count} requests`} disabled={busy} onClick={() => change('add', t.ip)}><Plus /> {t.name || t.ip}</button>
              ))}
            </div>
          </>
        )}
      </Panel>

      <Panel title="Everyone else"
        info="How many of the other clients may be served at the same time; the rest of the slots stay free for the operators. A change takes a couple of seconds.">
        <PanelRow label="At the same time">
          <span className="input-row">
            <button className="btn btn-secondary btn-sm btn-icon" title="One fewer" aria-label="One fewer" disabled={busy || sharedMax == null || sharedMax <= 1} onClick={() => setCapTo(sharedMax - 1)}><Minus /></button>
            <span className="stat">{sharedMax ?? '—'}</span>
            <button className="btn btn-secondary btn-sm btn-icon" title="One more" aria-label="One more" disabled={busy || sharedMax == null || sharedMax >= MAX} onClick={() => setCapTo(sharedMax + 1)}><Plus /></button>
          </span>
        </PanelRow>
        <PanelRow label="Set to">
          <form className="input-row" onSubmit={(e) => { e.preventDefault(); if (capOk) setCapTo(Number(cap)) }}>
            <input className="usage-num" inputMode="numeric" placeholder={`1–${MAX}`} aria-label="Set to" value={cap} disabled={busy} onChange={(e) => setCap(e.target.value.trim())} />
            <button className="btn btn-secondary" disabled={busy || !capOk}>Set</button>
          </form>
        </PanelRow>
        {sharedMax == null && <div className="text-secondary">The last read did not say what it is now.</div>}
        <ErrorText message={capError} />
      </Panel>
    </div>
  )
}
