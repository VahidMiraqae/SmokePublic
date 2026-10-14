import { useState, useEffect } from 'react'
import { Save, ChevronRight, ChevronDown } from 'lucide-react'
import { managerApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'

export default function Settings() {
  const [settings, setSettings] = useState({})
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [showAdvanced, setShowAdvanced] = useState(false)
  const toast = useToast()

  useEffect(() => {
    managerApi.getSettings()
      .then((data) => setSettings(data || {}))
      .catch((e) => toast(e.message, 'error'))
      .finally(() => setLoading(false))
  }, [])

  const set = (key, value) => setSettings((prev) => ({ ...prev, [key]: value }))

  async function handleSave() {
    setSaving(true)
    try {
      await managerApi.updateSettings(settings)
      toast('Settings saved')
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setSaving(false)
    }
  }

  if (loading) return <p className="text-secondary">Loading settings…</p>

  return (
    <div>
      <div className="flex-between mb-16">
        <span className="text-secondary">Automation Manager service configuration.</span>
        <button className="btn btn-primary btn-icon" onClick={handleSave} disabled={saving} title="Save">
          <Save />
        </button>
      </div>

      <div className="section">
        <h2 className="section-title">Service</h2>
        <div className="field">
          <label>Port</label>
          <input type="number" value={settings.port || '5252'} onChange={(e) => set('port', e.target.value)} />
          <div className="hint">Requires a restart to take effect.</div>
        </div>
        <div className="field">
          <label>Shutdown timeout (seconds)</label>
          <input type="number" value={settings.shutdownTimeoutSeconds || '30'} onChange={(e) => set('shutdownTimeoutSeconds', e.target.value)} />
          <div className="hint">Max time to wait for running sessions during shutdown.</div>
        </div>
      </div>

      <div className="section">
        <h2 className="section-title">Default notifications</h2>
        <div className="field">
          <label className="flex gap-8 items-center" style={{ fontWeight: 400 }}>
            <input type="checkbox" checked={settings.defaultNotifyOnSuccess === 'true'}
              onChange={(e) => set('defaultNotifyOnSuccess', e.target.checked ? 'true' : 'false')} />
            On success
          </label>
        </div>
        <div className="field">
          <label className="flex gap-8 items-center" style={{ fontWeight: 400 }}>
            <input type="checkbox" checked={settings.defaultNotifyOnFailure === 'true'}
              onChange={(e) => set('defaultNotifyOnFailure', e.target.checked ? 'true' : 'false')} />
            On failure
          </label>
        </div>
      </div>

      <div className="section">
        <button className="btn btn-secondary btn-icon" onClick={() => setShowAdvanced((v) => !v)} title={showAdvanced ? 'Hide advanced settings' : 'Show advanced settings'}>
          {showAdvanced ? <ChevronDown /> : <ChevronRight />}
        </button>

        {showAdvanced && (
          <div className="mt-16">
            <div className="field">
              <label>Default throttle (seconds)</label>
              <input type="number" value={settings.defaultThrottleSeconds || '300'} onChange={(e) => set('defaultThrottleSeconds', e.target.value)} />
            </div>
            <div className="field">
              <label>Log retention (days)</label>
              <input type="number" value={settings.logRetentionDays || '30'} onChange={(e) => set('logRetentionDays', e.target.value)} />
              <div className="hint">Log files and records older than this are deleted automatically.</div>
            </div>
          </div>
        )}
      </div>
    </div>
  )
}
