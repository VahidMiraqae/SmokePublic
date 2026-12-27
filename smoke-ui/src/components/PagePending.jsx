import PageShell from './PageShell.jsx'
import Loading from './Loading.jsx'
import EmptyState from './EmptyState.jsx'

// A page whose data is not there yet: `if (!items) return <PagePending title="Trash" label="trash" error={error} onRetry={load} />`.
// The title is already in place, so the page does not jump when the data arrives, and a load that failed says so and
// offers to try again instead of loading forever.
export default function PagePending({ title, label, error, onRetry, width }) {
  return (
    <PageShell title={title} width={width}>
      {error
        ? (
          <EmptyState tone="error" title={`Could not load ${label}`}
            action={onRetry && <button className="btn btn-secondary" onClick={onRetry}>Try again</button>}>{error}</EmptyState>
        )
        : <Loading label={label} />}
    </PageShell>
  )
}
