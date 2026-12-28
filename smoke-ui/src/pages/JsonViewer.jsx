import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  ArrowLeft, ArrowRight, ArrowUp, Braces, ChevronDown, ChevronRight, ChevronsDownUp, ChevronsUpDown, Copy, FolderOpen, Pencil,
  Pin, PinOff, SlidersHorizontal,
} from 'lucide-react'
import { jsonApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useCopy } from '../lib/useCopy.js'
import PageShell from '../components/PageShell.jsx'
import Loading from '../components/Loading.jsx'
import PagePending from '../components/PagePending.jsx'
import Dialog from '../components/Dialog.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import Field from '../components/Field.jsx'
import Info from '../components/Info.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import MenuPopup, { useMenu } from '../components/MenuPopup.jsx'
import SearchField from '../components/SearchField.jsx'
import Segmented from '../components/Segmented.jsx'
import { usePrompt } from '../components/PromptDialog.jsx'
import { askConfirm } from '../lib/confirm.js'
import OpenFileDialog, { FileTabs, folderOf, openedAs } from '../components/OpenFile.jsx'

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
      <span className="tree-sub muted json-leaf" title="Edit" onClick={() => setDraft(shown)}>
        {typeof value === 'string' ? `"${value}"` : shown}
      </span>
    )
  }
  return (
    <input
      className="json-input"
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
      onContextMenu: (e) => { ctx.select(path); ctx.menu(e) },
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
          <span className="json-twist" onClick={(e) => { e.stopPropagation(); setOpen(!open) }}>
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
      <span className="json-indent" />
      <span className="tree-label">{name}</span>
      <LeafValue value={value} onCommit={(t) => ctx.edit(path, t)} onInvalid={ctx.invalid} />
    </div>
  )
}

function ListRow({ row: r, ctx }) {
  const row = useRowProps(ctx, r.path)
  return (
    <div className={`tree-row json-grid selectable${row.selected ? ' selected' : ''}`} {...row.props}>
      <span className="tree-label" title={labelOf(r.path)}>{labelOf(r.path)}</span>
      <span className="tree-sub muted">{typeOf(r.value)}</span>
      <div className="tree-sub">
        {isContainer(r.value) ? (
          <span className="tree-sub muted">{Object.keys(r.value).length} items</span>
        ) : (
          <LeafValue value={r.value} onCommit={(t) => ctx.edit(r.path, t)} onInvalid={ctx.invalid} />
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

// How a field of the form is checked before its value is saved.
function RulesDialog({ pin, title, onSave, onClose }) {
  const [rule, setRule] = useState(pin.rule || { type: 'any', min: '', max: '', list: '' })
  const [asText, setAsText] = useState(!!pin.asText)
  const set = (patch) => setRule((r) => ({ ...r, ...patch }))
  return (
    <Dialog title={title} onClose={onClose} guard
      footer={
        <>
          <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button className="btn btn-primary" onClick={() => onSave({ rule, asText })}>Save</button>
        </>
      }>
      <Field label="Allowed">
        <select value={rule.type} onChange={(e) => set({ type: e.target.value })}>
          {ruleTypes.map((t) => <option key={t} value={t}>{ruleLabels[t]}</option>)}
        </select>
      </Field>
      {['whole', 'decimal', 'length'].includes(rule.type) && (
        <div className="form-grid">
          <Field label="From"><input value={rule.min} onChange={(e) => set({ min: e.target.value })} /></Field>
          <Field label="To"><input value={rule.max} onChange={(e) => set({ max: e.target.value })} /></Field>
        </div>
      )}
      {rule.type === 'list' && <Field label="Values"><input placeholder="a, b, c" value={rule.list} onChange={(e) => set({ list: e.target.value })} /></Field>}
      <div className="form-checks">
        <label><input type="checkbox" checked={asText} onChange={(e) => setAsText(e.target.checked)} /> Always text</label>
        <Info>Saves what you type as text, also when it looks like a number, true, false or null.</Info>
      </div>
    </Dialog>
  )
}

// One field of the form: its name (the path is the tooltip), its value and a menu.
function FormField({ pin, value, ctx, onPatch, onRemove }) {
  const [rules, setRules] = useState(false)
  const ask = usePrompt()
  const path = labelOf(pin.path)
  const name = pin.name || path
  const rename = async () => {
    const next = await ask('Name', 'Rename field', { action: 'Rename', initial: pin.name || '' })
    if (next !== null) onPatch({ name: next.trim() })
  }
  return (
    <div className="line" data-item>
      <span className="row-text"><div title={path}>{name}</div></span>
      <span className="json-field"><LeafValue value={value} rule={pin.rule} onCommit={(t) => ctx.edit(pin.path, t, pin.asText)} onInvalid={ctx.invalid} /></span>
      <ItemMenu item={{ kind: 'jsonField', id: path, title: name }} deleteLabel="Remove from form" onDelete={onRemove}
        extra={[
          { label: 'Rename...', onClick: rename },
          { label: 'Rules...', onClick: () => setRules(true) },
          { label: 'Show in the file', onClick: () => ctx.select(pin.path, true) },
          value === null
            ? { label: 'Set to empty text', onClick: () => ctx.edit(pin.path, '', true) }
            : { label: 'Set to null', onClick: () => ctx.edit(pin.path, 'null') },
        ]} />
      {rules && <RulesDialog pin={pin} title={name} onClose={() => setRules(false)} onSave={(patch) => { setRules(false); onPatch(patch) }} />}
    </div>
  )
}

const VIEWS = [{ value: 'tree', label: 'Tree' }, { value: 'list', label: 'List' }]
const SHAPES = [{ value: 'all', label: 'All' }, { value: 'leaves', label: 'Values' }, { value: 'containers', label: 'Objects and arrays' }]

export default function JsonViewer() {
  const [links, setLinks] = useState(null)
  const [linksError, setLinksError] = useState('')
  const [active, setActive] = useState(null)
  const [data, setData] = useState(undefined)
  const [picking, setPicking] = useState(false)
  const [layout, setLayout] = useState('tree')
  const [signal, setSignal] = useState({ n: 0, open: false })
  const [views, setViews] = useState({}) // per-file filter state, kept while switching tabs
  // Null until they are read, and when they could not be: a change would replace the saved ones.
  const [pins, setPins] = useState(null)
  const [pinsError, setPinsError] = useState('')
  const [readError, setReadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [selected, setSelected] = useState(null)
  const [scrollTick, setScrollTick] = useState(0)
  const rowMenu = useMenu()
  const filterMenu = useMenu()
  const [valueDialog, setValueDialog] = useState(null) // { path, text }
  const history = useRef([])
  const toast = useToast()
  const copy = useCopy()
  const { busy, run } = useAsyncAction(toast)

  const view = (active && views[active]) || DEFAULT_VIEW
  const setView = (patch) => active && setViews((v) => ({ ...v, [active]: { ...(v[active] || DEFAULT_VIEW), ...patch } }))

  const loadLinks = useCallback(() => jsonApi.links()
    .then((r) => { setLinks(r.links); setLinksError(''); setActive((a) => a ?? r.links[0] ?? null) })
    .catch((e) => setLinksError(e.message)), [])
  useEffect(() => { loadLinks() }, [loadLinks])

  const shownFile = useRef(null)
  useEffect(() => {
    shownFile.current = active
    setSelected(null)
    history.current = []
    // Nothing of the file before stays on screen, so an edit cannot land in the wrong one.
    setData(undefined); setPins(null); setReadError(''); setPinsError('')
    if (!active) return
    let stale = false
    jsonApi.read(active)
      .then((r) => { if (!stale) setData(JSON.parse(r.content)) })
      .catch((e) => { if (!stale) setReadError(e.message) })
    jsonApi.pins(active)
      .then((r) => { if (!stale) setPins(r.pins) })
      .catch((e) => { if (!stale) setPinsError(e.message) })
    return () => { stale = true }
  }, [active, attempt])

  // Pins and their rules live on the server, next to the file links.
  const savePins = (next) => {
    setPins(next)
    run(() => jsonApi.setPins(active, next))
  }
  const pinned = (path) => !!pins?.some((p) => keyOf(p.path) === keyOf(path))
  const togglePin = (path) => pins &&
    savePins(pinned(path)
      ? pins.filter((p) => keyOf(p.path) !== keyOf(path))
      : [...pins, { path, name: '', rule: null, asText: false }])
  const patchPin = (path, patch) =>
    savePins(pins.map((p) => (keyOf(p.path) === keyOf(path) ? { ...p, ...patch } : p)))

  const add = (path) => run(() => jsonApi.addLink(path), {
    onSuccess: (r) => { setActive(openedAs(links, r.links, path) ?? r.links[0] ?? null); setLinks(r.links); setPicking(false) },
  })

  const remove = (path) => run(() => jsonApi.removeLink(path), {
    onSuccess: (r) => { setLinks(r.links); if (active === path) setActive(r.links[0] ?? null) },
  })

  // A file can be dropped anywhere on the page.
  const dropped = useRef(null)
  useEffect(() => {
    dropped.current = (file) => {
      if (file.path) add(file.path)
      else toast('This window cannot read where the dropped file is. Use Open.', 'error')
    }
  })
  useEffect(() => {
    const onDragOver = (e) => e.preventDefault()
    const onDrop = (e) => {
      e.preventDefault()
      const file = [...(e.dataTransfer?.files || [])].find((f) => f.name.toLowerCase().endsWith('.json'))
      if (file) dropped.current(file)
    }
    window.addEventListener('dragover', onDragOver)
    window.addEventListener('drop', onDrop)
    return () => { window.removeEventListener('dragover', onDragOver); window.removeEventListener('drop', onDrop) }
  }, [])

  // Applies one leaf edit to a copy of the document and saves it.
  const edit = (path, text, asText = false) => run(async () => {
    const next = structuredClone(data)
    const parent = getAt(next, path.slice(0, -1))
    const last = path[path.length - 1]
    parent[last] = coerce(text, parent[last], asText)
    await jsonApi.setValue(active, path, parent[last])
    if (shownFile.current === active) setData(next)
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
    menu: rowMenu.openAt,
    openValue: (path) => {
      const val = leafAt(path)
      if (val === undefined) return
      setValueDialog({ path, text: isContainer(val) ? JSON.stringify(val, null, 2) : val === null ? 'null' : String(val), container: isContainer(val) })
    },
  }

  const selValue = selected ? leafAt(selected) : undefined
  const textOf = (value) => (isContainer(value) ? JSON.stringify(value, null, 2) : String(value))
  const isLeaf = selected && selValue !== undefined && !isContainer(selValue)
  const setDepth = (d) => setView({ depth: d >= maxDepth ? null : Math.max(0, d) })
  const clearForm = async () => {
    if (await askConfirm('Clear the form? Its names and rules go with it. The file stays as it is.', { action: 'Clear form' })) savePins([])
  }

  return (
    <PageShell title="JSON" subtitle="Browse a JSON file and change its values in place: click a value to edit it, right-click a row for more. You can also drop a file here." fill
      nav={links.length > 0 && <FileTabs files={links} active={active} onSelect={setActive} onClose={remove} />}
      actions={<button className="btn btn-secondary" onClick={() => setPicking(true)}><FolderOpen /> Open</button>}>
      <ErrorText message={readError} onRetry={() => setAttempt((n) => n + 1)} />
      {!active && <EmptyState icon={Braces} title="No file open" action={<button className="btn btn-primary" onClick={() => setPicking(true)}>Open a file</button>} />}
      {active && !ready && !readError && <Loading label="file" />}
      {ready && (
        <>
          <div className="toolbar">
            <SearchField value={view.query} onChange={(query) => setView({ query })} label="Path, e.g. $.items or [0].name" />
            <span className="input-row">
              <button className="btn btn-ghost btn-sm btn-icon" disabled={!q} title="To the parent. The mouse wheel goes up and back" aria-label="To the parent"
                onClick={zoomOut} onWheel={wheel((d) => (d < 0 ? zoomIn() : zoomOut()))}><ArrowUp /></button>
              <button className="btn btn-ghost btn-sm btn-icon" disabled={!q} title="Previous next to it" aria-label="Previous next to it" onClick={() => sibling(-1)} onWheel={wheel(sibling)}><ArrowLeft /></button>
              <button className="btn btn-ghost btn-sm btn-icon" disabled={!q} title="Next one next to it" aria-label="Next one next to it" onClick={() => sibling(1)} onWheel={wheel(sibling)}><ArrowRight /></button>
            </span>
            <SearchField value={view.valueQuery} onChange={(valueQuery) => setView({ valueQuery })} label="Value" />
            <button ref={filterMenu.anchorRef} className={`btn btn-secondary btn-icon${view.off.length || view.shape !== 'all' || view.depth !== null ? ' active' : ''}`} onClick={filterMenu.toggle}
              title="Filter by type and depth" aria-label="Filter by type and depth" aria-haspopup="menu" aria-expanded={!!filterMenu.at}><SlidersHorizontal /></button>
            {filtering && <button className="btn btn-ghost btn-sm" onClick={reset}>Reset</button>}
          </div>

          <div className="duo-frame">
            <div className="duo wide-list">
              <section className="pane" aria-label="File">
                <div className="pane-head">
                  <Segmented label="Show as" options={VIEWS} value={layout} onChange={setLayout} />
                  <span className="text-secondary">{rows.length} of {nodes.length}</span>
                  {layout === 'tree' && (
                    <div className="pane-end">
                      <button className="btn btn-ghost btn-sm btn-icon" title="Expand all" aria-label="Expand all" onClick={() => setSignal((x) => ({ n: x.n + 1, open: true }))}><ChevronsUpDown /></button>
                      <button className="btn btn-ghost btn-sm btn-icon" title="Collapse all" aria-label="Collapse all" onClick={() => setSignal((x) => ({ n: x.n + 1, open: false }))}><ChevronsDownUp /></button>
                    </div>
                  )}
                </div>
                <div className="pane-scroll tree json-tree">
                  {rows.length === 0 && <span className="text-secondary">No matches</span>}
                  {layout === 'tree' && tree && <TreeNode node={tree} name="$" ctx={ctx} />}
                  {layout === 'list' && rows.map((r) => <ListRow key={keyOf(r.path)} row={r} ctx={ctx} />)}
                </div>
              </section>

              <div className="pane-stack">
                <section className="pane" aria-label="Selected value">
                  <div className="pane-head">
                    <h2 className="tree-label" title={selected ? labelOf(selected) : undefined}>{selected ? labelOf(selected) : 'Value'}</h2>
                    {selected && selValue !== undefined && (
                      <>
                        <span className="tag">{typeOf(selValue)}</span>
                        <div className="pane-end">
                          <button className="btn btn-ghost btn-sm btn-icon" title="Copy the value" aria-label="Copy the value" onClick={() => copy(textOf(selValue), 'Value')}><Copy /></button>
                          {isLeaf && pins && (
                            <button className="btn btn-ghost btn-sm btn-icon" disabled={busy} onClick={() => togglePin(selected)}
                              title={pinned(selected) ? 'Remove from form' : 'Add to form'} aria-label={pinned(selected) ? 'Remove from form' : 'Add to form'}>
                              {pinned(selected) ? <PinOff /> : <Pin />}
                            </button>
                          )}
                          {isLeaf && <button className="btn btn-ghost btn-sm btn-icon" title="Edit" aria-label="Edit" onClick={() => ctx.openValue(selected)}><Pencil /></button>}
                        </div>
                      </>
                    )}
                  </div>
                  <div className="pane-scroll">
                    {selected && selValue !== undefined ? <pre className="pre">{textOf(selValue)}</pre> : <span className="text-secondary">Nothing selected</span>}
                  </div>
                </section>

                <section className="pane" aria-label="Form">
                  <div className="pane-head">
                    <h2>Form<span className="panel-count">{pins?.length || ''}</span></h2>
                    <Info>The values you change often. Select a value and pin it to add it here.</Info>
                    {pins?.length > 0 && <div className="pane-end"><button className="btn btn-ghost btn-sm" onClick={clearForm} disabled={busy}>Clear</button></div>}
                  </div>
                  <div className="pane-scroll lines one">
                    <ErrorText message={pinsError} onRetry={() => setAttempt((n) => n + 1)} />
                    {pins?.length === 0 && <span className="text-secondary">Empty</span>}
                    {pins?.map((p) => {
                      const value = leafAt(p.path)
                      if (value === undefined || isContainer(value)) {
                        // Still in the form, so it must be possible to see it and take it out.
                        return (
                          <div key={keyOf(p.path)} className="line" data-item>
                            <span className="row-text"><div title={labelOf(p.path)}>{p.name || labelOf(p.path)}</div></span>
                            <span className="line-note">Not in the file</span>
                            <ItemMenu item={{ kind: 'jsonField', id: keyOf(p.path), title: p.name }} deleteLabel="Remove from form" onDelete={() => togglePin(p.path)} />
                          </div>
                        )
                      }
                      return <FormField key={keyOf(p.path)} pin={p} value={value} ctx={ctx} onPatch={(patch) => patchPin(p.path, patch)} onRemove={() => togglePin(p.path)} />
                    })}
                  </div>
                </section>
              </div>
            </div>
          </div>
        </>
      )}

      {rowMenu.at && selected && selValue !== undefined && (
        <MenuPopup at={rowMenu.at} onClose={rowMenu.close}>
          {[
            { label: isLeaf ? 'Edit...' : 'View...', onClick: () => ctx.openValue(selected) },
            isLeaf && pins && { label: pinned(selected) ? 'Remove from form' : 'Add to form', onClick: () => togglePin(selected), disabled: busy },
            { label: 'Show only this', onClick: () => setView({ query: labelOf(selected) }) },
            { label: 'Copy path', onClick: () => copy(labelOf(selected), 'Path') },
            { label: 'Copy value', onClick: () => copy(textOf(selValue), 'Value') },
          ].filter(Boolean).map((a) => (
            <button key={a.label} role="menuitem" className="menu-item" disabled={a.disabled} onClick={() => { rowMenu.close(); a.onClick() }}>{a.label}</button>
          ))}
        </MenuPopup>
      )}

      {filterMenu.at && (
        <MenuPopup at={filterMenu.at} onClose={filterMenu.close}>
          <div className="filter-box">
            <Segmented label="Show" options={SHAPES} value={view.shape} onChange={(shape) => setView({ shape })} />
            <div className="chips">
              {ALL_TYPES.map((t) => (
                <button key={t} type="button" className="chip" aria-pressed={!view.off.includes(t)} title="Double-click shows only this type"
                  onClick={() => toggleType(t)} onDoubleClick={() => setView({ off: ALL_TYPES.filter((x) => x !== t) })}>{t}</button>
              ))}
            </div>
            <label className="input-row">Depth
              <input className="grow" type="range" min={0} max={maxDepth} value={depth} onChange={(e) => setDepth(Number(e.target.value))} onWheel={(e) => setDepth(depth + (e.deltaY < 0 ? 1 : -1))} />
              <span className="num">{view.depth === null ? 'All' : depth}</span>
            </label>
          </div>
        </MenuPopup>
      )}

      {picking && (
        <OpenFileDialog title="Open a JSON file" browse={jsonApi.browse} initialPath={folderOf(active)} busy={busy} onPick={add} onClose={() => setPicking(false)} />
      )}

      {valueDialog && (
        <Dialog
          title={labelOf(valueDialog.path)}
          guard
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
          <textarea className="mono json-text" aria-label="Value"
            readOnly={valueDialog.container} value={valueDialog.text}
            onChange={(e) => setValueDialog({ ...valueDialog, text: e.target.value })} />
        </Dialog>
      )}
    </PageShell>
  )
}
