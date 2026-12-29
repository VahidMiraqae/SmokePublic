import { useRef, useState } from 'react'
import { Copy, Plus, Send, X } from 'lucide-react'
import { kvGet, kvUpdate } from '../lib/serverStore.js'
import PageShell from '../components/PageShell.jsx'
import EmptyState from '../components/EmptyState.jsx'
import Field from '../components/Field.jsx'
import Info from '../components/Info.jsx'
import Loading from '../components/Loading.jsx'
import Segmented from '../components/Segmented.jsx'
import { httpApi } from '../api.js'
import { parseCurl } from '../lib/curl.js'
import { askConfirm } from '../lib/confirm.js'
import { clickable } from '../lib/clickable.js'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useCopy } from '../lib/useCopy.js'
import { useToast } from '../components/Toast.jsx'
import ItemMenu from '../components/ItemMenu.jsx'

const KEY = 'smoke.http.saved'
const METHODS = ['GET', 'POST', 'PUT', 'PATCH', 'DELETE', 'HEAD', 'OPTIONS']
const PARTS = [{ value: 'body', label: 'Body' }, { value: 'headers', label: 'Headers' }]
const uid = () => Math.random().toString(36).slice(2, 10)
const blank = () => ({ id: null, name: '', method: 'GET', url: '', headers: [{ k: '', v: '' }], body: '' })

function pretty(body) {
  try { return JSON.stringify(JSON.parse(body), null, 2) } catch { return body }
}

const statusClass = (status) => (status < 300 ? 'text-success' : status < 400 ? 'text-warning' : 'text-danger')

export default function HttpClient() {
  const toast = useToast()
  const copy = useCopy()
  const [req, setReq] = useState(blank)
  const [opened, setOpened] = useState(req) // the request as it was opened or saved; anything else is unsaved
  const [saved, setSaved] = useState(() => kvGet(KEY, []))
  const [res, setRes] = useState(null)
  const [sending, setSending] = useState(false)
  const [part, setPart] = useState('body')
  const { busy: saving, run } = useAsyncAction(toast)
  const latest = useRef(0) // an answer to a request that is no longer shown is dropped

  const set = (patch) => setReq((r) => ({ ...r, ...patch }))
  const setHeader = (i, patch) => set({ headers: req.headers.map((h, j) => (j === i ? { ...h, ...patch } : h)) })
  const dirty = JSON.stringify(req) !== JSON.stringify(opened)

  const show = (next) => { latest.current++; setSending(false); setReq(next); setOpened(next); setRes(null) }
  const open = async (next) => {
    if (next.id && next.id === req.id) return
    if (dirty && !(await askConfirm('Discard this request? It has changes that are not saved.', { action: 'Discard' }))) return
    show(next)
  }

  const send = async () => {
    if (sending || !req.url.trim()) return
    const mine = ++latest.current
    setSending(true); setRes(null)
    const headers = {}
    req.headers.forEach((h) => { if (h.k.trim()) headers[h.k.trim()] = h.v })
    try {
      const answer = await httpApi.send({ method: req.method, url: req.url.trim(), headers, body: req.body })
      if (mine !== latest.current) return
      setRes(answer)
      setPart('body')
    } catch (e) {
      if (mine === latest.current) toast(e.message, 'error')
    } finally { if (mine === latest.current) setSending(false) }
  }

  const save = () => {
    const item = { ...req, id: req.id || uid(), name: req.name.trim() || req.url.trim().replace(/^https?:\/\//i, '').slice(0, 60) }
    return run(() => kvUpdate(KEY, (list) => (list.some((x) => x.id === item.id) ? list.map((x) => (x.id === item.id ? item : x)) : [...list, item]), []), {
      onSuccess: (list) => {
        setSaved(list)
        setOpened(item)
        // What was typed while it was being saved stays.
        setReq((r) => ({ ...r, id: item.id, name: r.name.trim() ? r.name : item.name }))
        toast('Saved', 'success')
      },
    })
  }

  // A move to another workspace takes the request out once the copy has landed, so it does not ask again.
  const remove = async (item, viaMove) => {
    if (!viaMove && !(await askConfirm(`Delete "${item.name}"?`, { action: 'Delete request' }))) return
    await run(() => kvUpdate(KEY, (list) => list.filter((x) => x.id !== item.id), []), {
      onSuccess: (list) => {
        setSaved(list)
        // The request stays on screen as an unsaved one.
        if (req.id === item.id) { setReq((r) => ({ ...r, id: null })); setOpened(blank()) }
      },
    })
  }

  const changeUrl = (value) => {
    const curl = parseCurl(value)
    if (!curl) return set({ url: value })
    latest.current++
    setSending(false)
    set({ ...curl, id: null })
    setRes(null)
    toast('Imported the curl command', 'success')
  }

  const text = res && (part === 'body' ? pretty(res.body) : res.headers.map((h) => `${h.name}: ${h.value}`).join('\n'))

  return (
    <PageShell title="HTTP" fill status={dirty && req.url ? 'Not saved' : ''}
      subtitle={'Send HTTP requests and keep the ones you reuse. {{vault:Name}} and {{vault-user:Name}} in the URL, the headers or the body are filled in with a password or user name from the Vault when the request is sent.'}
      actions={<button className="btn btn-secondary" onClick={() => open(blank())}><Plus /> New request</button>}>
      <div className="duo-frame">
        <div className="duo three">
          <section className="pane" aria-label="Saved requests">
            <div className="pane-head"><h2>Saved<span className="panel-count">{saved.length || ''}</span></h2></div>
            <div className="pane-scroll lines one cards">
              {saved.length === 0 && <span className="text-secondary">None</span>}
              {saved.map((s) => (
                <div key={s.id} data-item className={`line clickable${req.id === s.id ? ' selected' : ''}`} title={s.url} {...clickable(() => open(s))}>
                  <span className="row-text"><div>{s.name}</div></span>
                  <span className="tag">{s.method}</span>
                  <ItemMenu item={{ kind: 'httpRequest', id: s.id, title: s.name }} onDelete={({ viaMove } = {}) => remove(s, viaMove)} />
                </div>
              ))}
            </div>
          </section>

          <section className="pane" aria-label="Request">
            <div className="pane-head">
              <input className="pane-name" placeholder="Name" aria-label="Name" value={req.name} onChange={(e) => set({ name: e.target.value })} />
              <button className="btn btn-secondary btn-sm" onClick={save} disabled={saving || !req.url.trim() || !dirty}>Save</button>
            </div>
            <div className="pane-body scrolls">
              <div className="input-row">
                <select value={req.method} aria-label="Method" onChange={(e) => set({ method: e.target.value })}>
                  {METHODS.map((m) => <option key={m}>{m}</option>)}
                </select>
                <input className="grow" placeholder="URL or a curl command" aria-label="URL or a curl command" spellCheck={false} value={req.url}
                  onChange={(e) => changeUrl(e.target.value)} onKeyDown={(e) => e.key === 'Enter' && send()} />
                <button className="btn btn-primary" onClick={send} disabled={sending || !req.url.trim()}><Send /> Send</button>
              </div>
              <div>
                <div className="form-part-head">
                  <strong>Headers</strong>
                  <button className="btn btn-ghost btn-sm btn-icon" onClick={() => set({ headers: [...req.headers, { k: '', v: '' }] })} title="Add header" aria-label="Add header"><Plus /></button>
                </div>
                {req.headers.map((h, i) => (
                  <div key={i} className="input-row header-row">
                    <input placeholder="Name" aria-label={`Header ${i + 1} name`} value={h.k} onChange={(e) => setHeader(i, { k: e.target.value })} />
                    <input className="grow" placeholder="Value" aria-label={`Header ${i + 1} value`} value={h.v} onChange={(e) => setHeader(i, { v: e.target.value })} />
                    <button className="btn btn-ghost btn-sm btn-icon" title="Remove header" aria-label="Remove header" onClick={() => set({ headers: req.headers.length > 1 ? req.headers.filter((_, j) => j !== i) : [{ k: '', v: '' }] })}><X /></button>
                  </div>
                ))}
              </div>
              {!['GET', 'HEAD'].includes(req.method) && (
                <div className="fill-field">
                  <Field label="Body"><textarea className="mono" spellCheck={false} value={req.body} onChange={(e) => set({ body: e.target.value })} /></Field>
                </div>
              )}
            </div>
          </section>

          <section className="pane" aria-label="Response">
            {!res && (sending ? <div className="pane-body"><Loading label="the response" /></div> : <div className="pane-scroll"><EmptyState title="No response yet" /></div>)}
            {res && (
              <>
                <div className="pane-head">
                  <h2 className={statusClass(res.status)}>{res.status} {res.reason}</h2>
                  <span className="text-secondary">{res.ms} ms · {res.size} bytes</span>
                  {res.truncated && <span className="text-warning">Cut off<Info>The response is larger than what is shown.</Info></span>}
                  <div className="pane-end">
                    <Segmented label="Show" options={PARTS} value={part} onChange={setPart} />
                    <button className="btn btn-ghost btn-sm btn-icon" onClick={() => copy(text, part === 'body' ? 'Body' : 'Headers')} title="Copy" aria-label="Copy"><Copy /></button>
                  </div>
                </div>
                <div className="pane-scroll"><pre className="pre">{text}</pre></div>
              </>
            )}
          </section>
        </div>
      </div>
    </PageShell>
  )
}
