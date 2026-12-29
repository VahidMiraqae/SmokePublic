import { useCallback, useEffect, useState } from 'react'
import { RefreshCw, Server } from 'lucide-react'
import PageShell from '../../components/PageShell.jsx'
import PagePending from '../../components/PagePending.jsx'
import EmptyState from '../../components/EmptyState.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import { useStaleGuard } from '../../lib/useStaleGuard.js'
import { useVisibilityRefresh } from '../../lib/useVisibilityRefresh.js'
import { gatewayApi } from '../../api.js'
import GatewayLive from './GatewayLive.jsx'
import GatewayOperators from './GatewayOperators.jsx'
import GatewaySettings from './GatewaySettings.jsx'
import GatewayStrata from './GatewayStrata.jsx'
import GatewayImage from './GatewayImage.jsx'
import GatewayOpenCode from './GatewayOpenCode.jsx'

// The AI gateway page: a live dashboard of the model gateway on the AI server.
// Every number comes from one snapshot script run over SSH (see Smoke/AiGateway), and the
// page never sends a model request, so opening it does not take a slot.
const INTERVALS = [2, 5, 10, 15, 30, 60, 120]
// Strata, Image and OpenCode change the engine and this PC; like Admission they need a server.
const TABS = [
  { key: 'live', label: 'Live' },
  { key: 'strata', label: 'Strata' },
  { key: 'image', label: 'Image' },
  { key: 'opencode', label: 'OpenCode' },
  { key: 'operators', label: 'Admission' },
  { key: 'settings', label: 'Settings' },
]

export default function Gateway() {
  const [tab, setTab] = useState('live')
  const [view, setView] = useState(null)
  const [settings, setSettings] = useState(null)
  const [signIn, setSignIn] = useState(null)
  // The account that may change settings on the server, kept apart from the watching one.
  const [opsSignIn, setOpsSignIn] = useState(null)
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
        setOpsSignIn(r.opsSignIn ?? null)
      } catch (e) {
        if (guard.isStale(token)) return
        setError(e.message)
      }
    },
    [guard],
  )

  const refresh = async () => {
    setBusy(true)
    await read()
    setBusy(false)
  }

  // First paint comes from the snapshot Smoke already read, so reopening the page is instant;
  // the real read follows once that is drawn.
  useEffect(() => {
    read(gatewayApi.state).then(() => read())
  }, [read])

  // The page decides how often the gateway is read: a closed page costs the server nothing.
  const every = (settings?.intervalSeconds ?? 0) * 1000
  useVisibilityRefresh(() => read(), { ms: every })

  const changeInterval = async (seconds) => {
    setBusy(true)
    try {
      const r = await gatewayApi.saveSettings({ ...settings, intervalSeconds: Number(seconds) })
      setSettings(r.settings)
      setSignIn(r.signIn ?? null)
      setOpsSignIn(r.opsSignIn ?? null)
      await read()
    } catch (e) {
      setError(e.message)
    } finally {
      setBusy(false)
    }
  }

  if (!settings) return <PagePending title="AI Console" label="the gateway settings" error={error} onRetry={() => read()} />

  const actions = tab === 'live' && settings.host && (
    <>
      <select aria-label="Refresh" title="Refresh" value={String(settings.intervalSeconds ?? 0)}
        onChange={(e) => changeInterval(e.target.value)} disabled={busy}>
        {INTERVALS.map((s) => <option key={s} value={s}>Every {s} s</option>)}
        <option value="0">By hand</option>
      </select>
      <button className="btn btn-secondary btn-icon" title="Refresh now" aria-label="Refresh now" onClick={refresh} disabled={busy}><RefreshCw /></button>
    </>
  )

  return (
    <PageShell
      title="AI Console"
      subtitle="What the model gateway on the AI server is doing. Watching only reads and never takes a model slot; the other tabs change the engine settings, the image service, this PC's OpenCode, and who is admitted."
      status={settings.host && [settings.host, view?.fetchedAt && `read ${view.fetchedAt}`].filter(Boolean).join(' · ')}
      sections={TABS}
      activeSection={tab}
      onSectionChange={setTab}
      actions={actions}
    >
      {tab === 'settings' ? (
        <GatewaySettings
          settings={settings} signIn={signIn} opsSignIn={opsSignIn} busy={busy} setBusy={setBusy}
          onSaved={(r) => { setSettings(r.settings); setSignIn(r.signIn ?? null); setOpsSignIn(r.opsSignIn ?? null) }}
          onConnected={(r) => { setSettings(r.settings); setSignIn(r.signIn ?? null); setView(r.view ?? null); setError(r.ok ? null : r.error) }}
          onOpsConnected={(r) => { setOpsSignIn(r.signInSettings ?? null); setError(r.ok ? null : r.error) }}
        />
      ) : !settings.host ? (
        <EmptyState icon={Server} title="No server yet"
          action={<button className="btn btn-primary" onClick={() => setTab('settings')}>Set it up</button>}>
          Enter the address of the AI server and how to sign in.
        </EmptyState>
      ) : (
        <>
          {/* The banner is about the snapshot read, so it sits on the tabs that are made of it;
              Strata, Image and OpenCode read their own endpoints and show their own errors. */}
          {(tab === 'live' || tab === 'operators') && (
            <ErrorText message={error} prefix={view ? 'Not up to date: ' : 'Could not read the gateway: '} className="mb-16" onRetry={refresh} />
          )}
          {tab === 'live' ? (
            view && <GatewayLive view={view} settings={settings} />
          ) : tab === 'operators' ? (
            <GatewayOperators view={view} settings={settings} busy={busy} setBusy={setBusy}
              onApplied={(r) => { if (r.view) setView(r.view); read() }} />
          ) : tab === 'strata' ? (
            <GatewayStrata />
          ) : tab === 'image' ? (
            <GatewayImage />
          ) : (
            <GatewayOpenCode />
          )}
        </>
      )}
    </PageShell>
  )
}
