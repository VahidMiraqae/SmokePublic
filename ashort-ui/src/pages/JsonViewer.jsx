import { useEffect, useMemo, useState } from 'react'
import { ChevronDown, ChevronRight, CornerLeftUp, FileJson, Folder, FolderOpen, Pin, PinOff, X } from 'lucide-react'
import { jsonApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'

const fileName = (p) => p.split(/[\\/]/).pop()
const isContainer = (v) => v !== null && typeof v === 'object'
const typeOf = (v) => (Array.isArray(v) ? 'array' : v === null ? 'null' : typeof v)
const keyOf = (path) => JSON.stringify(path)
const labelOf = (path) =>
  '$' + path.map((s) => (typeof s === 'number' ? `[${s}]` : `.${s}`)).join('')
const getAt = (root, path) => path.reduce((t, s) => t[s], root)

// Text typed into a leaf keeps the leaf's type: numbers stay numbers, booleans
// stay booleans, "null" clears to null, anything else is a string. A null leaf has
// no type to keep, so its type is inferred from the text. `asText` forces a string.
function coerce(text, previous, asText) {
  if (asText) return text
  if (text === 'null') return null
  if (previous === null) {
    if (text.trim() !== '' && !Number.isNaN(Number(text))) return Number(text)
    if (text === 'true' || text === 'false') return text === 'true'
    return text
  }
  if (typeof previous === 'number') {
    const n = Number(text)
    if (text.trim() === '' || Number.isNaN(n)) throw new Error('Not a number.')
    return n
  }
  if (typeof previous === 'boolean') {
    if (text !== 'true' && text !== 'false') throw new Error('Enter true or false.')
    return text === 'true'
  }
  return text
}

const ruleTypes = ['any', 'whole', 'decimal', 'list', 'length']
const ruleLabels = { any: 'Any value', whole: 'Whole number', decimal: 'Decimal', list: 'List', length: 'Text length' }

// Returns an error message, or null when the text satisfies the rule. Empty and
// "null" are never blocked, matching the original viewer.
function validate(rule, text) {
  if (!rule || rule.type === 'any' || text === '' || text === 'null') return null
  const min = rule.min === '' || rule.min == null ? null : Number(rule.min)
  const max = rule.max === '' || rule.max == null ? null : Number(rule.max)
  const outside = (n) => (min !== null && n < min) || (max !== null && n > max)
  const hint = `${min ?? '…'} to ${max ?? '…'}`
  if (rule.type === 'whole' || rule.type === 'decimal') {
    const n = Number(text)
    if (Number.isNaN(n) || (rule.type === 'whole' && !Number.isInteger(n))) {
      return rule.type === 'whole' ? 'Must be a whole number.' : 'Must be a number.'
    }
    return outside(n) ? `Must be between ${hint}.` : null
  }
  if (rule.type === 'length') return outside(text.length) ? `Length must be between ${hint}.` : null
  if (rule.type === 'list') {
    const items = (rule.list || '').split(/[,\n]/).map((s) => s.trim()).filter(Boolean)
    return items.includes(text) ? null : `Must be one of: ${items.join(', ')}.`
  }
  return null
}

// A leaf value: a checkbox for booleans, otherwise text that turns into an input on
// click and commits on Enter/blur.
function LeafValue({ value, rule, onCommit, onInvalid }) {
  const [draft, setDraft] = useState(null)
  const shown = value === null ? 'null' : String(value)

  if (typeof value === 'boolean') {
    return (
      <input type="checkbox" checked={value} onChange={(e) => onCommit(String(e.target.checked))} />
    )
  }

  const commit = () => {
    const text = draft
    setDraft(null)
    if (text === shown) return
    const problem = validate(rule, text)
    if (problem) onInvalid(problem)
    else onCommit(text)
  }

  if (draft === null) {
    return (
      <span className="tree-sub muted" style={{ cursor: 'text' }} onClick={() => setDraft(shown)}>
        {typeof value === 'string' ? `"${value}"` : shown}
      </span>
    )
  }
  return (
    <input
      className="input"
      autoFocus
      value={draft}
      onChange={(e) => setDraft(e.target.value)}
      onBlur={commit}
      onKeyDown={(e) => {
        if (e.key === 'Enter') e.currentTarget.blur()
        if (e.key === 'Escape') setDraft(null)
      }}
    />
  )
}

// `signal` is { n, open }: each change expands or collapses every node at once.
function TreeNode({ name, value, path, onEdit, onInvalid, signal }) {
  const [open, setOpen] = useState(path.length === 0)

  useEffect(() => {
    if (signal.n > 0) setOpen(signal.open)
  }, [signal])

  if (isContainer(value)) {
    const arr = Array.isArray(value)
    const entries = arr ? value.map((v, i) => [i, v]) : Object.entries(value)
    return (
      <div>
        <div className="tree-row folder" onClick={() => setOpen(!open)}>
          {open ? <ChevronDown /> : <ChevronRight />}
          <span className="tree-label">{name}</span>
          <span className="tree-sub muted">{arr ? `[${entries.length}]` : `{${entries.length}}`}</span>
        </div>
        {open && (
          <div className="tree-children">
            {entries.map(([k, v]) => (
              <TreeNode
                key={k}
                name={arr ? `[${k}]` : k}
                value={v}
                path={[...path, k]}
                onEdit={onEdit}
                onInvalid={onInvalid}
                signal={signal}
              />
            ))}
          </div>
        )}
      </div>
    )
  }

  return (
    <div className="tree-row">
      <span className="tree-label">{name}</span>
      <LeafValue value={value} onCommit={(t) => onEdit(path, t)} onInvalid={onInvalid} />
    </div>
  )
}

// Inline server-side picker: folders to navigate into and .json files to open.
function FilePicker({ initialPath, onPick, onClose }) {
  const [listing, setListing] = useState(null)
  const [error, setError] = useState(null)

  const load = (path) => {
    setError(null)
    jsonApi.browse(path).then(setListing).catch((e) => setError(e.message))
  }
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => { load(initialPath || undefined) }, [])

  return (
    <div className="mt-8">
      <div className="flex gap-6 items-center">
        <button
          className="btn btn-secondary btn-icon"
          disabled={!listing?.path}
          title="Up one level"
          onClick={() => load(listing.parent || undefined)}
        >
          <CornerLeftUp />
        </button>
        <input className="input" style={{ flex: 1 }} readOnly value={listing?.path || '(drives)'} />
        <button className="btn btn-secondary btn-icon" title="Close" onClick={onClose}><X /></button>
      </div>
      {error && <p style={{ color: 'var(--danger)' }}>{error}</p>}
      <div className="folder-list">
        {listing?.directories.map((d) => (
          <button key={d.fullPath} className="folder-row" onClick={() => load(d.fullPath)}>
            <span className="folder-icon"><Folder /></span>
            <span>{d.name}</span>
          </button>
        ))}
        {listing?.files.map((f) => (
          <button key={f.fullPath} className="folder-row" onClick={() => onPick(f.fullPath)}>
            <span className="folder-icon"><FileJson /></span>
            <span>{f.name}</span>
          </button>
        ))}
        {listing && listing.directories.length === 0 && listing.files.length === 0 && (
          <p className="text-secondary" style={{ padding: 8 }}>No folders or JSON files here.</p>
        )}
      </div>
    </div>
  )
}

// Every leaf, or (containersOnly) every object/array, with its path.
function flatten(value, containersOnly, path = [], out = []) {
  if (isContainer(value)) {
    if (containersOnly) {
      out.push({ path, type: typeOf(value), value: `${Object.keys(value).length} items`, container: true })
    }
    const entries = Array.isArray(value) ? value.map((v, i) => [i, v]) : Object.entries(value)
    for (const [k, v] of entries) flatten(v, containersOnly, [...path, k], out)
  } else if (!containersOnly) {
    out.push({ path, type: typeOf(value), value })
  }
  return out
}

function RuleEditor({ rule, onChange }) {
  const r = rule || { type: 'any', min: '', max: '', list: '' }
  const set = (patch) => onChange({ ...r, ...patch })
  return (
    <div className="flex gap-6 items-center wrap">
      <select className="input" value={r.type} onChange={(e) => set({ type: e.target.value })}>
        {ruleTypes.map((t) => <option key={t} value={t}>{ruleLabels[t]}</option>)}
      </select>
      {['whole', 'decimal', 'length'].includes(r.type) && (
        <>
          <input className="input" style={{ width: 80 }} placeholder="min" value={r.min} onChange={(e) => set({ min: e.target.value })} />
          <input className="input" style={{ width: 80 }} placeholder="max" value={r.max} onChange={(e) => set({ max: e.target.value })} />
        </>
      )}
      {r.type === 'list' && (
        <input className="input" placeholder="a, b, c" value={r.list} onChange={(e) => set({ list: e.target.value })} />
      )}
    </div>
  )
}

export default function JsonViewer() {
  const [links, setLinks] = useState(null)
  const [active, setActive] = useState(null)
  const [data, setData] = useState(undefined)
  const [newPath, setNewPath] = useState('')
  const [browsing, setBrowsing] = useState(false)
  const [mode, setMode] = useState('tree')
  const [signal, setSignal] = useState({ n: 0, open: false })
  const [query, setQuery] = useState('')
  const [valueQuery, setValueQuery] = useState('')
  const [typeFilter, setTypeFilter] = useState('all')
  const [shape, setShape] = useState('leaves')
  const [compact, setCompact] = useState(false)
  const [pins, setPins] = useState([])
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  useEffect(() => {
    jsonApi.links().then((r) => setLinks(r.links)).catch((e) => toast(e.message, 'error'))
  }, [toast])

  useEffect(() => {
    if (!active) { setData(undefined); setPins([]); return }
    let stale = false
    jsonApi.read(active)
      .then((r) => { if (!stale) setData(JSON.parse(r.content)) })
      .catch((e) => { if (!stale) { setData(undefined); toast(e.message, 'error') } })
    jsonApi.pins(active)
      .then((r) => { if (!stale) setPins(r.pins) })
      .catch(() => { if (!stale) setPins([]) })
    return () => { stale = true }
  }, [active, toast])

  // Pins and their rules live on the server, next to the file links.
  const savePins = (next) => {
    setPins(next)
    jsonApi.setPins(active, next).catch((e) => toast(e.message, 'error'))
  }
  const pinned = (path) => pins.some((p) => keyOf(p.path) === keyOf(path))
  const togglePin = (path) =>
    savePins(pinned(path)
      ? pins.filter((p) => keyOf(p.path) !== keyOf(path))
      : [...pins, { path, name: '', rule: null, asText: false }])
  const patchPin = (path, patch) =>
    savePins(pins.map((p) => (keyOf(p.path) === keyOf(path) ? { ...p, ...patch } : p)))

  const add = (path = newPath) => run(() => jsonApi.addLink(path), {
    onSuccess: (r) => {
      setLinks(r.links)
      setActive(r.links.find((l) => l.toLowerCase().endsWith(fileName(path).toLowerCase())) ?? null)
      setNewPath('')
      setBrowsing(false)
    },
  })

  const remove = (path) => run(() => jsonApi.removeLink(path), {
    onSuccess: (r) => { setLinks(r.links); if (active === path) setActive(null) },
  })

  // Applies one leaf edit to a copy of the document and saves it.
  const edit = (path, text, asText = false) => run(async () => {
    const next = structuredClone(data)
    const parent = getAt(next, path.slice(0, -1))
    const last = path[path.length - 1]
    parent[last] = coerce(text, parent[last], asText)
    await jsonApi.write(active, JSON.stringify(next))
    setData(next)
  })
  const invalid = (msg) => toast(msg, 'error')

  const rows = useMemo(
    () => (data === undefined ? [] : flatten(data, shape === 'containers')),
    [data, shape],
  )
  const shownRows = useMemo(() => {
    const q = query.trim().toLowerCase()
    const v = valueQuery.trim().toLowerCase()
    return rows.filter((l) =>
      (typeFilter === 'all' || l.type === typeFilter) &&
      (!q || labelOf(l.path).toLowerCase().includes(q)) &&
      (!v || String(l.value).toLowerCase().includes(v)))
  }, [rows, query, valueQuery, typeFilter])
  const filtered = query || valueQuery || typeFilter !== 'all'

  if (links === null) return <Loading label="files" />

  const leafAt = (path) => {
    try { return getAt(data, path) } catch { return undefined }
  }
  const ready = active && data !== undefined
  const types = shape === 'containers' ? ['all', 'object', 'array'] : ['all', 'string', 'number', 'boolean', 'null']

  return (
    <>
      <PageHeader
        title="JSON"
        subtitle="Open a JSON file, browse it and edit values in place."
        actionsClassName="segmented"
        actions={ready && ['tree', 'leaves', 'form'].map((m) => (
          <button
            key={m}
            className={`segmented-item${mode === m ? ' active' : ''}`}
            onClick={() => setMode(m)}
          >
            {m === 'tree' ? 'Tree' : m === 'leaves' ? 'Browse' : 'Form'}
          </button>
        ))}
      />

      <div className="section">
        <div className="flex gap-6">
          <input
            className="input"
            style={{ flex: 1 }}
            placeholder="Full path to a .json file"
            value={newPath}
            onChange={(e) => setNewPath(e.target.value)}
            onKeyDown={(e) => e.key === 'Enter' && newPath.trim() && add()}
          />
          <button className="btn btn-secondary btn-icon" title="Browse" onClick={() => setBrowsing((b) => !b)}>
            <FolderOpen />
          </button>
          <button className="btn btn-primary" onClick={() => add()} disabled={!newPath.trim() || busy}>Open</button>
        </div>
        {browsing && (
          <FilePicker
            initialPath={active ? active.replace(/[\\/][^\\/]*$/, '') : undefined}
            onPick={add}
            onClose={() => setBrowsing(false)}
          />
        )}
        <div className="flex gap-6 wrap mt-8">
          {links.map((l) => (
            <span key={l} className="flex gap-6 items-center">
              <button
                className={`btn btn-sm ${l === active ? 'btn-primary' : 'btn-secondary'}`}
                title={l}
                onClick={() => setActive(l)}
              >
                {fileName(l)}
              </button>
              <button className="btn btn-secondary btn-sm btn-icon" title="Remove" onClick={() => remove(l)}><X /></button>
            </span>
          ))}
        </div>
      </div>

      {ready && mode === 'tree' && (
        <div className="section">
          <div className="flex gap-6" style={{ marginBottom: 8 }}>
            <button className="btn btn-secondary btn-sm" onClick={() => setSignal((s) => ({ n: s.n + 1, open: true }))}>
              Expand all
            </button>
            <button className="btn btn-secondary btn-sm" onClick={() => setSignal((s) => ({ n: s.n + 1, open: false }))}>
              Collapse all
            </button>
          </div>
          <div className="tree">
            <TreeNode name="$" value={data} path={[]} onEdit={edit} onInvalid={invalid} signal={signal} />
          </div>
        </div>
      )}

      {ready && mode === 'leaves' && (
        <div className="section">
          <div className="flex gap-6 wrap" style={{ marginBottom: 8 }}>
            <input
              className="input"
              style={{ flex: 1 }}
              placeholder="Filter by path"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
            />
            <input
              className="input"
              style={{ flex: 1 }}
              placeholder="Filter by value"
              value={valueQuery}
              onChange={(e) => setValueQuery(e.target.value)}
            />
            <select
              className="input"
              value={shape}
              onChange={(e) => { setShape(e.target.value); setTypeFilter('all') }}
            >
              <option value="leaves">Values</option>
              <option value="containers">Objects/Arrays</option>
            </select>
            <select className="input" value={typeFilter} onChange={(e) => setTypeFilter(e.target.value)}>
              {types.map((t) => <option key={t} value={t}>{t}</option>)}
            </select>
            {filtered && (
              <button
                className="btn btn-secondary"
                onClick={() => { setQuery(''); setValueQuery(''); setTypeFilter('all') }}
              >
                Clear
              </button>
            )}
          </div>
          <div className="tree">
            {shownRows.map((l) => (
              <div key={keyOf(l.path)} className="tree-row">
                <span className="tree-label">{labelOf(l.path)}</span>
                <span className="tree-sub muted">{l.type}</span>
                {l.container ? (
                  <span className="tree-sub muted">{l.value}</span>
                ) : (
                  <LeafValue value={l.value} onCommit={(t) => edit(l.path, t)} onInvalid={invalid} />
                )}
                {!l.container && (
                  <span className="row-actions always">
                    <button
                      className="btn btn-secondary btn-sm btn-icon"
                      title={pinned(l.path) ? 'Remove from form' : 'Add to form'}
                      onClick={() => togglePin(l.path)}
                    >
                      {pinned(l.path) ? <PinOff /> : <Pin />}
                    </button>
                  </span>
                )}
              </div>
            ))}
            {shownRows.length === 0 && <p className="text-secondary">No matching values.</p>}
          </div>
        </div>
      )}

      {ready && mode === 'form' && (
        <div className="section">
          <label className="flex gap-8 items-center" style={{ marginBottom: 8 }}>
            <input type="checkbox" checked={compact} onChange={(e) => setCompact(e.target.checked)} />
            Compact
          </label>
          {pins.length === 0 && (
            <p className="text-secondary">Pin values from the Browse view to build a form.</p>
          )}
          {pins.map((p) => {
            const value = leafAt(p.path)
            if (value === undefined || isContainer(value)) return null
            return (
              <div key={keyOf(p.path)} className="field">
                <label>{p.name || labelOf(p.path)}</label>
                <div className={`flex gap-6 items-center${compact ? '' : ' wrap'}`}>
                  <LeafValue
                    value={value}
                    rule={p.rule}
                    onCommit={(t) => edit(p.path, t, p.asText)}
                    onInvalid={invalid}
                  />
                  <label className="flex gap-6 items-center muted">
                    <input
                      type="checkbox"
                      checked={value === null}
                      onChange={(e) => edit(p.path, e.target.checked ? 'null' : '', e.target.checked ? false : true)}
                    />
                    null
                  </label>
                  <label className="flex gap-6 items-center muted" title="Treat the value as plain text">
                    <input
                      type="checkbox"
                      checked={!!p.asText}
                      onChange={(e) => patchPin(p.path, { asText: e.target.checked })}
                    />
                    text
                  </label>
                  {!compact && <RuleEditor rule={p.rule} onChange={(r) => patchPin(p.path, { rule: r })} />}
                  <button className="btn btn-secondary btn-sm btn-icon" title="Remove from form" onClick={() => togglePin(p.path)}>
                    <PinOff />
                  </button>
                </div>
              </div>
            )
          })}
        </div>
      )}
    </>
  )
}
