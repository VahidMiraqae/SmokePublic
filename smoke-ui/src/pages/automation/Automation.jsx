import { useState } from 'react'
import { ListChecks, History, SlidersHorizontal } from 'lucide-react'
import PageShell from '../../components/PageShell.jsx'
import Jobs from './Jobs.jsx'
import Sessions from './Sessions.jsx'
import Settings from './Settings.jsx'

const TABS = [
  { id: 'jobs', label: 'Jobs', icon: ListChecks },
  { id: 'sessions', label: 'Sessions', icon: History },
  { id: 'settings', label: 'Settings', icon: SlidersHorizontal },
]

// Single Automation surface. Jobs, run history, and service settings live here
// as in-page views, so common tasks never require leaving the page.
export default function Automation() {
  const [tab, setTab] = useState('jobs')

  return (
    <PageShell
      title="Automation"
      subtitle="Jobs, run history, and service settings."
      sections={TABS.map((t) => ({ key: t.id, label: t.label }))}
      activeSection={tab}
      onSectionChange={setTab}
    >
      <div>
        {tab === 'jobs' && <Jobs />}
        {tab === 'sessions' && <Sessions />}
        {tab === 'settings' && <Settings />}
      </div>
    </PageShell>
  )
}
