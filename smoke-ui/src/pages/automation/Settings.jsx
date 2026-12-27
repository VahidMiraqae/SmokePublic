import { useState } from 'react'
import { Save, ChevronRight, ChevronDown } from 'lucide-react'
import { managerApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import Loading from '../../components/Loading.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import { useResource } from '../../lib/useResource.js'
import Field from '../../components/Field.jsx'

export default function Settings() {
  // The form shows only what the server really answered. An empty form after a failed load could be saved over the settings.
  const { data: settings, setData: setSettings, error, reload } = useResource(() => managerApi.getSettings().then((data) => data || {}))
  const [saving, setSaving] = useState(false)
  const [showAdvanced, setShowAdvanced] = useState(false)
  const toast = useToast()

  const set = (key, value) => setSettings({ ...settings, [key]: value })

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

  if (!settings) return error ? <ErrorText message={error} prefix="Could not load the settings: " onRetry={reload} /> : <Loading label="settings" />

  return (
    <div>
      <div className="flex-between mb-16">
        <span className="text-secondary">Automation Manager service configuration.</span>
        <button className="btn btn-primary" onClick={handleSave} disabled={saving}>
          <Save /> Save
        </button>
      </div>

      <div className="form-section">
        <h2 className="section-title">Default notifications</h2>
        <div className="form-checks">
          <label>
            <input type="checkbox" checked={settings.defaultNotifyOnSuccess === 'true'}
              onChange={(e) => set('defaultNotifyOnSuccess', e.target.checked ? 'true' : 'false')} />
            On success
          </label>
          <label>
            <input type="checkbox" checked={settings.defaultNotifyOnFailure === 'true'}
              onChange={(e) => set('defaultNotifyOnFailure', e.target.checked ? 'true' : 'false')} />
            On failure
          </label>
        </div>
      </div>

      <div className="form-section">
        <button className="btn btn-ghost btn-sm" onClick={() => setShowAdvanced((v) => !v)}>
          {showAdvanced ? <ChevronDown /> : <ChevronRight />}
          Advanced
        </button>

        {showAdvanced && (
          <div className="mt-16">
            <Field label="Default throttle (seconds)">
              <input type="number" value={settings.defaultThrottleSeconds || '300'} onChange={(e) => set('defaultThrottleSeconds', e.target.value)} />
            </Field>
            <Field label="Log retention (days)" hint="Log files and records older than this are deleted automatically.">
              <input type="number" value={settings.logRetentionDays || '30'} onChange={(e) => set('logRetentionDays', e.target.value)} />
            </Field>
          </div>
        )}
      </div>
    </div>
  )
}
