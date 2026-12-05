import PageShell from '../components/PageShell.jsx'
import { UsageWidget, TimeWidget, TodosWidget, SnippetsWidget } from '../components/HomeWidgets.jsx'

export default function Home() {
  return (
    <PageShell title="Home">
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: 12 }}>
        <UsageWidget />
        <TimeWidget />
        <TodosWidget />
        <SnippetsWidget />
      </div>
    </PageShell>
  )
}
