import PageShell from '../components/PageShell.jsx'
import PagePending from '../components/PagePending.jsx'
import { useToast } from '../components/Toast.jsx'
import { useResource } from '../lib/useResource.js'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { homeLink, navGroups } from '../sections.js'
import { lanApi } from '../api.js'
import { sectionKey } from '../lib/lanNav.js'

// Automation runs inside Smoke (same loopback-only port), and this page is not shared either.
const NOT_SHARABLE = new Set(['automation', 'lan'])

const groups = [
  { label: null, links: [homeLink] },
  ...navGroups,
].map((g) => ({ ...g, links: g.links.filter((l) => !NOT_SHARABLE.has(sectionKey(l.to))) }))

export default function LanAccess() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  // Set of section keys
  const { data: checked, setData: setChecked, error, reload } = useResource(() => lanApi.get().then((r) => new Set(r.allowed)))

  if (!checked) return <PagePending title="LAN access" label="LAN access" error={error} onRetry={reload} />

  const toggle = (key) => {
    const next = new Set(checked)
    if (next.has(key)) next.delete(key)
    else next.add(key)
    setChecked(next)
  }

  return (
    <PageShell
      title="LAN access"
      actions={<button className="btn btn-primary" disabled={busy} onClick={() => run(() => lanApi.save([...checked]))}>Save</button>}
    >
      <div title={`Other PCs on the network can open this PC's address on port 5253 and see the checked sections. No token is needed.`}>
        {groups.map((group) => (
          <div key={group.label ?? 'home'}>
            {group.label && <div className="nav-group-title">{group.label}</div>}
            {group.links.map((link) => {
              const key = sectionKey(link.to)
              return (
                <label key={key} className="flex gap-8 items-center" style={{ marginBottom: 8 }}>
                  <input type="checkbox" checked={checked.has(key)} disabled={busy} onChange={() => toggle(key)} />
                  {link.label}
                </label>
              )
            })}
          </div>
        ))}
      </div>
    </PageShell>
  )
}
