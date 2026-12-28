import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import JobList from './JobList.jsx'
import Sessions from './Sessions.jsx'
import Settings from './Settings.jsx'

const TABS = [
  { key: 'jobs', label: 'Jobs' },
  { key: 'workflows', label: 'Workflows' },
  { key: 'sessions', label: 'Runs' },
  { key: 'settings', label: 'Settings' },
]

// Single Automation surface. Jobs, workflows, run history, and service settings live here as in-page views, so common
// tasks never require leaving the page. The tab is kept in the URL so pages outside it, like the workflow designer, can
// come back to the tab they were opened from. Each tab draws the page itself, so its actions sit in the title row;
// `frame` is what all of them have in common.
export default function Automation() {
  const [searchParams, setSearchParams] = useSearchParams()
  const requested = searchParams.get('tab')
  const [tab, setTab] = useState(TABS.some((t) => t.key === requested) ? requested : 'jobs')

  function changeTab(next) {
    setTab(next)
    setSearchParams(next === 'jobs' ? {} : { tab: next }, { replace: true })
  }

  const frame = {
    title: 'Automation',
    subtitle: 'Jobs run on a trigger, workflows when you start them. Every run is under Runs.',
    sections: TABS,
    activeSection: tab,
    onSectionChange: changeTab,
  }
  if (tab === 'workflows') return <JobList key="workflows" frame={frame} kind="workflow" onShowRuns={() => changeTab('sessions')} />
  if (tab === 'sessions') return <Sessions frame={frame} />
  if (tab === 'settings') return <Settings frame={frame} />
  return <JobList key="jobs" frame={frame} kind="job" onShowRuns={() => changeTab('sessions')} />
}
