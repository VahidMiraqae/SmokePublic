import { useEffect, useState } from 'react'
import { Check, Download, Share2, Trash2, X } from 'lucide-react'
import { shareItApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { fmtDateTime } from '../lib/dateFmt.js'
import { SHARE_MODES } from '../lib/itemActions.js'
import PageShell from '../components/PageShell.jsx'
import Loading from '../components/Loading.jsx'
import ErrorText from '../components/ErrorText.jsx'

// An offer waits this long for an answer before Smoke drops it (ShareItStore.PendingOfferLifetime).
const OFFER_LIFETIME_MS = 20 * 60 * 1000

// What the sender chose, in the words this page shows next to each share.
const MODE_LABEL = { readonly: 'Read-only', editable: 'Editable' }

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

// A change a sharer made, waiting on its owner: pending until the owner answers, then approved or refused.
const PROPOSAL_STATE = {
  pending: 'Waiting for an answer',
  approved: 'They agreed',
  rejected: 'They refused',
}

// A change another machine made to a copy of one of this machine's items. The copy keeps the change until the owner
// answers: agreeing keeps it on every machine that has a copy, refusing sends this machine's copy back, which undoes it.
function Proposal({ proposal, owner, busy, onDecide }) {
  const label = owner
    ? (proposal.state === 'pending' ? 'Waiting for you' : proposal.state === 'approved' ? 'You agreed' : 'You refused')
    : PROPOSAL_STATE[proposal.state] || proposal.state
  return (
    <div className={`shareit-offer${proposal.state === 'pending' && owner ? ' pending' : ''}`}>
      <div className="shareit-offer-head">
        <span className="shareit-offer-who">{proposal.peerName}</span>
        <span className="text-secondary">
          {owner ? 'changed a copy you shared' : 'changed'} {proposal.moduleTitle.toLowerCase()}: <strong>{proposal.title}</strong>
        </span>
        <span className={`shareit-tag${proposal.state === 'rejected' ? ' error' : ''}`}>{label}</span>
      </div>
      <div className="shareit-offer-meta">
        {proposal.detail || proposal.moduleTitle}
        {' · '}{fmtDateTime(proposal.sentUtc)}
        {proposal.decidedUtc && ` · answered ${fmtDateTime(proposal.decidedUtc)}`}
      </div>
      {proposal.error && <ErrorText message={proposal.error} />}
      {owner && proposal.state === 'pending' && (
        <div className="shareit-offer-actions">
          <button className="btn btn-primary btn-sm" disabled={busy} onClick={() => onDecide(proposal.id, true)}>
            <Check /> Keep the change
          </button>
          <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onDecide(proposal.id, false)}>
            <X /> Undo it
          </button>
        </div>
      )}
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
        <span className="shareit-tag">{MODE_LABEL[offer.mode] || MODE_LABEL.editable}</span>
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

// This page is the record of sharing: what this machine offered, with the mode it chose, and what was offered here.
// Offering something is not done from here - it starts from the item's own menu on the page that holds it.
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

  const modules = state.modules ?? []
  const incoming = state.incoming ?? []
  const outgoing = state.outgoing ?? []
  const open = incoming.filter((o) => o.decision === 'pending')
  const decided = incoming.filter((o) => o.decision !== 'pending')
  const proposals = state.proposals ?? []
  const sentProposals = state.sentProposals ?? []

  return (
    <PageShell
      title="ShareIt"
      subtitle="What you have shared, and what other members have offered you. To share something, open it on its own page - a note or a shortcut - and choose Share from its menu."
      width={{ storageKey: 'pages.width.shareit', defaultWidth: 780 }}
    >
      <ErrorText message={error} className="shareit-error" />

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

      {proposals.length > 0 && (
        <section className="section">
          <h2 className="section-title">
            Changes to your items
            {proposals.some((p) => p.state === 'pending') && <span className="shareit-count">{proposals.filter((p) => p.state === 'pending').length}</span>}
          </h2>
          <div className="shareit-list">
            {proposals.map((p) => (
              <Proposal
                key={p.id}
                proposal={p}
                owner
                busy={busy}
                onDecide={(id, approve) =>
                  act(
                    () => shareItApi.decide(id, approve),
                    (r) => (approve ? 'Change kept, and sent to every copy.' : 'Change undone on that machine.'),
                  )
                }
              />
            ))}
          </div>
        </section>
      )}

      {sentProposals.length > 0 && (
        <section className="section">
          <h2 className="section-title">Changes you made</h2>
          <div className="shareit-list">
            {sentProposals.map((p) => <Proposal key={p.id} proposal={p} owner={false} busy={busy} onDecide={() => {}} />)}
          </div>
        </section>
      )}

      <section className="section">
        <h2 className="section-title">You offered</h2>
        {outgoing.length === 0 ? (
          <p className="text-secondary">You have not shared anything yet. Open a note or a shortcut and choose Share from its menu.</p>
        ) : (
          <div className="shareit-list">
            {outgoing.map((s) => (
              <div key={s.id} className="shareit-offer">
                <div className="shareit-offer-head">
                  <span className="shareit-offer-who">{s.peerName}</span>
                  <span className="text-secondary">
                    {s.moduleTitle.toLowerCase()}: <strong>{s.title}</strong>
                  </span>
                  <span className="shareit-tag">
                    {s.status === 'accepted'
                      ? (s.mode === 'readonly' ? 'They can only read it' : 'They can change it')
                      : (MODE_LABEL[s.mode] || MODE_LABEL.editable)}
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
                  {/* What the other machine may do with the copy can be changed after the share was sent: a copy it has
                      already agreed to is changed there, and one still waiting takes it when it is agreed. A file has
                      no such state, so its share has nothing to toggle. */}
                  {s.module !== 'installers' && (s.status === 'waiting' || s.status === 'accepted') && (
                    <span className="shareit-mode">
                      <span className="shareit-mode-label">Their copy is</span>
                      {SHARE_MODES.map((m) => (
                        <button
                          key={m.id}
                          className={`btn btn-sm${s.mode === m.id ? ' btn-primary' : ' btn-ghost'}`}
                          disabled={busy || s.mode === m.id}
                          onClick={() => act(() => shareItApi.setMode(s.id, m.id), () => (s.status === 'accepted' ? `Their copy is ${m.label.toLowerCase()} now.` : `The offer is ${m.label.toLowerCase()} now.`))}
                        >
                          {m.label}
                        </button>
                      ))}
                    </span>
                  )}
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