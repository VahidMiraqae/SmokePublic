import { useEffect, useMemo, useState } from 'react'
import { Copy, RefreshCw } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import Panel from '../components/Panel.jsx'
import Segmented from '../components/Segmented.jsx'
import { useCopy } from '../lib/useCopy.js'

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

// What goes in on the left, what comes out on the right. `head` is what a tool adds to the title of its input.
function InOut({ value, onChange, placeholder, head, above, out, error }) {
  const copy = useCopy()
  return (
    <div className="duo-frame">
      <div className="duo even">
        <section className="pane" aria-label="Input">
          <div className="pane-head"><h2>Input</h2>{head && <div className="pane-end">{head}</div>}</div>
          {above && <div className="pane-above">{above}</div>}
          <textarea className="pane-editor" aria-label="Input" spellCheck={false} placeholder={placeholder} value={value} onChange={(e) => onChange(e.target.value)} />
        </section>
        <section className="pane" aria-label="Result">
          <div className="pane-head">
            <h2>Result</h2>
            <div className="pane-end">
              <button className="btn btn-ghost btn-sm btn-icon" title="Copy" aria-label="Copy the result" disabled={error || !out} onClick={() => copy(out)}><Copy /></button>
            </div>
          </div>
          <div className="pane-scroll"><pre className={`pre${error ? ' text-danger' : ''}`} role={error ? 'alert' : undefined}>{out}</pre></div>
        </section>
      </div>
    </div>
  )
}

const MODES = [{ value: 'enc', label: 'Encode' }, { value: 'dec', label: 'Decode' }]

function Convert({ enc, dec }) {
  const [text, setText] = useState('')
  const [mode, setMode] = useState('enc')
  let out = '', error = false
  try { out = text ? (mode === 'enc' ? enc(text) : dec(text)) : '' } catch (e) { out = `Error: ${e.message}`; error = true }
  return <InOut value={text} onChange={setText} out={out} error={error} head={<Segmented label="Direction" options={MODES} value={mode} onChange={setMode} />} />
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
  return <InOut value={t} onChange={setT} placeholder="Paste a JWT" out={out} error={error} />
}

function Hash() {
  const [t, setT] = useState('')
  const [out, setOut] = useState('')
  // crypto.subtle exists only in secure contexts, so a plain-http network visit has no hashing.
  const possible = !!crypto.subtle
  useEffect(() => {
    if (!possible) return undefined
    let live = true
    const data = new TextEncoder().encode(t)
    Promise.all(['SHA-1', 'SHA-256', 'SHA-384', 'SHA-512'].map((a) => crypto.subtle.digest(a, data).then((d) => `${a}\n${hex(d)}`)))
      .then((r) => live && setOut(t ? r.join('\n\n') : ''))
    return () => { live = false }
  }, [t, possible])
  return <InOut value={t} onChange={setT} placeholder="Text to hash" error={!possible}
    out={possible ? out : 'Hashing needs a secure connection, so it is not available here.'} />
}

function Generate() {
  const copy = useCopy()
  const [n, setN] = useState(0)
  const [len, setLen] = useState(20)
  const guids = useMemo(() => Array.from({ length: 5 }, uuid), [n]) // eslint-disable-line react-hooks/exhaustive-deps
  const pw = useMemo(() => {
    const chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%^&*-_'
    return Array.from(crypto.getRandomValues(new Uint32Array(len)), (x) => chars[x % chars.length]).join('')
  }, [n, len]) // eslint-disable-line react-hooks/exhaustive-deps
  const row = (value, what) => (
    <div key={value} className="panel-item">
      <span className="flex-1 mono tool-value">{value}</span>
      <button className="btn btn-ghost btn-sm btn-icon" title="Copy" aria-label={`Copy the ${what}`} onClick={() => copy(value, what)}><Copy /></button>
    </div>
  )
  const again = <button className="btn btn-secondary btn-sm btn-icon" title="New ones" aria-label="New ones" onClick={() => setN(n + 1)}><RefreshCw /></button>
  return (
    <div className="board wide">
      <Panel title="Password" actions={<>
        <input className="usage-num" type="number" min={4} max={128} title="Length" aria-label="Password length" value={len} onChange={(e) => setLen(Math.min(128, Math.max(4, +e.target.value || 4)))} />
        {again}
      </>}>
        {row(pw, 'Password')}
      </Panel>
      <Panel title="GUIDs" actions={<>
        <button className="btn btn-ghost btn-sm btn-icon" title="Copy all" aria-label="Copy all GUIDs" onClick={() => copy(guids.join('\n'), 'GUIDs')}><Copy /></button>
        {again}
      </>}>
        <div className="panel-list">{guids.map((g) => row(g, 'GUID'))}</div>
      </Panel>
    </div>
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
    <InOut value={text} onChange={setText} placeholder="Text to search" out={out} error={error} above={
      <div className="input-row">
        <input className="grow mono" placeholder="Pattern" aria-label="Pattern" spellCheck={false} value={pat} onChange={(e) => setPat(e.target.value)} />
        <input className="usage-num mono" placeholder="Flags" title="Flags" aria-label="Flags" spellCheck={false} value={flags} onChange={(e) => setFlags(e.target.value)} />
      </div>
    } />
  )
}

const TOOLS = [
  { key: 'base64', label: 'Base64', render: () => <Convert key="base64" enc={b64enc} dec={b64dec} /> },
  { key: 'url', label: 'URL', render: () => <Convert key="url" enc={encodeURIComponent} dec={decodeURIComponent} /> },
  { key: 'jwt', label: 'JWT', render: () => <Jwt /> },
  { key: 'hash', label: 'Hash', render: () => <Hash /> },
  { key: 'regex', label: 'Regex', render: () => <Regex /> },
  { key: 'generate', label: 'GUID / Password', render: () => <Generate /> },
]

export default function Tools() {
  const [tab, setTab] = useState('base64')
  return (
    <PageShell title="Tools" subtitle="Encoders, decoders and generators. Everything stays on this PC."
      fill={tab !== 'generate'} sections={TOOLS} activeSection={tab} onSectionChange={setTab}>
      {TOOLS.find((t) => t.key === tab).render()}
    </PageShell>
  )
}
