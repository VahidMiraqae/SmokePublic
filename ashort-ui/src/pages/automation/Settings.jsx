import { useState, useEffect } from 'react'
import { managerApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'

export default function Settings() {
  const [settings, setSettings] = useState({})
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const toast = useToast()

  useEffect(() => {
    managerApi.getSettings()
      .then(data => setSettings(data || {}))
      .catch(e => toast(e.message, 'error'))
      .finally(() => setLoading(false))
  }, [])

  function updateField(key, value) {
    setSettings(prev => ({ ...prev, [key]: value }))
  }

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

  if (loading) return <p className="text-center text-secondary mt-16">Loading settings...</p>

  return (
    <>
      <div className="flex-between mb-16">
        <h1>Settings</h1>
        <button className="btn btn-primary" onClick={handleSave} disabled={saving}>
          {saving ? 'Saving...' : 'Save'}
        </button>
      </div>

      <div className="card">
        <div className="card-header">Service</div>
        <div className="form-group">
          <label>Port</label>
          <input
            type="number"
            value={settings.port || '5252'}
            onChange={e => updateField('port', e.target.value)}
            placeholder="5252"
          />
          <span className="text-secondary">Port the service listens on. Requires restart to take effect.</span>
        </div>
        <div className="form-group">
          <label>Shutdown Timeout (seconds)</label>
          <input
            type="number"
            value={settings.shutdownTimeoutSeconds || '30'}
            onChange={e => updateField('shutdownTimeoutSeconds', e.target.value)}
            placeholder="30"
          />
          <span className="text-secondary">Maximum time to wait for running sessions to complete during shutdown.</span>
        </div>
      </div>

      <div className="card">
        <div className="card-header">Default Notifications</div>
        <div className="form-group">
          <label>
            <input type="checkbox" checked={settings.defaultNotifyOnSuccess === 'true'}
              onChange={e => updateField('defaultNotifyOnSuccess', e.target.checked ? 'true' : 'false')}
              style={{ width: 'auto', marginRight: 8 }} />
            On Success
          </label>
        </div>
        <div className="form-group">
          <label>
            <input type="checkbox" checked={settings.defaultNotifyOnFailure === 'true'}
              onChange={e => updateField('defaultNotifyOnFailure', e.target.checked ? 'true' : 'false')}
              style={{ width: 'auto', marginRight: 8 }} />
            On Failure
          </label>
        </div>
        <div className="form-group">
          <label>Default Throttle (seconds)</label>
          <input
            type="number"
            value={settings.defaultThrottleSeconds || '300'}
            onChange={e => updateField('defaultThrottleSeconds', e.target.value)}
            placeholder="300"
          />
        </div>
      </div>

      <div className="card">
        <div className="card-header">Logs</div>
        <div className="form-group">
          <label>Log Retention (days)</label>
          <input
            type="number"
            value={settings.logRetentionDays || '30'}
            onChange={e => updateField('logRetentionDays', e.target.value)}
            placeholder="30"
          />
          <span className="text-secondary">Log files and database records older than this will be automatically deleted.</span>
        </div>
      </div>
    </>
  )
}
