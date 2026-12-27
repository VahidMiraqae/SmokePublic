import { useEffect, useMemo, useRef, useState } from 'react'
import {
  ChevronDown, ChevronRight, CornerLeftUp, FileJson, Folder, FolderOpen, MoreVertical, Pin, PinOff,
  ArrowUpDown, ArrowLeftRight, X,
} from 'lucide-react'
import { jsonApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageShell from '../components/PageShell.jsx'
import Loading from '../components/Loading.jsx'
import PagePending from '../components/PagePending.jsx'
import Dialog from '../components/Dialog.jsx'

const fileName = (p) => p.split(/[\\/]/).pop()
const isContainer = (v) => v !== null && typeof v === 'object'
const typeOf = (v) => (Array.isArray(v) ? 'array' : v === null ? 'null' : typeof v)
const keyOf = (path) => JSON.stringify(path)
const labelOf = (path) =>
  '$' + path.map((s) => (typeof s === 'number' ? `[${s}]` : `.${s}`)).join('')
const getAt = (root, path) => path.reduce((t, s) => t[s], root)
const isPrefix = (prefix, path) => prefix.length <= path.length && prefix.every((s, i) => s === path[i])
const ALL_TYPES = ['object', 'array', 'string', 'number', 'boolean', 'null']
const DEFAULT_VIEW = { query: '', valueQuery: '', shape: 'all', off: [], depth: null }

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

// One row's selection behaviour: click selects, double-click opens the value dialog,
// right-click opens the context menu.
function useRowProps(ctx, path) {
  const selected = ctx.selected && keyOf(ctx.selected) === keyOf(path)
  const ref = useRef(null)
  useEffect(() => {
    if (selected && ref.current) ref.current.scrollIntoView({ block: 'nearest' })
  }, [selected, ctx.scrollTick])
  return {
    selected,
    props: {
      ref,
      onClick: () => ctx.select(path),
      onDoubleClick: () => ctx.openValue(path),
      onContextMenu: (e) => { e.preventDefault(); ctx.select(path); ctx.menu({ x: e.clientX, y: e.clientY, path }) },
    },
  }
}

// `signal` is { n, open }: each change expands or collapses every node at once.
function TreeNode({ node, name, ctx }) {
  const { value, path, children } = node
  const [open, setOpen] = useState(path.length === 0)
  const row = useRowProps(ctx, path)

  useEffect(() => {
    if (ctx.signal.n > 0) setOpen(ctx.signal.open)
  }, [ctx.signal])
  useEffect(() => {
    if (ctx.selected && path.length < ctx.selected.length && isPrefix(path, ctx.selected)) setOpen(true)
  }, [ctx.selected, ctx.scrollTick]) // eslint-disable-line react-hooks/exhaustive-deps

  const cls = `tree-row selectable${row.selected ? ' selected' : ''}`
  if (isContainer(value)) {
    const arr = Array.isArray(value)
    const shownOpen = open || ctx.filtering
    return (
      <div>
        <div className={`${cls} folder`} {...row.props} onDoubleClick={() => ctx.openValue(path)}>
          <span onClick={(e) => { e.stopPropagation(); setOpen(!open) }} style={{ display: 'flex' }}>
            {shownOpen ? <ChevronDown /> : <ChevronRight />}
          </span>
          <span className="tree-label">{name}</span>
          <span className="tree-sub muted">{arr ? `[${value.length}]` : `{${Object.keys(value).length}}`}</span>
        </div>
        {shownOpen && (
          <div className="tree-children">
            {children.map((c) => (
              <TreeNode key={keyOf(c.path)} node={c} ctx={ctx}
                name={typeof c.path[c.path.length - 1] === 'number' ? `[${c.path[c.path.length - 1]}]` : c.path[c.path.length - 1]} />
            ))}
          </div>
        )}
      </div>
    )
  }

  return (
    <div className={cls} {...row.props}>
      <span style={{ width: 15, flex: '0 0 15px' }} />
      <span className="tree-label">{name}</span>
      <LeafValue value={value} onCommit={(t) => ctx.edit(path, t)} onInvalid={ctx.invalid} />
    </div>
  )
}

const LIST_GRID = { display: 'grid', gridTemplateColumns: 'minmax(0,1fr) 64px minmax(0,45%)', gap: 10 }

function ListRow({ row: r, ctx }) {
  const row = useRowProps(ctx, r.path)
  return (
    <div className={`tree-row selectable${row.selected ? ' selected' : ''}`} style={LIST_GRID} {...row.props}>
      <span className="tree-label" title={labelOf(r.path)}>{labelOf(r.path)}</span>
      <span className="tree-sub muted">{typeOf(r.value)}</span>
      <div style={{ minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
        {isContainer(r.value) ? (
          <span className="tree-sub muted">{Object.keys(r.value).length} items</span>
        ) : (
          <LeafValue value={r.value} onCommit={(t) => ctx.edit(r.path, t)} onInvalid={ctx.invalid} />
        )}
      </div>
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

// Every node (containers too) with its path, in document order.
function allNodes(value, path = [], out = []) {
  out.push({ path, value })
  if (isContainer(value)) {
    const entries = Array.isArray(value) ? value.map((v, i) => [i, v]) : Object.entries(value)
    for (const [k, v] of entries) allNodes(v, [...path, k], out)
  }
  return out
}

// Builds the filtered tree: a node stays when it matches itself or has a kept child.
// The depth limit counts levels below the shallowest node matching the path filter.
function buildTree(value, path, f) {
  const t = typeOf(value)
  const container = isContainer(value)
  let own = f.typeOn(t) && (!f.q || labelOf(path).toLowerCase().includes(f.q)) && path.length <= f.maxLevel
  if (own) {
    own = container
      ? !f.v && f.shape !== 'leaves'
      : f.shape !== 'containers' && (!f.v || String(value).toLowerCase().includes(f.v))
  }
  let children = []
  if (container) {
    const entries = Array.isArray(value) ? value.map((v, i) => [i, v]) : Object.entries(value)
    children = entries.map(([k, v]) => buildTree(v, [...path, k], f)).filter(Boolean)
  }
  if (!own && children.length === 0) return null
  return { path, value, children, own }
}

function collectOwn(node, out = []) {
  if (!node) return out
  if (node.own) out.push(node)
  node.children.forEach((c) => collectOwn(c, out))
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

// One form field: renamable label, jump-to-tree path, value editor and a kebab menu.
function FormField({ pin, value, ctx, onPatch, onRemove, compact, busy }) {
  const [renaming, setRenaming] = useState(false)
  const [kebab, setKebab] = useState(false)
  const [name, setName] = useState(pin.name || '')
  const done = () => { setRenaming(false); onPatch({ name: name.trim() }) }
  return (
    <div className="field">
      <div className="flex gap-6 items-center">
        {renaming ? (
          <input className="input" autoFocus value={name} placeholder={labelOf(pin.path)}
            onChange={(e) => setName(e.target.value)} onBlur={done}
            onKeyDown={(e) => { if (e.key === 'Enter') done(); if (e.key === 'Escape') setRenaming(false) }} />
        ) : (
          <label title="Double-click to rename" onDoubleClick={() => { setName(pin.name || ''); setRenaming(true) }}>
            {pin.name || labelOf(pin.path)}
          </label>
        )}
        {!compact && (
          <span className="tree-sub muted" style={{ cursor: 'pointer' }} title="Double-click to select in the tree"
            onDoubleClick={() => ctx.select(pin.path, true)}>
            {labelOf(pin.path)}
          </span>
        )}
      </div>
      <div className="flex gap-6 items-center wrap">
        <LeafValue value={value} rule={pin.rule} onCommit={(t) => ctx.edit(pin.path, t, pin.asText)} onInvalid={ctx.invalid} />
        <label className="flex gap-6 items-center muted">
          <input type="checkbox" checked={value === null}
            onChange={(e) => ctx.edit(pin.path, e.target.checked ? 'null' : '', !e.target.checked)} />
          null
        </label>
        <button className="btn btn-secondary btn-sm btn-icon" title="More options" onClick={() => setKebab((k) => !k)}>
          <MoreVertical />
        </button>
      </div>
      {kebab && (
        <div className="flex gap-6 items-center wrap mt-8">
          <label className="flex gap-6 items-center muted" title="Treat the value as plain text">
            <input type="checkbox" checked={!!pin.asText} onChange={(e) => onPatch({ asText: e.target.checked })} />
            Edit as plain text
          </label>
          <RuleEditor rule={pin.rule} onChange={(r) => onPatch({ rule: r })} />
          <button className="btn btn-secondary btn-sm" style={{ color: 'var(--danger)' }} onClick={onRemove} disabled={busy}>Remove</button>
        </div>
      )}
    </div>
  )
}

export default function JsonViewer() {
  const [links, setLinks] = useState(null)
  const [linksError, setLinksError] = useState('')
  const [active, setActive] = useState(null)
  const [data, setData] = useState(undefined)
  const [newPath, setNewPath] = useState('')
  const [browsing, setBrowsing] = useState(false)
  const [signal, setSignal] = useState({ n: 0, open: false })
  const [views, setViews] = useState({}) // per-file filter state, kept while switching tabs
  const [compact, setCompact] = useState(true)
  const [pins, setPins] = useState([])
  const [reading, setReading] = useState(false)
  const [selected, setSelected] = useState(null)
  const [scrollTick, setScrollTick] = useState(0)
  const [menu, setMenu] = useState(null)
  const [valueDialog, setValueDialog] = useState(null) // { path, text }
  const history = useRef([])
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  const view = (active && views[active]) || DEFAULT_VIEW
  const setView = (patch) => active && setViews((v) => ({ ...v, [active]: { ...(v[active] || DEFAULT_VIEW), ...patch } }))

  const loadLinks = () => jsonApi.links().then((r) => { setLinks(r.links); setLinksError('') }).catch((e) => setLinksError(e.message))
  useEffect(() => { loadLinks() }, [])

  useEffect(() => {
    setSelected(null)
    history.current = []
    if (!active) { setData(undefined); setPins([]); setReading(false); return }
    let stale = false
    setReading(true)
    jsonApi.read(active)
      .then((r) => { if (!stale) setData(JSON.parse(r.content)) })
      .catch((e) => { if (!stale) { setData(undefined); toast(e.message, 'error') } })
      .finally(() => { if (!stale) setReading(false) })
    jsonApi.pins(active)
      .then((r) => { if (!stale) setPins(r.pins) })
      .catch(() => { if (!stale) setPins([]) })
    return () => { stale = true }
  }, [active, toast])

  useEffect(() => {
    if (!menu) return
    const close = () => setMenu(null)
    window.addEventListener('click', close)
    return () => window.removeEventListener('click', close)
  }, [menu])

  // Pins and their rules live on the server, next to the file links.
  const savePins = (next) => {
    setPins(next)
    run(() => jsonApi.setPins(active, next))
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

  const onDrop = (e) => {
    e.preventDefault()
    const file = [...(e.dataTransfer?.files || [])].find((f) => f.name.toLowerCase().endsWith('.json'))
    if (!file) return
    if (file.path) add(file.path)
    else toast('This window cannot read the dropped file\'s location. Use Browse or paste the path.', 'error')
  }

  // Applies one leaf edit to a copy of the document and saves it.
  const edit = (path, text, asText = false) => run(async () => {
    const next = structuredClone(data)
    const parent = getAt(next, path.slice(0, -1))
    const last = path[path.length - 1]
    parent[last] = coerce(text, parent[last], asText)
    await jsonApi.setValue(active, path, parent[last])
    setData(next)
  })
  const invalid = (msg) => toast(msg, 'error')

  const nodes = useMemo(() => (data === undefined ? [] : allNodes(data)), [data])
  const maxDepth = useMemo(() => nodes.reduce((m, n) => Math.max(m, n.path.length), 0), [nodes])
  const q = view.query.trim().toLowerCase()
  const v = view.valueQuery.trim().toLowerCase()
  const anchor = useMemo(() => {
    if (!q) return 0
    const hits = nodes.filter((n) => labelOf(n.path).toLowerCase().includes(q))
    return hits.length ? Math.min(...hits.map((n) => n.path.length)) : 0
  }, [nodes, q])
  const depth = view.depth === null ? maxDepth : Math.min(view.depth, maxDepth)
  const filtering = !!(q || v || view.off.length || view.shape !== 'all' || view.depth !== null)
  const tree = useMemo(() => {
    if (data === undefined) return null
    return buildTree(data, [], {
      q, v, shape: view.shape,
      typeOn: (t) => !view.off.includes(t),
      maxLevel: view.depth === null ? Infinity : anchor + depth,
    })
  }, [data, q, v, view.shape, view.off, view.depth, anchor, depth])
  const rows = useMemo(() => collectOwn(tree), [tree])

  if (links === null) return <PagePending title="JSON" label="your files" error={linksError} onRetry={loadLinks} />

  const ready = active && data !== undefined
  const leafAt = (path) => {
    try { return getAt(data, path) } catch { return undefined }
  }

  // Path-filter navigation: zoom out to the parent path, back in via history, or step
  // to the previous/next sibling of the shallowest match.
  const zoomOut = () => {
    const next = view.query.replace(/(\.[^.[\]]+|\[\d+\])$/, '')
    if (next === view.query || next === '') return
    history.current.push(view.query)
    setView({ query: next })
  }
  const zoomIn = () => {
    const prev = history.current.pop()
    if (prev !== undefined) setView({ query: prev })
  }
  const sibling = (dir) => {
    if (!q) return
    const hits = nodes.filter((n) => labelOf(n.path).toLowerCase().includes(q))
    const first = hits.find((n) => n.path.length === anchor)
    if (!first || anchor === 0) return
    const parentKey = keyOf(first.path.slice(0, -1))
    const sibs = nodes.filter((n) => n.path.length === anchor && keyOf(n.path.slice(0, -1)) === parentKey)
    const target = sibs[sibs.findIndex((n) => keyOf(n.path) === keyOf(first.path)) + dir]
    if (target) setView({ query: labelOf(target.path) })
  }
  const wheel = (fn) => (e) => { if (e.deltaY < 0) fn(-1); else fn(1) }

  const toggleType = (t) => setView({ off: view.off.includes(t) ? view.off.filter((x) => x !== t) : [...view.off, t] })
  const reset = () => { history.current = []; setViews((s) => ({ ...s, [active]: { ...DEFAULT_VIEW } })) }

  const ctx = {
    selected, scrollTick, signal, filtering, edit, invalid,
    select: (path, reveal) => { setSelected(path); if (reveal) setScrollTick((t) => t + 1) },
    menu: setMenu,
    openValue: (path) => {
      const val = leafAt(path)
      if (val === undefined) return
      setValueDialog({ path, text: isContainer(val) ? JSON.stringify(val, null, 2) : val === null ? 'null' : String(val), container: isContainer(val) })
    },
  }

  const selValue = selected ? leafAt(selected) : undefined

  return (
    <div onDragOver={(e) => e.preventDefault()} onDrop={onDrop}>
      <PageShell title="JSON" subtitle="Open a JSON file, browse it and edit values in place. You can also drop a file here.">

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
              <button className="btn btn-secondary btn-sm btn-icon" title="Close this tab" onClick={() => remove(l)}><X /></button>
            </span>
          ))}
        </div>
      </div>

      {reading && <Loading label="file" />}
      {ready && (
        <>
          <div className="section">
            <div className="flex gap-6 items-center wrap" style={{ marginBottom: 8 }}>
              <button className="btn btn-secondary btn-sm btn-icon" title="Scroll to zoom the filter path in/out (click: zoom out)"
                onClick={zoomOut} onWheel={wheel((d) => (d < 0 ? zoomIn() : zoomOut()))}>
                <ArrowUpDown />
              </button>
              <button className="btn btn-secondary btn-sm btn-icon" title="Scroll to move to the previous/next sibling"
                onClick={() => sibling(1)} onWheel={wheel(sibling)}>
                <ArrowLeftRight />
              </button>
              <input className="input" style={{ flex: 1, minWidth: 180 }} placeholder="Filter by path, e.g. $.arrays or [0].name"
                value={view.query} onChange={(e) => setView({ query: e.target.value })} />
              <button className="btn btn-secondary btn-sm" onClick={() => setView({ query: '' })}>Clear</button>
              <span className="muted">Value:</span>
              <input className="input" style={{ flex: 1, minWidth: 140 }} placeholder="Filter leaves by value text"
                value={view.valueQuery} onChange={(e) => setView({ valueQuery: e.target.value })} />
              <button className="btn btn-secondary btn-sm" onClick={() => setView({ valueQuery: '' })}>Clear</button>
            </div>
            <div className="flex gap-12 items-center wrap" style={{ marginBottom: 8 }}>
              <label className="flex gap-6 items-center muted" title="Levels shown below the current filter (scroll to adjust)">
                Depth:
                <input type="range" min={0} max={maxDepth} value={depth}
                  onChange={(e) => setView({ depth: Number(e.target.value) >= maxDepth ? null : Number(e.target.value) })}
                  onWheel={(e) => setView({ depth: Math.max(0, Math.min(maxDepth, depth + (e.deltaY < 0 ? 1 : -1))) >= maxDepth ? null : Math.max(0, depth + (e.deltaY < 0 ? 1 : -1)) })} />
                {depth}
              </label>
              <span className="flex gap-6 items-center">
                <button className="btn btn-secondary btn-sm" onClick={() => setView({ off: [] })}>All</button>
                <button className="btn btn-secondary btn-sm" onClick={() => setView({ off: [...ALL_TYPES] })}>None</button>
                {ALL_TYPES.map((t) => (
                  <label key={t} className="flex gap-6 items-center muted" title="Double-click to show only this type"
                    onDoubleClick={() => setView({ off: ALL_TYPES.filter((x) => x !== t) })}>
                    <input type="checkbox" checked={!view.off.includes(t)} onChange={() => toggleType(t)} />
                    {t}
                  </label>
                ))}
              </span>
              <span className="flex gap-6 items-center">
                {[['all', 'All'], ['leaves', 'Leaves'], ['containers', 'Objects/Arrays']].map(([k, label]) => (
                  <label key={k} className="flex gap-6 items-center muted">
                    <input type="radio" name="shape" checked={view.shape === k} onChange={() => setView({ shape: k })} />
                    {label}
                  </label>
                ))}
              </span>
              <button className="btn btn-secondary btn-sm" onClick={() => setSignal((s) => ({ n: s.n + 1, open: true }))}>Expand all</button>
              <button className="btn btn-secondary btn-sm" onClick={() => setSignal((s) => ({ n: s.n + 1, open: false }))}>Collapse all</button>
              {filtering && <button className="btn btn-secondary btn-sm" onClick={reset}>Reset filters</button>}
            </div>
            <div className="tree-row" style={{ cursor: selected ? 'pointer' : 'default' }}
              title="Double-click to view the value in a large window"
              onDoubleClick={() => selected && ctx.openValue(selected)}>
              <span className="tree-label" style={{ fontWeight: 600 }}>{selected ? labelOf(selected) : '—'}</span>
              <span className="tree-sub muted" style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                {selected && selValue !== undefined
                  ? isContainer(selValue) ? JSON.stringify(selValue) : String(selValue)
                  : '—'}
              </span>
            </div>
          </div>

          <div className="section" style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div className="tree" style={{ maxHeight: '55vh', overflow: 'auto' }}>
              {tree ? <TreeNode node={tree} name="$" ctx={ctx} /> : <p className="text-secondary">No matching values.</p>}
            </div>
            <div className="tree" style={{ maxHeight: '55vh', overflow: 'auto' }}>
              <div className="tree-row muted" style={{ ...LIST_GRID, position: 'sticky', top: 0, background: 'var(--surface)' }}><span>Path</span><span>Type</span><span>Value</span></div>
              {rows.map((r) => <ListRow key={keyOf(r.path)} row={r} ctx={ctx} />)}
              {rows.length === 0 && <p className="text-secondary">No matching values.</p>}
            </div>
          </div>

          <div className="section">
            <div className="flex gap-12 items-center" style={{ marginBottom: 8 }}>
              <strong>Form</strong>
              <label className="flex gap-6 items-center muted" title="Show each field as a compact name above its editor">
                <input type="checkbox" checked={compact} onChange={(e) => setCompact(e.target.checked)} />
                Compact
              </label>
              {pins.length > 0 && (
                <button className="btn btn-secondary btn-sm" onClick={() => savePins([])} disabled={busy}>Clear form</button>
              )}
            </div>
            {pins.length === 0 && (
              <p className="text-secondary">Right-click a tree or list item and choose &quot;Add to form&quot;.</p>
            )}
            {pins.map((p) => {
              const value = leafAt(p.path)
              if (value === undefined || isContainer(value)) return null
              return (
                <FormField key={keyOf(p.path)} pin={p} value={value} ctx={ctx} compact={compact}
                  onPatch={(patch) => patchPin(p.path, patch)} onRemove={() => togglePin(p.path)} busy={busy} />
              )
            })}
          </div>
        </>
      )}

      {menu && (
        <div className="card" style={{ position: 'fixed', left: menu.x, top: menu.y, zIndex: 50, padding: 4 }}>
          {!isContainer(leafAt(menu.path)) && (
            <button className="btn btn-ghost btn-sm" onClick={() => togglePin(menu.path)} disabled={busy}>
              {pinned(menu.path) ? <PinOff /> : <Pin />}
              {pinned(menu.path) ? 'Remove from form' : 'Add to form'}
            </button>
          )}
        </div>
      )}

      {valueDialog && (
        <Dialog
          title={labelOf(valueDialog.path)}
          onClose={() => setValueDialog(null)}
          footer={(
            <>
              <button className="btn btn-secondary" onClick={() => setValueDialog(null)}>
                {valueDialog.container ? 'Close' : 'Cancel'}
              </button>
              {!valueDialog.container && (
                <button className="btn btn-primary" onClick={() => {
                  const { path, text } = valueDialog
                  setValueDialog(null)
                  edit(path, text)
                }}>Save</button>
              )}
            </>
          )}
        >
          <textarea className="input" style={{ width: '100%', minHeight: '50vh', fontFamily: 'monospace' }}
            readOnly={valueDialog.container} value={valueDialog.text}
            onChange={(e) => setValueDialog({ ...valueDialog, text: e.target.value })} />
        </Dialog>
      )}
      </PageShell>
    </div>
  )
}
