import { useEffect, useState } from 'react'
import { Copy, RefreshCw, Search } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { systemApi } from '../api.js'

const layout = { display: 'grid', gridTemplateColumns: '230px minmax(0, 1fr)', gap: 24, alignItems: 'start' }
const mono = { fontFamily: 'monospace' }

// The device tree has well over a thousand rows. The table shows the first few hundred; the search box narrows
// the rest down to what is asked for.
const RowCap = 500

// Copies text, with the legacy path behind it: clipboard.writeText needs a secure context, and a page served
// over plain http falls back to execCommand, which still works.
async function copyText(text) {
  try {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(text)
      return
    }
  } catch {
    // The API exists but the page is not allowed to use it; the legacy path below still works.
  }
  const area = document.createElement('textarea')
  area.value = text
  area.style.position = 'fixed'
  area.style.opacity = '0'
  document.body.appendChild(area)
  area.select()
  document.execCommand('copy')
  document.body.removeChild(area)
}

// The system report: what this PC is, in tables. Reading the device tree takes a few seconds the first time, so
// the page keeps the snapshot Smoke built and Refresh asks for a new one.
export default function SystemInfo() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [inventory, setInventory] = useState(null)
  const [selected, setSelected] = useState('')
  const [query, setQuery] = useState('')

  const load = (refresh) => run(() => systemApi.inventory(refresh), { onSuccess: setInventory })
  useEffect(() => { load(false) }, []) // eslint-disable-line react-hooks/exhaustive-deps

  const copy = async (sectionId, what) => {
    const result = await run(() => systemApi.report(sectionId))
    if (!result?.text) return
    try {
      await copyText(result.text)
      toast(`${what} copied.`)
    } catch {
      toast('Could not copy: this page has no clipboard.', 'error')
    }
  }

  const sections = inventory?.sections ?? []
  const section = sections.find((s) => s.id === selected) ?? sections[0]
  const needle = query.trim().toLowerCase()
  const rows = section && needle
    ? section.rows.filter((row) => Object.values(row).some((value) => value.toLowerCase().includes(needle)))
    : section?.rows ?? []
  const shown = rows.slice(0, RowCap)

  return (
    <PageShell
      title="System info"
      subtitle="What this PC is: hardware, its drivers and services, and the software installed on it. Nothing here changes the machine."
      actions={
        <>
          <button className="btn btn-secondary" disabled={busy || !inventory} onClick={() => copy(null, 'The whole report')}>
            <Copy /> Copy report
          </button>
          <button className="btn btn-primary" disabled={busy} onClick={() => load(true)}>
            <RefreshCw /> Refresh
          </button>
        </>
      }
    >
      {!inventory ? (
        <Loading label="the system report" />
      ) : (
        <div style={layout}>
          <div className="list">
            {sections.map((s) => (
              <ListRow
                key={s.id}
                selected={s.id === section?.id}
                onClick={() => { setSelected(s.id); setQuery('') }}
                leading={<div className="list-title">{s.label}</div>}
                trailing={
                  <span className="text-secondary" style={{ fontSize: 12 }}>
                    {s.error ? 'failed' : s.rows.length}
                  </span>
                }
              />
            ))}
          </div>

          <div style={{ minWidth: 0 }}>
            {section?.error ? (
              <p className="text-secondary">
                This section could not be read: {section.error}
              </p>
            ) : (
              <>
                <div className="flex gap-6 items-center" style={{ marginBottom: 12 }}>
                  <Search size={16} />
                  <input
                    className="input"
                    style={{ flex: 1 }}
                    placeholder={`Search ${section?.label ?? ''}`}
                    value={query}
                    onChange={(e) => setQuery(e.target.value)}
                  />
                  <button className="btn btn-ghost btn-sm" disabled={busy} onClick={() => copy(section?.id, 'This section')}>
                    <Copy /> Copy section
                  </button>
                </div>

                {shown.length === 0 ? (
                  <p className="text-secondary">{needle ? 'No matching rows.' : 'Nothing reported here.'}</p>
                ) : (
                  <div style={{ overflowX: 'auto' }}>
                    <table style={{ ...mono, fontSize: 12 }}>
                      <thead>
                        <tr>
                          {section.columns.map((c) => (
                            <th key={c.key} className="text-secondary" style={{ textAlign: 'left', paddingRight: 16, fontWeight: 600 }}>
                              {c.label}
                            </th>
                          ))}
                        </tr>
                      </thead>
                      <tbody>
                        {shown.map((row, i) => (
                          <tr key={i}>
                            {section.columns.map((c) => (
                              <td key={c.key} style={{ paddingRight: 16, verticalAlign: 'top' }}>
                                {row[c.key] || '—'}
                              </td>
                            ))}
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}

                <p className="text-secondary" style={{ marginTop: 12, fontSize: 12 }}>
                  {shown.length}
                  {rows.length !== (section?.rows.length ?? 0) ? ` of ${rows.length} matched` : ''} of{' '}
                  {section?.rows.length ?? 0} rows · read in {section?.tookMs ?? 0} ms · report generated{' '}
                  {new Date(inventory.generatedAt).toLocaleString()}
                  {inventory.cached ? ' (cached)' : ''}
                </p>
              </>
            )}
          </div>
        </div>
      )}
    </PageShell>
  )
}