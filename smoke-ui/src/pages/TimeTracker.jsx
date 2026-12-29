import { ExternalLink, RefreshCw } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import Panel from '../components/Panel.jsx'
import Loading from '../components/Loading.jsx'
import ErrorText from '../components/ErrorText.jsx'
import { DayButtons, DayClock, SmokeDay, useSiteDay } from '../components/DayTracker.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { askConfirm } from '../lib/confirm.js'

const SITE = 'https://timetracker.example.com/Time'

// The Time Tracker site. It needs an account: a Vault entry named "Time Tracker".
function SitePanel() {
  const { day, error, load, act } = useSiteDay()
  const { busy, run } = useAsyncAction(useToast())
  const endDay = async () => {
    // The site asks this too, because an ended day cannot be opened again there.
    if (await askConfirm('End your day? Once ended, you cannot add more time today.', { action: 'End day' })) run(() => act('EndDay'))
  }
  return (
    <Panel title="Time Tracker site" info={'Uses the Vault entry named "Time Tracker".'}
      actions={<>
        <button className="btn btn-ghost btn-icon btn-sm" title="Refresh" aria-label="Refresh" onClick={() => run(load)} disabled={busy}><RefreshCw /></button>
        <button className="btn btn-ghost btn-icon btn-sm" title="Open the site" aria-label="Open the site" onClick={() => window.open(SITE)}><ExternalLink /></button>
      </>}>
      <ErrorText message={error} />
      {!day && !error && <Loading label="time tracker site" />}
      {day && (
        <>
          <DayClock day={day} />
          <DayButtons status={day.status} busy={busy} onStart={() => run(() => act('StartDay'))}
            onStartBreak={() => run(() => act('StartBreak'))} onEndBreak={() => run(() => act('EndBreak'))} onEnd={endDay} />
        </>
      )}
    </Panel>
  )
}

export default function TimeTracker() {
  return (
    <PageShell title="Time" subtitle="Your working day, kept in Smoke. With an account, the Time Tracker site is here too.">
      <div className="board">
        <Panel title="Smoke"><SmokeDay /></Panel>
        <SitePanel />
      </div>
    </PageShell>
  )
}
