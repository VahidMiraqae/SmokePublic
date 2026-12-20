import { useCallback, useEffect, useState } from 'react'
import { KeyRound, RefreshCw, Server } from 'lucide-react'
import PageShell from '../../components/PageShell.jsx'
import Loading from '../../components/Loading.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import { useStaleGuard } from '../../lib/useStaleGuard.js'
import { useVisibilityRefresh } from '../../lib/useVisibilityRefresh.js'
import { gatewayApi } from '../../api.js'
import GatewayLive from './GatewayLive.jsx'
import GatewayOperators from './GatewayOperators.jsx'

// The AI gateway page: a live dashboard of the model gateway on the AI server.
// Every number comes from one snapshot script run over SSH (see Smoke/AiGateway), and the
// page never sends a model request, so opening it does not take a slot.
const INTERVALS = [2, 5, 10, 15, 30, 60, 120]

export default function Gateway() {
  const [tab, setTab] = useState('live')
  const [view, setView] = useState(null)
  const [settings, setSettings] = useState(null)
  const [signIn, setSignIn] = useState(null)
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
        setSignIn(r.signIn ?? null)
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
    if (r) { setSettings(r.settings); setSignIn(r.signIn ?? null) }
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
      subtitle={`What the model gateway on ${settings.host} is doing right now. It edits only admission (who and how many) and never takes a model slot itself.`}
      sections={[{ key: 'live', label: 'Live' }, { key: 'operators', label: 'Admission' }, { key: 'settings', label: 'Settings' }]}
      activeSection={tab}
      onSectionChange={setTab}
      actions={actions}
    >
      {tab === 'live'
        ? <GatewayLive view={view} error={error} settings={settings} />
        : tab === 'operators'
          ? <GatewayOperators view={view} settings={settings} busy={busy} setBusy={setBusy}
              onApplied={(r) => { if (r.view) setView(r.view); read() }} />
          : <Settings
            settings={settings} signIn={signIn} busy={busy} setBusy={setBusy} error={error}
            onServer={(s) => setSettings(s)} onError={setError}
            onConnected={(r) => { setSettings(r.settings); setSignIn(r.signIn ?? null); setView(r.view ?? null); setError(null) }}
          />}
    </PageShell>
  )
}

function Settings({ settings, signIn, busy, setBusy, error, onServer, onError, onConnected }) {
  const [form, setForm] = useState(settings)
  const [entry, setEntry] = useState(settings.vaultEntry ?? '')
  const [account, setAccount] = useState(settings.user ?? '')
  const [password, setPassword] = useState('')
  const [savedAt, setSavedAt] = useState(null)
  const set = (key) => (e) => setForm({ ...form, [key]: e.target.value })

  const save = async () => {
    setBusy(true)
    onError(null)
    try {
      const r = await gatewayApi.saveSettings({
        ...form,
        user: account, vaultEntry: entry,
        port: Number(form.port) || 22,
        trafficMinutes: Number(form.trafficMinutes) || 20,
      })
      onServer(r.settings)
      setForm(r.settings)
      setAccount(r.settings.user)
      setEntry(r.settings.vaultEntry ?? '')
      setSavedAt(new Date().toLocaleTimeString())
    } catch (e) {
      onError(e.message)
    } finally {
      setBusy(false)
    }
  }

  // One press: the account and its password go to Smoke's Vault, and the answer is one real
  // read, so the page knows on the spot whether this PC can now see the gateway.
  const connect = async () => {
    setBusy(true)
    onError(null)
    try {
      const r = await gatewayApi.connect({ entry, user: account, password })
      onConnected(r)
      setForm(r.settings)
      setAccount(r.signIn?.user ?? account)
      setEntry(r.settings.vaultEntry ?? '')
      setPassword('')
      setSavedAt(new Date().toLocaleTimeString())
      if (!r.ok) onError(r.error)
    } catch (e) {
      onError(e.message)
    } finally {
      setBusy(false)
    }
  }

  // No Vault entry: sign in with the keys in .ssh, the way the terminal does it. An empty account asks
  // the server for the one those keys belong to, which is not the reader account Connect saved.
  const useKeys = async () => {
    setBusy(true)
    onError(null)
    try {
      const r = await gatewayApi.connect({ entry: '', user: '', password: null })
      onConnected(r)
      setForm(r.settings)
      setEntry('')
      setAccount(r.signIn?.user ?? r.settings?.user ?? account)
      setPassword('')
      if (!r.ok) onError(r.error)
    } catch (e) {
      onError(e.message)
    } finally {
      setBusy(false)
    }
  }

  const signedIn = !signIn ? '' : signIn.via === 'vault'
    ? `this PC signs in as ${signIn.user} with the Vault entry above`
    : signIn.via === 'keys'
      ? `this PC signs in as ${signIn.user} with the keys in your .ssh folder`
      : 'nothing to sign in with on this PC yet'

  return (
    <>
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
              logs, sockets and the GPU status; it sends no request to the model.
            </div>
          </div>
        </div>
        <div className="flex gap-6 items-center">
          <button className="btn btn-primary" onClick={save} disabled={busy || form.host === ''}>Save</button>
        </div>
      </section>

      <section className="section" style={{ maxWidth: 620 }}>
        <h2 className="section-title">
          Sign in
          <span className="gw-sub">{signedIn}</span>
        </h2>
        <div className="form-grid">
          <div className="field">
            <label>Vault entry</label>
            <input className="input" value={entry} onChange={(e) => setEntry(e.target.value)} />
            <div className="hint">
              The name the password is kept under in Smoke's Vault, where the other secrets of this PC live.
              The gateway settings never hold the password itself.
            </div>
          </div>
          <div className="field">
            <label>Account</label>
            <input className="input" value={account} onChange={(e) => setAccount(e.target.value)} />
            <div className="hint">
              On the AI server that is aiwho: it may run the snapshot script and change the admission
              settings (operator IPs, shared cap), and nothing else, so this password grants no shell and
              no other command. With that account the
              snapshot command above is fixed by the server itself - it runs that one command for whatever is asked.
            </div>
          </div>
          <div className="field field-wide">
            <label>Password</label>
            <input className="input" type="password" value={password} autoComplete="off"
              placeholder={signIn?.via === 'vault' ? 'already stored - type only to replace it' : 'the account password'}
              onChange={(e) => setPassword(e.target.value)} />
            <div className="hint">
              Type it once, on the PC that will watch the gateway: no SSH key and no server setup is needed there.
              Leaving it empty keeps the password that is already stored.
            </div>
          </div>
        </div>
        <div className="flex gap-6 items-center">
          <button className="btn btn-primary" onClick={connect} disabled={busy || account === ''}>
            <KeyRound /> Connect
          </button>
          <button className="btn btn-secondary" onClick={useKeys} disabled={busy}>Use my .ssh keys</button>
        </div>
        <ErrorText message={error ?? ''} />
        <p className="gw-sub" style={{ marginTop: 16, display: 'flex', gap: 8, alignItems: 'center' }}>
          <Server size={14} /> Watching this page only reads. A press on the Admission tab is the one thing
          that writes, and it changes only who and how many are admitted.
        </p>
      </section>
    </>
  )
}
