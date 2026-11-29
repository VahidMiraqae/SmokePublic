import { useEffect, useState } from 'react'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { homeLink, navGroups, settingsLinks } from '../sections.js'
import { lanApi } from '../api.js'
import { sectionKey } from '../lib/lanNav.js'

// Automation runs inside AShort (same loopback-only port), and this page is not shared either.
const NOT_SHARABLE = new Set(['automation', 'lan'])

const groups = [
  { label: null, links: [homeLink] },
  ...navGroups,
  { label: 'Admin pages', links: settingsLinks },
].map((g) => ({ ...g, links: g.links.filter((l) => !NOT_SHARABLE.has(sectionKey(l.to))) }))

export default function LanAccess() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [checked, setChecked] = useState(null) // Set of section keys

  useEffect(() => {
    lanApi.get().then((r) => setChecked(new Set(r.allowed))).catch((e) => toast(e.message, 'error'))
  }, [toast])

  if (!checked) return <Loading label="LAN access" />

  const toggle = (key) => setChecked((prev) => {
    const next = new Set(prev)
    if (next.has(key)) next.delete(key)
    else next.add(key)
    return next
  })

  return (
    <>
      <PageHeader
        title="LAN access"
        actions={<button className="btn btn-primary" disabled={busy} onClick={() => run(() => lanApi.save([...checked]))}>Save</button>}
      />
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
    </>
  )
}
