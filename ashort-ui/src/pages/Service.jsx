import { useCallback, useEffect, useState } from 'react'
import { RefreshCw, Play, Square, RotateCw } from 'lucide-react'
import { serviceApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import Loading from '../components/Loading.jsx'
import PageHeader from '../components/PageHeader.jsx'
import StatusDot from '../components/StatusDot.jsx'
import ActionButtons from '../components/ActionButtons.jsx'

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

  if (loading) return <Loading label="service" />

  const installed = status?.installed

  return (
    <div>
      <PageHeader
        title="Service"
        subtitle="The AutomationService Windows service."
        actions={
          <button className="btn btn-secondary btn-icon" onClick={refresh} disabled={busy} title="Refresh"><RefreshCw /></button>
        }
      />

      <div className="section">
        <div className="list">
          <div className="list-row">
            <div className="flex gap-8 items-center">
              <StatusDot running={status?.status === 'Running'} />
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
              <ActionButtons
                always
                items={[
                  { key: 'start', icon: Play, title: 'Start', onClick: () => run('Start', serviceApi.start), disabled: busy },
                  { key: 'stop', icon: Square, title: 'Stop', onClick: () => run('Stop', serviceApi.stop), disabled: busy },
                  { key: 'restart', icon: RotateCw, title: 'Restart', onClick: () => run('Restart', serviceApi.restart), disabled: busy },
                ]}
              />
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
