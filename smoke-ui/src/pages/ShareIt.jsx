import { useEffect, useMemo, useState } from 'react'
import { Check, Download, Send, Share2, Trash2, X } from 'lucide-react'
import { shareItApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { fmtDateTime } from '../lib/dateFmt.js'
import PageShell from '../components/PageShell.jsx'
import Loading from '../components/Loading.jsx'
import ErrorText from '../components/ErrorText.jsx'

// An offer waits this long for an answer before Smoke drops it (ShareItStore.PendingOfferLifetime).
const OFFER_LIFETIME_MS = 20 * 60 * 1000

function formatBytes(bytes) {
  if (!bytes || bytes < 0) return ''
  const units = ['B', 'KB', 'MB', 'GB']
  let amount = bytes
  let unit = 0
  while (amount >= 1024 && unit < units.length - 1) {
    amount /= 1024
    unit += 1
  }
  return `${amount >= 100 || unit === 0 ? Math.round(amount) : amount.toFixed(1)} ${units[unit]}`
}

// 'left 12 min' / 'left 40 s' for an offer that is still open, so the user knows the window closes.
function timeLeft(receivedUtc, now) {
  const ms = Date.parse(receivedUtc) + OFFER_LIFETIME_MS - now
  if (Number.isNaN(ms) || ms <= 0) return 'closing'
  const mins = Math.floor(ms / 60000)
  if (mins >= 1) return `${mins} min left`
  return `${Math.floor(ms / 1000)} s left`
}

const OFFER_STATE = {
  pending: 'Waiting for you',
  accepted: 'You agreed',
  declined: 'You declined',
  expired: 'No answer',
}

const SENT_STATE = {
  waiting: 'Waiting for their answer',
  accepted: 'They agreed',
  declined: 'They declined',
  failed: 'Never reached them',
}

// One thing the user can share: a member, plus either a row of a module or a file path.
function Composer({ members, modules, busy, onSend }) {
  const [peerId, setPeerId] = useState('')
  const [moduleId, setModuleId] = useState('')
  const [itemId, setItemId] = useState('')
  const [items, setItems] = useState(null) // null: not loaded yet
  const [itemsError, setItemsError] = useState('')

  const module = useMemo(() => modules.find((m) => m.id === moduleId), [modules, moduleId])

  // The list of shareable rows belongs to the module, so it is fetched when the module changes.
  useEffect(() => {
    setItemId('')
    setItems(null)
    setItemsError('')
    if (!moduleId || module?.takesPath) return
    let stale = false
    shareItApi
      .items(moduleId)
      .then((r) => { if (!stale) setItems(r.items ?? []) })
      .catch((e) => { if (!stale) { setItems([]); setItemsError(e.message) } })
    return () => { stale = true }
  }, [moduleId, module?.takesPath])

  const chosen = module?.takesPath ? itemId.trim() : itemId
  const canSend = !!peerId && !!module && !!chosen && !busy

  return (
    <div className="shareit-compose">
      <div className="field">
        <label htmlFor="shareit-peer">Share with</label>
        {members.length === 0 ? (
          <p className="hint">No Smoke member is online right now.</p>
        ) : (
          <select id="shareit-peer" value={peerId} onChange={(e) => setPeerId(e.target.value)}>
            <option value="">Choose a member</option>
            {members.map((p) => (
              <option key={p.id} value={p.id}>{p.name}</option>
            ))}
          </select>
        )}
      </div>

      <div className="field">
        <label htmlFor="shareit-module">What to share</label>
        <select id="shareit-module" value={moduleId} onChange={(e) => setModuleId(e.target.value)}>
          <option value="">Choose a module</option>
          {modules.map((m) => (
            <option key={m.id} value={m.id}>{m.title}</option>
          ))}
        </select>
      </div>

      {module && (
        <div className="field">
          <label htmlFor="shareit-item">{module.takesPath ? 'Installer file' : 'Which one'}</label>
          {module.takesPath ? (
            <>
              <input
                id="shareit-item"
                type="text"
                value={itemId}
                placeholder="C:\\Setup\\app.exe"
                spellCheck={false}
                onChange={(e) => setItemId(e.target.value)}
              />
              <p className="hint">A .msi, .msp or .exe on this PC, up to 10 MB.</p>
            </>
          ) : itemsError ? (
            <ErrorText message={itemsError} prefix="Could not list these: " />
          ) : items === null ? (
            <Loading label="items" />
          ) : items.length === 0 ? (
            <p className="hint">Nothing to share in {module.title} yet.</p>
          ) : (
            <select id="shareit-item" value={itemId} onChange={(e) => setItemId(e.target.value)}>
              <option value="">Choose one</option>
              {items.map((i) => (
                <option key={i.id} value={i.id}>{i.title}</option>
              ))}
            </select>
          )}
        </div>
      )}

      <div className="field shareit-compose-action">
        <button className="btn btn-primary" disabled={!canSend} onClick={() => onSend(peerId, moduleId, chosen)}>
          <Send /> {busy ? 'Sending...' : 'Send the offer'}
        </button>
      </div>
    </div>
  )
}

// An offer another machine sent. Agree is what puts the data on this PC.
function Offer({ offer, now, busy, onAnswer, onInstall, onForget }) {
  return (
    <div className={`shareit-offer${offer.decision === 'pending' ? ' pending' : ''}`}>
      <div className="shareit-offer-head">
        <span className="shareit-offer-who">{offer.peerName}</span>
        <span className="text-secondary">
          wants to share {offer.moduleTitle.toLowerCase()}: <strong>{offer.title}</strong>
        </span>
        <span className="shareit-tag">{OFFER_STATE[offer.decision] || offer.decision}</span>
      </div>

      <div className="shareit-offer-meta">
        {offer.fileName ? `${offer.fileName} (${formatBytes(offer.fileSize)})` : offer.detail || offer.moduleTitle}
        {' · '}{fmtDateTime(offer.receivedUtc)}
        {offer.decision === 'pending' && ` · ${timeLeft(offer.receivedUtc, now)}`}
        {offer.added && ` · added as ${offer.added}`}
      </div>
      {offer.error && <ErrorText message={offer.error} />}

      <div className="shareit-offer-actions">
        {offer.decision === 'pending' && (
          <>
            <button className="btn btn-primary btn-sm" disabled={busy} onClick={() => onAnswer(offer.id, true)}>
              <Check /> Agree
            </button>
            <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onAnswer(offer.id, false)}>
              <X /> Decline
            </button>
          </>
        )}
        {offer.canInstall && (
          <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onInstall(offer.id)}>
            <Download /> Run {offer.fileName}
          </button>
        )}
        {offer.decision !== 'pending' && (
          <button className="btn btn-ghost btn-sm btn-danger" disabled={busy} onClick={() => onForget(offer.id)}>
            <Trash2 /> Remove
          </button>
        )}
      </div>
    </div>
  )
}

export default function ShareIt() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [state, setState] = useState(null)
  const [error, setError] = useState('')
  const [now, setNow] = useState(Date.now())

  const load = async () => {
    try {
      setState(await shareItApi.state())
      setError('')
    } catch (e) {
      setError(e.message)
    }
  }
  useEffect(() => { load() }, [])
  // The offer arrives over the peer channel, so the page has to ask again to see it.
  usePollWhenVisible(load, 4000)
  useEffect(() => {
    const id = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(id)
  }, [])

  const act = (fn, done) =>
    run(async () => {
      const r = await fn()
      if (r && r.error) throw new Error(r.error)
      return r
    }, {
      onSuccess: (r) => { if (r) { toast(done(r)); load() } },
    })

  if (!state) {
    return (
      <PageShell title="ShareIt" width={{ storageKey: 'pages.width.shareit', defaultWidth: 780 }}>
        {!error && <Loading label="ShareIt" />}
        <ErrorText message={error} prefix="ShareIt is not available: " />
      </PageShell>
    )
  }

  const members = state.members ?? []
  const modules = state.modules ?? []
  const incoming = state.incoming ?? []
  const outgoing = state.outgoing ?? []
  const open = incoming.filter((o) => o.decision === 'pending')
  const decided = incoming.filter((o) => o.decision !== 'pending')

  return (
    <PageShell
      title="ShareIt"
      subtitle="Offer one thing of yours to another member on the LAN. They decide, and on yes the data is saved on their PC."
      width={{ storageKey: 'pages.width.shareit', defaultWidth: 780 }}
    >
      <ErrorText message={error} className="shareit-error" />

      <section className="section">
        <h2 className="section-title">Send an offer</h2>
        <Composer
          members={members}
          modules={modules}
          busy={busy}
          onSend={(peerId, moduleId, itemId) =>
            act(
              () => shareItApi.send(peerId, moduleId, itemId),
              (r) => `Offer sent to ${r.peerName}. Waiting for their answer.`,
            )
          }
        />
      </section>

      <section className="section">
        <h2 className="section-title">
          Asking you
          {open.length > 0 && <span className="shareit-count">{open.length}</span>}
        </h2>
        {incoming.length === 0 ? (
          <p className="text-secondary">No one is sharing anything with you.</p>
        ) : (
          <div className="shareit-list">
            {[...open, ...decided].map((o) => (
              <Offer
                key={o.id}
                offer={o}
                now={now}
                busy={busy}
                onAnswer={(id, agree) =>
                  act(
                    () => (agree ? shareItApi.accept(id) : shareItApi.decline(id)),
                    (r) => (agree
                      ? `Added to ${modules.find((m) => m.id === o.module)?.title ?? 'your data'}${r.added ? `: ${r.added}` : ''}.`
                      : 'Declined. Nothing was added.'),
                  )
                }
                onInstall={(id) => act(() => shareItApi.install(id), () => 'Installer started.')}
                onForget={(id) => act(() => shareItApi.forget(id), () => 'Removed.')}
              />
            ))}
          </div>
        )}
      </section>

      <section className="section">
        <h2 className="section-title">You offered</h2>
        {outgoing.length === 0 ? (
          <p className="text-secondary">You have not shared anything yet.</p>
        ) : (
          <div className="shareit-list">
            {outgoing.map((s) => (
              <div key={s.id} className="shareit-offer">
                <div className="shareit-offer-head">
                  <span className="shareit-offer-who">{s.peerName}</span>
                  <span className="text-secondary">
                    {s.moduleTitle.toLowerCase()}: <strong>{s.title}</strong>
                  </span>
                  <span className={`shareit-tag${s.status === 'failed' ? ' error' : ''}`}>
                    {SENT_STATE[s.status] || s.status}
                  </span>
                </div>
                <div className="shareit-offer-meta">
                  {s.detail || s.moduleTitle}
                  {' · '}{fmtDateTime(s.sentUtc)}
                  {s.answeredUtc && ` · answered ${fmtDateTime(s.answeredUtc)}`}
                </div>
                {s.error && <ErrorText message={s.error} />}
                <div className="shareit-offer-actions">
                  <button className="btn btn-ghost btn-sm btn-danger" disabled={busy} onClick={() => act(() => shareItApi.forget(s.id), () => 'Removed.')}>
                    <Trash2 /> Remove
                  </button>
                </div>
              </div>
            ))}
          </div>
        )}
      </section>

      <p className="text-secondary shareit-note">
        <Share2 /> Offers only reach members on this network, and nothing is added to a PC before its owner agrees.
      </p>
    </PageShell>
  )
}
