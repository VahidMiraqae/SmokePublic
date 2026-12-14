import { useCallback, useEffect, useState } from 'react'
import { RefreshCw, Server } from 'lucide-react'
import PageShell from '../../components/PageShell.jsx'
import Loading from '../../components/Loading.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import { useStaleGuard } from '../../lib/useStaleGuard.js'
import { useVisibilityRefresh } from '../../lib/useVisibilityRefresh.js'
import { gatewayApi } from '../../api.js'
import GatewayLive from './GatewayLive.jsx'

// The AI gateway page: a read-only dashboard of the model gateway on the AI server.
// Every number comes from one snapshot script run over SSH (see Smoke/AiGateway), and the
// page never sends a model request, so opening it does not take a slot.
const INTERVALS = [2, 5, 10, 15, 30, 60, 120]

export default function Gateway() {
  const [tab, setTab] = useState('live')
  const [view, setView] = useState(null)
  const [settings, setSettings] = useState(null)
  const [error, setError] = useState(null)
  const [busy, setBusy] = useState(false)
  const guard = useStaleGuard()

  const read = useCallback(
    async (api = gatewayApi.refresh) => {
      const token = guard.next()
      try {
        const r = await api()
        if (guard.isStale(token)) return
        setView(r.view ?? null)
        setError(r.error ?? null)
        setSettings(r.settings ?? null)
      } catch (e) {
        if (guard.isStale(token)) return
        setError(e.message)
      }
    },
    [guard],
  )

  const refresh = useCallback(async () => {
    setBusy(true)
    await read()
    setBusy(false)
  }, [read])

  // First paint comes from the snapshot Smoke already read, so reopening the page is instant;
  // the real read follows right after it.
  useEffect(() => {
    read(gatewayApi.state)
    read()
  }, [read])

  // The page decides how often the gateway is read: a closed page costs the server nothing.
  const every = (settings?.intervalSeconds ?? 0) * 1000
  useVisibilityRefresh(read, { ms: every })

  const changeInterval = async (seconds) => {
    setBusy(true)
    const r = await gatewayApi.saveSettings({ ...settings, intervalSeconds: Number(seconds) })
      .catch((e) => { setError(e.message); return null })
    if (r) setSettings(r.settings)
    await read()
    setBusy(false)
  }

  const actions = (
    <>
      {tab === 'live' && (
        <label className="flex gap-6 items-center">
          <span className="gw-sub">refresh every</span>
          <select className="input" style={{ width: 110 }} value={String(settings?.intervalSeconds ?? '')}
            onChange={(e) => changeInterval(e.target.value)} disabled={busy}>
            {INTERVALS.map((s) => <option key={s} value={s}>{s} s</option>)}
            <option value="0">never</option>
          </select>
        </label>
      )}
      {tab === 'live' && (
        <button className="btn btn-secondary" onClick={refresh} disabled={busy}>
          <RefreshCw /> Now
        </button>
      )}
    </>
  )

  if (!settings) {
    if (!error) return <Loading label="AI gateway" />
    return (
      <PageShell title="AI gateway" subtitle="Smoke could not read its AI gateway settings.">
        <ErrorText message={error} prefix="Could not read the settings: " />
      </PageShell>
    )
  }

  return (
    <PageShell
      title="AI gateway"
      subtitle={`What the model gateway on ${settings.host} is doing right now. Read-only: this page takes no slot.`}
      sections={[{ key: 'live', label: 'Live' }, { key: 'settings', label: 'Settings' }]}
      activeSection={tab}
      onSectionChange={setTab}
      actions={actions}
    >
      {tab === 'live'
        ? <GatewayLive view={view} error={error} settings={settings} />
        : <Settings settings={settings} setBusy={setBusy} onSaved={(s) => setSettings(s)} onError={setError} error={error} />}
    </PageShell>
  )
}

function Settings({ settings, setBusy, onSaved, onError, error }) {
  const [form, setForm] = useState(settings)
  const [savedAt, setSavedAt] = useState(null)
  const set = (key) => (e) => setForm({ ...form, [key]: e.target.value })

  const save = async () => {
    setBusy(true)
    try {
      const r = await gatewayApi.saveSettings({
        ...form,
        port: Number(form.port) || 22,
        trafficMinutes: Number(form.trafficMinutes) || 20,
      })
      onSaved(r.settings)
      setForm(r.settings)
      setSavedAt(new Date().toLocaleTimeString())
    } catch (e) {
      onError(e.message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="section" style={{ maxWidth: 620 }}>
      <h2 className="section-title">
        The server
        <span className="gw-sub">{savedAt ? `saved ${savedAt}` : ''}</span>
      </h2>
      <div className="form-grid">
        <div className="field">
          <label>Host</label>
          <input className="input" value={form.host} onChange={set('host')} />
        </div>
        <div className="field">
          <label>SSH port</label>
          <input className="input" type="number" min="1" max="65535" value={form.port} onChange={set('port')} />
        </div>
        <div className="field">
          <label>User</label>
          <input className="input" value={form.user} onChange={set('user')} />
          <div className="hint">Signs in with the keys in your .ssh folder (id_ed25519, id_rsa, id_ecdsa). A key with a pass phrase cannot be used.</div>
        </div>
        <div className="field">
          <label>Traffic window (minutes)</label>
          <input className="input" type="number" min="1" max="720" value={form.trafficMinutes} onChange={set('trafficMinutes')} />
          <div className="hint">How far back the per-client request table looks.</div>
        </div>
        <div className="field field-wide">
          <label>Snapshot command</label>
          <input className="input mono" value={form.script} onChange={set('script')} />
          <div className="hint">
            One command that prints one JSON with everything the page shows. The gateway port is bound to the
            server's own localhost, so this is the only way to read it from a PC. The command reads metrics,
            logs and sockets; it sends no request to the model.
          </div>
        </div>
      </div>
      <div className="flex gap-6 items-center">
        <button className="btn btn-primary" onClick={save} disabled={form.host === ''}>Save</button>
      </div>
      <ErrorText message={error ?? ''} />
      <p className="gw-sub" style={{ marginTop: 16, display: 'flex', gap: 8, alignItems: 'center' }}>
        <Server size={14} /> Nothing on this page writes to the gateway, so watching it never slows a request down.
      </p>
    </section>
  )
}
