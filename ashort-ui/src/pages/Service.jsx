import { useCallback, useEffect, useState } from 'react'
import { RefreshCw, Play, Square, RotateCw } from 'lucide-react'
import { serviceApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'

export default function Service() {
  const [status, setStatus] = useState(null)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const toast = useToast()

  const refresh = useCallback(async () => {
    try {
      setStatus(await serviceApi.getStatus())
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setLoading(false)
    }
  }, [toast])

  useEffect(() => { refresh() }, [refresh])

  async function run(action, fn) {
    if (busy) return
    setBusy(true)
    try {
      const s = await fn()
      if (s && s.installed !== undefined) setStatus(s)
      else await refresh()
      toast(`${action} done.`)
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }

  if (loading) return <p className="text-secondary mt-16">Loading service\u2026</p>

  const installed = status?.installed

  return (
    <div>
      <div className="page-header">
        <div>
          <h1>Service</h1>
          <div className="subtitle">The AutomationService Windows service.</div>
        </div>
        <button className="btn btn-secondary btn-icon" onClick={refresh} disabled={busy} title="Refresh"><RefreshCw /></button>
      </div>

      <div className="section">
        <div className="list">
          <div className="list-row">
            <div className="flex gap-8 items-center">
              <span className={`dot${status?.status === 'Running' ? ' running' : ''}`} />
              <div>
                <div>{status?.status ?? 'Unknown'}</div>
                <div className="text-secondary">
                  {installed
                    ? [status?.startType && `Start: ${status.startType}`, status?.account && `Account: ${status.account}`].filter(Boolean).join(' \u00b7 ')
                    : 'Not installed'}
                </div>
              </div>
            </div>
            {installed && (
              <div className="row-actions always">
                <button className="btn btn-ghost btn-icon" onClick={() => run('Start', serviceApi.start)} disabled={busy} title="Start"><Play /></button>
                <button className="btn btn-ghost btn-icon" onClick={() => run('Stop', serviceApi.stop)} disabled={busy} title="Stop"><Square /></button>
                <button className="btn btn-ghost btn-icon" onClick={() => run('Restart', serviceApi.restart)} disabled={busy} title="Restart"><RotateCw /></button>
              </div>
            )}
          </div>
        </div>
        {status?.imagePath && <p className="text-secondary mt-8">{status.imagePath}</p>}
        {!installed && (
          <p className="text-secondary mt-8">Install, update, or remove the service from the AShort desktop app.</p>
        )}
      </div>
    </div>
  )
}
