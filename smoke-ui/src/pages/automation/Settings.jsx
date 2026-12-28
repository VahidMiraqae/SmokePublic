import { useState } from 'react'
import { managerApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import PageShell from '../../components/PageShell.jsx'
import Panel, { PanelRow } from '../../components/Panel.jsx'
import Loading from '../../components/Loading.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import { useResource } from '../../lib/useResource.js'
import { useAsyncAction } from '../../lib/useAsyncAction.js'

export default function Settings({ frame }) {
  // The form shows only what the server really answered. An empty form after a failed load could be saved over the settings.
  const { data: settings, setData, error, reload } = useResource(() => managerApi.getSettings().then((data) => data || {}))
  const [dirty, setDirty] = useState(false)
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  const set = (key, value) => { setData({ ...settings, [key]: value }); setDirty(true) }
  const save = () => run(() => managerApi.updateSettings(settings).then(() => true), { onSuccess: () => { setDirty(false); toast('Settings saved', 'success') } })

  const check = (key, label) => (
    <PanelRow label={label}>
      <input type="checkbox" aria-label={label} checked={settings[key] === 'true'} onChange={(e) => set(key, e.target.checked ? 'true' : 'false')} />
    </PanelRow>
  )
  const number = (key, label, fallback, info) => (
    <PanelRow label={label} info={info}>
      <input type="number" aria-label={label} className="num-input" value={settings[key] || fallback} onChange={(e) => set(key, e.target.value)} />
    </PanelRow>
  )

  return (
    <PageShell {...frame} actions={<button className="btn btn-primary" onClick={save} disabled={!settings || !dirty || busy}>Save</button>}>
      <ErrorText message={error} prefix="Could not load the settings: " onRetry={reload} />
      {!settings && !error && <Loading label="settings" />}
      {settings && (
        <div className="panels">
          <Panel title="Notifications" info="What a new job starts with. Each job can change it.">
            {check('defaultNotifyOnSuccess', 'On success')}
            {check('defaultNotifyOnFailure', 'On failure')}
            {number('defaultThrottleSeconds', 'Pause between two (seconds)', '300')}
          </Panel>
          <Panel title="Run history">
            {number('logRetentionDays', 'Keep for (days)', '30', 'Log files and records older than this are deleted automatically.')}
          </Panel>
        </div>
      )}
    </PageShell>
  )
}
