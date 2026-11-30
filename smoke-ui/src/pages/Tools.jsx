import { useEffect, useMemo, useState } from 'react'
import { Copy } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import { useToast } from '../components/Toast.jsx'

const b64enc = (s) => btoa(String.fromCharCode(...new TextEncoder().encode(s)))
const b64dec = (s) => new TextDecoder().decode(Uint8Array.from(atob(s.replace(/-/g, '+').replace(/_/g, '/').replace(/\s/g, '')), (c) => c.charCodeAt(0)))
const hex = (buf) => [...new Uint8Array(buf)].map((b) => b.toString(16).padStart(2, '0')).join('')
// crypto.randomUUID exists only in secure contexts, so a LAN visit over plain http needs this fallback.
const uuid = () => {
  if (crypto.randomUUID) return crypto.randomUUID()
  const b = crypto.getRandomValues(new Uint8Array(16))
  b[6] = (b[6] & 0x0f) | 0x40
  b[8] = (b[8] & 0x3f) | 0x80
  const h = hex(b)
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`
}
const area = { className: 'input', rows: 6, spellCheck: false, style: { width: '100%', fontFamily: 'monospace' } }

function Out({ value, error }) {
  const toast = useToast()
  return (
    <div style={{ marginTop: 8 }}>
      <pre style={{ margin: 0, padding: 10, border: '1px solid var(--border)', borderRadius: 6, minHeight: 60, whiteSpace: 'pre-wrap', wordBreak: 'break-all', fontSize: 12, color: error ? '#dc2626' : undefined }}>{value}</pre>
      {!error && value && <button className="btn btn-ghost btn-sm" onClick={() => navigator.clipboard.writeText(value).then(() => toast('Copied', 'success'))}><Copy /> Copy</button>}
    </div>
  )
}

function Convert({ enc, dec, encLabel, decLabel }) {
  const [text, setText] = useState('')
  const [mode, setMode] = useState('enc')
  let out = '', error = false
  try { out = text ? (mode === 'enc' ? enc(text) : dec(text)) : '' } catch (e) { out = `Error: ${e.message}`; error = true }
  return (
    <>
      <div className="flex gap-6" style={{ marginBottom: 8 }}>
        <button className={`btn btn-sm ${mode === 'enc' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => setMode('enc')}>{encLabel}</button>
        <button className={`btn btn-sm ${mode === 'dec' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => setMode('dec')}>{decLabel}</button>
      </div>
      <textarea {...area} value={text} onChange={(e) => setText(e.target.value)} />
      <Out value={out} error={error} />
    </>
  )
}

function Jwt() {
  const [t, setT] = useState('')
  let out = '', error = false
  if (t.trim()) {
    try {
      const [h, p] = t.trim().split('.')
      const payload = JSON.parse(b64dec(p))
      const exp = payload.exp ? `\n\nexp: ${new Date(payload.exp * 1000).toLocaleString()}${payload.exp * 1000 < Date.now() ? '  (EXPIRED)' : ''}` : ''
      out = `${JSON.stringify(JSON.parse(b64dec(h)), null, 2)}\n\n${JSON.stringify(payload, null, 2)}${exp}`
    } catch { out = 'Not a valid JWT'; error = true }
  }
  return (<><textarea {...area} placeholder="Paste a JWT" value={t} onChange={(e) => setT(e.target.value)} /><Out value={out} error={error} /></>)
}

function Hash() {
  const [t, setT] = useState('')
  const [out, setOut] = useState('')
  useEffect(() => {
    // crypto.subtle exists only in secure contexts, so a plain-http network visit has no hashing.
    if (!crypto.subtle) { setOut('Hashing needs a secure connection, so it is not available here.'); return undefined }
    let live = true
    const data = new TextEncoder().encode(t)
    Promise.all(['SHA-1', 'SHA-256', 'SHA-384', 'SHA-512'].map((a) => crypto.subtle.digest(a, data).then((d) => `${a}\n${hex(d)}`)))
      .then((r) => live && setOut(t ? r.join('\n\n') : ''))
    return () => { live = false }
  }, [t])
  return (<><textarea {...area} placeholder="Text to hash" value={t} onChange={(e) => setT(e.target.value)} /><Out value={out} /></>)
}

function Generate() {
  const [n, setN] = useState(0)
  const [len, setLen] = useState(20)
  const guids = useMemo(() => Array.from({ length: 5 }, uuid).join('\n'), [n]) // eslint-disable-line react-hooks/exhaustive-deps
  const pw = useMemo(() => {
    const chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%^&*-_'
    return Array.from(crypto.getRandomValues(new Uint32Array(len)), (x) => chars[x % chars.length]).join('')
  }, [n, len]) // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <>
      <div className="flex gap-6 items-center">
        <button className="btn btn-primary btn-sm" onClick={() => setN(n + 1)}>Regenerate</button>
        <label>Password length <input className="input" type="number" min={4} max={128} style={{ width: 70 }} value={len} onChange={(e) => setLen(Math.min(128, Math.max(4, +e.target.value || 4)))} /></label>
      </div>
      <div className="text-secondary" style={{ marginTop: 8 }}>GUIDs</div><Out value={guids} />
      <div className="text-secondary" style={{ marginTop: 8 }}>Password</div><Out value={pw} />
    </>
  )
}

function Regex() {
  const [pat, setPat] = useState('')
  const [flags, setFlags] = useState('g')
  const [text, setText] = useState('')
  let out = '', error = false
  if (pat) {
    try {
      const re = new RegExp(pat, flags.includes('g') ? flags : `${flags}g`)
      const ms = [...text.matchAll(re)]
      out = ms.length ? ms.map((m, i) => `#${i + 1} @${m.index}: ${JSON.stringify(m[0])}${m.length > 1 ? `  groups: ${JSON.stringify(m.slice(1))}` : ''}`).join('\n') : 'No matches'
    } catch (e) { out = e.message; error = true }
  }
  return (
    <>
      <div className="flex gap-6" style={{ marginBottom: 8 }}>
        <input className="input" style={{ flex: 1, fontFamily: 'monospace' }} placeholder="Pattern" value={pat} onChange={(e) => setPat(e.target.value)} />
        <input className="input" style={{ width: 70 }} placeholder="flags" value={flags} onChange={(e) => setFlags(e.target.value)} />
      </div>
      <textarea {...area} placeholder="Test text" value={text} onChange={(e) => setText(e.target.value)} />
      <Out value={out} error={error} />
    </>
  )
}

const TABS = {
  Base64: () => <Convert enc={b64enc} dec={b64dec} encLabel="Encode" decLabel="Decode" />,
  URL: () => <Convert enc={encodeURIComponent} dec={decodeURIComponent} encLabel="Encode" decLabel="Decode" />,
  JWT: Jwt, Hash, 'GUID / Password': Generate, Regex,
}

export default function Tools() {
  const [tab, setTab] = useState('Base64')
  const Active = TABS[tab]
  return (
    <>
      <PageHeader title="Tools" subtitle="Encoders, decoders and generators. Everything runs locally."
        actionsClassName="segmented"
        actions={Object.keys(TABS).map((k) => <button key={k} className={`segmented-item${tab === k ? ' active' : ''}`} onClick={() => setTab(k)}>{k}</button>)} />
      <Active />
    </>
  )
}
