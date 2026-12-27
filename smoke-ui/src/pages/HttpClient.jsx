import { useEffect, useState } from 'react'
import { Send, Save, Plus, X } from 'lucide-react'
import { kvGet, kvSet } from '../lib/serverStore.js'
import PageShell from '../components/PageShell.jsx'
import { httpApi } from '../api.js'
import { parseCurl } from '../lib/curl.js'
import { useToast } from '../components/Toast.jsx'
import ItemMenu from '../components/ItemMenu.jsx'

const METHODS = ['GET', 'POST', 'PUT', 'PATCH', 'DELETE', 'HEAD', 'OPTIONS']
const LS = (k, d) => kvGet(k, d)
const uid = () => Math.random().toString(36).slice(2, 10)
const blank = () => ({ id: null, name: '', method: 'GET', url: '', headers: [{ k: '', v: '' }], body: '' })

function pretty(body) {
  try { return JSON.stringify(JSON.parse(body), null, 2) } catch { return body }
}

export default function HttpClient() {
  const toast = useToast()
  const [req, setReq] = useState(blank)
  const [saved, setSaved] = useState(() => LS('smoke.http.saved', []))
  const [res, setRes] = useState(null)
  const [busy, setBusy] = useState(false)
  const [tab, setTab] = useState('body')
  useEffect(() => { kvSet('smoke.http.saved', saved) }, [saved])

  const set = (patch) => setReq((r) => ({ ...r, ...patch }))
  const setHeader = (i, patch) => set({ headers: req.headers.map((h, j) => (j === i ? { ...h, ...patch } : h)) })

  const send = async () => {
    setBusy(true); setRes(null)
    const headers = {}
    req.headers.forEach((h) => { if (h.k.trim()) headers[h.k.trim()] = h.v })
    try {
      setRes(await httpApi.send({ method: req.method, url: req.url.trim(), headers, body: req.body }))
      setTab('body')
    } catch (e) {
      toast(e.message, 'error')
    } finally { setBusy(false) }
  }

  const save = () => {
    const name = req.name.trim() || `${req.method} ${req.url}`.slice(0, 50)
    const id = req.id || uid()
    const item = { ...req, id, name }
    setReq(item)
    setSaved((s) => (s.some((x) => x.id === id) ? s.map((x) => (x.id === id ? item : x)) : [...s, item]))
  }

  const statusColor = res && (res.status < 300 ? '#16a34a' : res.status < 400 ? '#d97706' : '#dc2626')

  return (
    <PageShell title="HTTP" subtitle="Compose and send HTTP requests; save the ones you reuse."
      actions={<button className="btn btn-secondary" onClick={() => { setReq(blank()); setRes(null) }}><Plus /> New request</button>}>
      <div style={{ display: 'flex', gap: 20, alignItems: 'flex-start' }}>
        <div style={{ width: 200, flex: '0 0 auto' }}>
          <div className="text-secondary" style={{ fontSize: 12, marginBottom: 6 }}>Saved</div>
          {saved.map((s) => (
            <div key={s.id} className="flex items-center" style={{ gap: 2 }}>
              <button className={`btn btn-ghost btn-sm${req.id === s.id ? ' active' : ''}`} style={{ flex: 1, justifyContent: 'flex-start', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}
                onClick={() => { setReq(s); setRes(null) }}>
                <b style={{ fontSize: 10, marginRight: 6 }}>{s.method}</b>{s.name}
              </button>
              <ItemMenu item={{ kind: 'httpRequest', id: s.id, title: s.name }}
                onDelete={() => setSaved(saved.filter((x) => x.id !== s.id))} />
            </div>
          ))}
          {saved.length === 0 && <p className="text-secondary" style={{ fontSize: 12 }}>None yet.</p>}
        </div>

        <div style={{ flex: 1, minWidth: 0 }}>
          <div className="flex gap-6" style={{ marginBottom: 8 }}>
            <select className="input" style={{ width: 110 }} value={req.method} onChange={(e) => set({ method: e.target.value })}>
              {METHODS.map((m) => <option key={m}>{m}</option>)}
            </select>
            <input className="input" style={{ flex: 1 }} placeholder="https://example.com/api  (or paste a curl command)" spellCheck={false} value={req.url}
              onChange={(e) => {
                const c = parseCurl(e.target.value)
                if (c) { set({ ...c, id: null }); setRes(null); toast('Imported cURL command', 'success') } else set({ url: e.target.value })
              }} onKeyDown={(e) => e.key === 'Enter' && req.url && send()} />
            <button className="btn btn-primary" onClick={send} disabled={busy || !req.url.trim()}><Send /> Send</button>
            <button className="btn btn-secondary" onClick={save} disabled={!req.url.trim()}><Save /> Save</button>
          </div>
          <div className="text-secondary" style={{ fontSize: 12, marginBottom: 6 }}>Use <code>{'{{vault:Name}}'}</code> (secret) or <code>{'{{vault-user:Name}}'}</code> (username) in the URL, headers or body; the server fills them in from the Vault.</div>
          <input className="input" style={{ marginBottom: 8 }} placeholder="Name (for saving)" value={req.name} onChange={(e) => set({ name: e.target.value })} />

          <div className="text-secondary" style={{ fontSize: 12, margin: '8px 0 4px' }}>Headers</div>
          {req.headers.map((h, i) => (
            <div key={i} className="flex gap-6" style={{ marginBottom: 4 }}>
              <input className="input" style={{ width: 200 }} placeholder="Name" value={h.k} onChange={(e) => setHeader(i, { k: e.target.value })} />
              <input className="input" style={{ flex: 1 }} placeholder="Value" value={h.v} onChange={(e) => setHeader(i, { v: e.target.value })} />
              <button className="btn btn-ghost btn-sm btn-icon" title="Remove header" onClick={() => set({ headers: req.headers.length > 1 ? req.headers.filter((_, j) => j !== i) : [{ k: '', v: '' }] })}><X /></button>
            </div>
          ))}
          <button className="btn btn-ghost btn-sm" onClick={() => set({ headers: [...req.headers, { k: '', v: '' }] })}><Plus /> Header</button>

          {!['GET', 'HEAD'].includes(req.method) && (
            <>
              <div className="text-secondary" style={{ fontSize: 12, margin: '8px 0 4px' }}>Body</div>
              <textarea className="input" rows={6} spellCheck={false} style={{ width: '100%', fontFamily: 'monospace' }} value={req.body} onChange={(e) => set({ body: e.target.value })} />
            </>
          )}

          {res && (
            <div style={{ marginTop: 16, borderTop: '1px solid var(--border)', paddingTop: 12 }}>
              <div className="flex gap-8 items-center" style={{ marginBottom: 8 }}>
                <b style={{ color: statusColor }}>{res.status} {res.reason}</b>
                <span className="text-secondary">{res.ms} ms · {res.size} bytes{res.truncated ? ' (truncated)' : ''}</span>
                <span style={{ flex: 1 }} />
                {['body', 'headers'].map((t) => (
                  <button key={t} className={`btn btn-ghost btn-sm${tab === t ? ' active' : ''}`} onClick={() => setTab(t)} style={{ textTransform: 'capitalize' }}>{t}</button>
                ))}
              </div>
              {tab === 'body'
                ? <pre style={{ maxHeight: 420, overflow: 'auto', margin: 0, fontSize: 12, whiteSpace: 'pre-wrap', wordBreak: 'break-all' }}>{pretty(res.body)}</pre>
                : <pre style={{ maxHeight: 420, overflow: 'auto', margin: 0, fontSize: 12 }}>{res.headers.map((h) => `${h.name}: ${h.value}`).join('\n')}</pre>}
            </div>
          )}
        </div>
      </div>
    </PageShell>
  )
}
