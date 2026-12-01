import { Fragment, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { Send, RefreshCw, Check, Clock, AlertCircle } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'
import ErrorText from '../components/ErrorText.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { messagingApi } from '../api.js'

// Plain text messages between Smoke instances on the same network. Peers find each other by UDP
// announce; messages travel over the peer listener on port 5255. Only text for now.

// Outgoing status shown as an icon; the label becomes the tooltip.
const STATUS_ICON = {
  sending: { Icon: Clock, label: 'Sending' },
  sent: { Icon: Check, label: 'Sent' },
  failed: { Icon: AlertCircle, label: 'Not delivered', color: 'var(--danger, #dc2626)' },
}

// True when a poll returned the same messages in the same order, so the previous array can be kept.
function sameMessages(a, b) {
  if (a.length !== b.length) return false
  return a.every((m, i) => {
    const n = b[i]
    const keys = Object.keys(m)
    return keys.length === Object.keys(n).length && keys.every((k) => m[k] === n[k])
  })
}

const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat']
const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']

// Local calendar day, used to decide where a day separator goes.
function dayKey(v) {
  const d = new Date(v)
  return `${d.getFullYear()}-${d.getMonth()}-${d.getDate()}`
}

// Separator label such as "Tue Dec 1 2026".
function dayLabel(v) {
  const d = new Date(v)
  return `${WEEKDAYS[d.getDay()]} ${MONTHS[d.getMonth()]} ${d.getDate()} ${d.getFullYear()}`
}

function timeLabel(v) {
  const d = new Date(v)
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`
}

export default function Messaging() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [state, setState] = useState(null)
  const [threads, setThreads] = useState([])
  const [selected, setSelected] = useState(null)
  const [messages, setMessages] = useState([])
  const [threadLoading, setThreadLoading] = useState(false)
  const [draft, setDraft] = useState('')
  const [loadError, setLoadError] = useState(null)
  const [renaming, setRenaming] = useState(null)
  const bottomRef = useRef(null)
  const inputRef = useRef(null)

  // Grow the prompt with its text, up to 7 lines, then scroll.
  useLayoutEffect(() => {
    const el = inputRef.current
    if (!el) return
    el.style.height = 'auto'
    const style = getComputedStyle(el)
    const padding = parseFloat(style.paddingTop) + parseFloat(style.paddingBottom)
    const max = 7 * parseFloat(style.lineHeight) + padding
    el.style.height = `${Math.min(el.scrollHeight, max)}px`
    el.style.overflowY = el.scrollHeight > max ? 'auto' : 'hidden'
  }, [draft, selected])

  const loadState = () =>
    messagingApi.state().then((s) => { setState(s); setLoadError(s.error || null) })
      .catch((e) => setLoadError(e.message))

  const loadThreads = () => messagingApi.threads().then((r) => setThreads(r.threads)).catch(() => {})

  const loadThread = (peerId) => {
    if (!peerId) return Promise.resolve()
    return messagingApi.thread(peerId).then((r) => setMessages((prev) => (sameMessages(prev, r.messages) ? prev : r.messages))).catch(() => {})
  }

  useEffect(() => { loadState(); loadThreads() }, [])
  usePollWhenVisible(() => { loadState(); loadThreads(); if (selected) loadThread(selected) }, 3000)

  useEffect(() => {
    if (!selected) { setMessages([]); setThreadLoading(false); return }
    setThreadLoading(true)
    loadThread(selected).then(() => messagingApi.markRead(selected)).then(loadThreads).catch(() => {})
      .finally(() => setThreadLoading(false))
  }, [selected])

  useEffect(() => { bottomRef.current?.scrollIntoView({ block: 'end' }) }, [messages.length])

  const peers = state?.peers ?? []
  const selectedPeer = peers.find((p) => p.id === selected)
  const selectedName = selectedPeer?.name ?? threads.find((t) => t.peerId === selected)?.peerName ?? ''

  const send = () => {
    const text = draft.trim()
    if (!text || !selected) return
    run(() => messagingApi.send(selected, text), {
      onSuccess: (r) => {
        setDraft('')
        if (r?.message?.status === 'failed') toast('Message not delivered', 'error')
        else toast(`Message sent to ${selectedName || 'peer'}`, 'success')
      },
    }).then(() => Promise.all([loadThread(selected), loadThreads()])).catch(() => {})
  }

  const onKey = (e) => {
    if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send() }
  }

  const saveName = () => {
    const name = renaming?.trim()
    setRenaming(null)
    if (!name || name === state?.self.name) return
    run(() => messagingApi.rename(name), { onSuccess: setState })
  }

  // Everyone the user has talked to or can see right now, online peers first.
  const people = [
    ...peers.map((p) => ({ peerId: p.id, peerName: p.name, online: true })),
    ...threads
      .filter((t) => !peers.some((p) => p.id === t.peerId))
      .map((t) => ({ ...t, online: false })),
  ]

  return (
    <div className="messaging-page">
      <PageHeader
        title="Messages"
        subtitle={state ? `You are "${state.self.name}" on the network` : 'Messages to other Smoke instances on this network'}
        actions={
          <button className="btn ghost" onClick={() => { loadState(); loadThreads() }} title="Refresh">
            <RefreshCw size={14} />
          </button>
        }
      />

      <ErrorText>{loadError}</ErrorText>

      {!state && !loadError && <Loading />}

      {state && (
        <div className="messaging" style={{ display: 'grid', gridTemplateColumns: '240px 1fr', gap: 12, flex: 1, minHeight: 0 }}>
          <div className="list" style={{ overflowY: 'auto' }}>
            <div className="subtitle" style={{ padding: '4px 8px' }}>
              {renaming !== null ? (
                <input
                  autoFocus
                  value={renaming}
                  maxLength={40}
                  onChange={(e) => setRenaming(e.target.value)}
                  onBlur={saveName}
                  onKeyDown={(e) => { if (e.key === 'Enter') e.currentTarget.blur(); if (e.key === 'Escape') setRenaming(null) }}
                  style={{ width: '100%' }}
                />
              ) : (
                <button className="btn ghost" style={{ width: '100%', justifyContent: 'flex-start' }} onClick={() => setRenaming(state.self.name)}>
                  Your name: {state.self.name}
                </button>
              )}
            </div>

            {people.length === 0 && (
              <div className="subtitle" style={{ padding: '8px' }}>
                No one else is on the network yet. Start Smoke on another machine on the same LAN.
              </div>
            )}

            {people.map((p) => (
              <ListRow
                key={p.peerId}
                selected={selected === p.peerId}
                inactive={!p.online}
                onClick={() => setSelected(p.peerId)}
                leading={
                  <span>
                    <span title={p.online ? 'Online' : 'Offline'} style={{ display: 'inline-block', width: 8, height: 8, borderRadius: 4, marginRight: 8, background: p.online ? 'var(--success, #16a34a)' : 'var(--border-strong)' }} />
                    {p.peerName}
                  </span>
                }
                trailing={p.unread ? <span className="badge">{p.unread}</span> : null}
              />
            ))}
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', minWidth: 0, minHeight: 0 }}>
            {!selected && <div className="subtitle">Choose a person to start a conversation.</div>}

            {selected && (
              <>
                <div style={{ fontWeight: 500, marginBottom: 8 }}>
                  {selectedName}
                  {!selectedPeer && <span className="subtitle"> · offline, messages cannot be sent</span>}
                </div>

                {threadLoading && <Loading label="messages" />}
                <div style={{ flex: 1, minHeight: 0, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 6, paddingRight: 4 }}>
                  {messages.map((m, i) => {
                    const showDay = i === 0 || dayKey(messages[i - 1].utc) !== dayKey(m.utc)
                    const status = m.outgoing ? STATUS_ICON[m.status] : null
                    return (
                      <Fragment key={m.id}>
                        {showDay && (
                          <div className="subtitle" style={{ display: 'flex', alignItems: 'center', gap: 10, margin: '8px 0', fontSize: 12 }}>
                            <span style={{ flex: 1, height: 1, background: 'var(--border)' }} />
                            <span>{dayLabel(m.utc)}</span>
                            <span style={{ flex: 1, height: 1, background: 'var(--border)' }} />
                          </div>
                        )}
                        <div style={{ alignSelf: m.outgoing ? 'flex-end' : 'flex-start', maxWidth: '75%', display: 'flex', alignItems: 'flex-end', gap: 6 }}>
                          <div
                            style={{
                              padding: '6px 10px',
                              borderRadius: 8,
                              background: m.outgoing ? 'var(--accent-soft)' : 'var(--surface)',
                              border: '1px solid var(--border)',
                              whiteSpace: 'pre-wrap',
                              wordBreak: 'break-word',
                              minWidth: 0,
                            }}
                            title={m.error || undefined}
                          >
                            {m.text}
                          </div>
                          <div className="subtitle" style={{ fontSize: 11, opacity: 0.6, display: 'flex', alignItems: 'center', gap: 4, flexShrink: 0, paddingBottom: 2 }}>
                            <span>{timeLabel(m.utc)}</span>
                            {status && (
                              <span title={status.label} style={{ display: 'inline-flex', color: status.color }}>
                                <status.Icon size={12} />
                              </span>
                            )}
                          </div>
                        </div>
                      </Fragment>
                    )
                  })}
                  <div ref={bottomRef} />
                </div>

                <div style={{ position: 'relative', marginTop: 8, border: '1px solid var(--border)', borderRadius: 8, background: 'var(--surface)' }}>
                  <textarea
                    ref={inputRef}
                    value={draft}
                    onChange={(e) => setDraft(e.target.value)}
                    onKeyDown={onKey}
                    rows={2}
                    maxLength={4000}
                    placeholder="Type a message. Enter sends, Shift+Enter starts a new line."
                    style={{ display: 'block', width: '100%', boxSizing: 'border-box', resize: 'none', border: 'none', outline: 'none', background: 'transparent', padding: '10px 44px 10px 12px', font: 'inherit', lineHeight: '20px', color: 'inherit' }}
                    disabled={!selectedPeer}
                  />
                  <button className="btn primary btn-icon btn-sm" onClick={send} disabled={busy || !draft.trim() || !selectedPeer}
                          title="Send (Enter)" aria-label="Send"
                          style={{ position: 'absolute', right: 8, bottom: 8 }}>
                    <Send />
                  </button>
                </div>
              </>
            )}
          </div>
        </div>
      )}
    </div>
  )
}
