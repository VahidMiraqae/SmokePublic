import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { ListChecks, GitBranch, History, SlidersHorizontal } from 'lucide-react'
import PageShell from '../../components/PageShell.jsx'
import Jobs from './Jobs.jsx'
import Workflows from './Workflows.jsx'
import Sessions from './Sessions.jsx'
import Settings from './Settings.jsx'

const TABS = [
  { id: 'jobs', label: 'Jobs', icon: ListChecks },
  { id: 'workflows', label: 'Workflows', icon: GitBranch },
  { id: 'sessions', label: 'Sessions', icon: History },
  { id: 'settings', label: 'Settings', icon: SlidersHorizontal },
]

// Single Automation surface. Jobs, workflows, run history, and service settings
// live here as in-page views, so common tasks never require leaving the page.
// The tab is kept in the URL so pages outside it, like the workflow designer,
// can come back to the tab they were opened from.
export default function Automation() {
  const [searchParams, setSearchParams] = useSearchParams()
  const requested = searchParams.get('tab')
  const [tab, setTab] = useState(TABS.some((t) => t.id === requested) ? requested : 'jobs')

  function changeTab(next) {
    setTab(next)
    setSearchParams(next === 'jobs' ? {} : { tab: next }, { replace: true })
  }

  return (
    <PageShell
      title="Automation"
      subtitle="Jobs, workflows, run history, and service settings."
      sections={TABS.map((t) => ({ key: t.id, label: t.label }))}
      activeSection={tab}
      onSectionChange={changeTab}
    >
      <div>
        {tab === 'jobs' && <Jobs />}
        {tab === 'workflows' && <Workflows />}
        {tab === 'sessions' && <Sessions />}
        {tab === 'settings' && <Settings />}
      </div>
    </PageShell>
  )
}
