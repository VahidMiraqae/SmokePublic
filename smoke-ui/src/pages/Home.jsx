import PageShell from '../components/PageShell.jsx'
import { UsageWidget, TimeWidget, TodosWidget, SnippetsWidget, ClocksWidget, NotesWidget } from '../components/HomeWidgets.jsx'

export default function Home() {
  return (
    <PageShell title="Home">
      <div className="card-grid">
        <UsageWidget />
        <TimeWidget />
        <TodosWidget />
        <SnippetsWidget />
        <NotesWidget />
        <ClocksWidget />
      </div>
    </PageShell>
  )
}
