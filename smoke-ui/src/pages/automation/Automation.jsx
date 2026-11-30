import { useState } from 'react'
import { ListChecks, History, SlidersHorizontal } from 'lucide-react'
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
    <div>
      <div className="page-header">
        <div>
          <h1>Automation</h1>
          <div className="subtitle">Jobs, run history, and service settings.</div>
        </div>
        <div className="segmented">
          {TABS.map((t) => (
            <button
              key={t.id}
              className={`segmented-item${tab === t.id ? ' active' : ''}`}
              onClick={() => setTab(t.id)}
            >
              <t.icon />
              {t.label}
            </button>
          ))}
        </div>
      </div>

      {tab === 'jobs' && <Jobs />}
      {tab === 'sessions' && <Sessions />}
      {tab === 'settings' && <Settings />}
    </div>
  )
}
