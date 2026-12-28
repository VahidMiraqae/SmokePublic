import { Fragment, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { Send, RefreshCw, Check, CheckCheck, Clock, AlertCircle, GripVertical, Paperclip, X, Pencil, Trash2, History } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'
import ErrorText from '../components/ErrorText.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { messagingApi } from '../api.js'
import { askConfirm } from '../lib/confirm.js'

// Plain text messages between Smoke instances on the same network. Peers find each other by UDP
// announce; messages travel over the peer listener on port 5255. Only text for now.

// Outgoing status shown as an icon; the label becomes the tooltip.
const STATUS_ICON = {
  sending: { Icon: Clock, label: 'Sending' },
  sent: { Icon: Check, label: 'Sent' },
  seen: { Icon: CheckCheck, label: 'Seen', color: 'var(--accent)' },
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

// Local hour, used to decide where an hour separator goes.
function hourKey(v) {
  return `${dayKey(v)}-${new Date(v).getHours()}`
}

// Separator label such as "Tue Dec 1 2026".
function dayLabel(v) {
  const d = new Date(v)
  return `${WEEKDAYS[d.getDay()]} ${MONTHS[d.getMonth()]} ${d.getDate()} ${d.getFullYear()}`
}

// Hour separator label such as "11:00".
function hourLabel(v) {
  const d = new Date(v)
  return `${String(d.getHours()).padStart(2, '0')}:00`
}

const MAX_ATTACHMENT_BYTES = 10 * 1024 * 1024

// Sends the file's bytes as base64, the form the peer protocol carries.
function readBase64(file) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve(String(reader.result).split(',')[1] ?? '')
    reader.onerror = () => reject(reader.error)
    reader.readAsDataURL(file)
  })
}

function isImageName(name) {
  return /\.(png|jpe?g|gif|webp|bmp)$/i.test(name ?? '')
}

function formatSize(bytes) {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}

function timeLabel(v) {
  const d = new Date(v)
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`
}

const PAGE_WIDTH_KEY = 'messaging.pageWidth'
const clampPageWidth = (w) => Math.min(1600, Math.max(480, w))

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
  const [file, setFile] = useState(null)
  const [dragging, setDragging] = useState(false)
  const [editing, setEditing] = useState(null) // { id, text } of the bubble being edited
  const fileInputRef = useRef(null)
  const [pageWidth, setPageWidth] = useState(() => clampPageWidth(Number(localStorage.getItem(PAGE_WIDTH_KEY)) || 1100))
  const resizeRef = useRef(null)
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

  // Tells the peer you are typing, at most once every 3 seconds. The peer shows "typing…" for a few seconds after the last signal.
  const lastTypingSent = useRef(0)
  const signalTyping = () => {
    if (!selectedPeer || Date.now() - lastTypingSent.current < 3000) return
    lastTypingSent.current = Date.now()
    messagingApi.typing(selected).catch(() => {})
  }

  const loadState = () =>
    messagingApi.state().then((s) => { setState(s); setLoadError(s.error || null) })
      .catch((e) => setLoadError(e.message))

  const loadThreads = () => messagingApi.threads().then((r) => setThreads(r.threads)).catch(() => {})

  const loadThread = (peerId) => {
    if (!peerId) return Promise.resolve()
    return messagingApi.thread(peerId).then((r) => setMessages((prev) => (sameMessages(prev, r.messages) ? prev : r.messages))).catch(() => {})
  }

  useEffect(() => { loadState(); loadThreads() }, [])
  usePollWhenVisible(() => {
    loadState(); loadThreads()
    // Reading the thread again marks messages that arrived while it was open as read, and the sender sees them as seen.
    if (selected) loadThread(selected).then(() => messagingApi.markRead(selected)).catch(() => {})
  }, 3000)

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
    if ((!text && !file) || !selected) return
    const attachment = file
    run(async () => (attachment
      ? messagingApi.sendFile(selected, text, attachment.name, await readBase64(attachment))
      : messagingApi.send(selected, text)), {
      onSuccess: (r) => {
        setDraft('')
        setFile(null)
        if (r?.message?.status === 'failed') toast('Message not delivered', 'error')
        else toast(`Message sent to ${selectedName || 'peer'}`, 'success')
      },
    }).then(() => Promise.all([loadThread(selected), loadThreads()])).catch(() => {})
  }

  const attachFile = (picked) => {
    if (!picked) return
    if (picked.size > MAX_ATTACHMENT_BYTES) { toast('The file is larger than 10 MB', 'error'); return }
    setFile(picked)
  }

  const pickFile = (e) => {
    const picked = e.target.files?.[0]
    e.target.value = ''
    attachFile(picked)
  }

  // Dropping a file on the prompt box attaches it, like the attach button does.
  const dropProps = {
    onDragOver: (e) => { if (!selectedPeer) return; e.preventDefault(); setDragging(true) },
    onDragLeave: (e) => { if (!e.currentTarget.contains(e.relatedTarget)) setDragging(false) },
    onDrop: (e) => {
      setDragging(false)
      if (!selectedPeer) return
      e.preventDefault()
      attachFile(e.dataTransfer.files?.[0])
    },
  }

  const onKey = (e) => {
    if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send() }
  }

  const saveEdit = () => {
    const target = editing
    if (!target) return
    setEditing(null)
    run(() => messagingApi.edit(target.id, target.text.trim()), {
      onSuccess: (r) => {
        if (r?.peerError) toast(`Saved here only: ${r.peerError}`, 'error')
        else toast('Message edited', 'success')
      },
    }).then(() => loadThread(selected)).catch(() => {})
  }

  const deleteMessage = async (m) => {
    if (!(await askConfirm('Delete this message? This cannot be undone.', { action: 'Delete' }))) return
    run(() => messagingApi.remove(m.id), {
      onSuccess: (r) => {
        if (r?.peerError) toast(`Deleted here only: ${r.peerError}`, 'error')
        else toast('Message deleted', 'success')
      },
    }).then(() => Promise.all([loadThread(selected), loadThreads()])).catch(() => {})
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
    <div className="messaging-page" style={{ position: 'relative', width: `min(${pageWidth}px, 100%)`, maxWidth: '100%' }}>
      <PageShell
        title="Messages"
        subtitle="Messages to other Smoke instances on this network."
        status={state ? `You are "${state.self.name}"` : undefined}
        fill
        actions={
          <button className="btn ghost" onClick={() => { loadState(); loadThreads() }} title="Refresh">
            <RefreshCw size={14} />
          </button>
        }
      >

      <div
        title="Drag to resize"
        onPointerDown={(e) => { resizeRef.current = { x: e.clientX, w: pageWidth }; e.currentTarget.setPointerCapture(e.pointerId) }}
        onPointerMove={(e) => { const r = resizeRef.current; if (r) setPageWidth(clampPageWidth(r.w + e.clientX - r.x)) }}
        onPointerUp={() => { if (!resizeRef.current) return; resizeRef.current = null; localStorage.setItem(PAGE_WIDTH_KEY, String(pageWidth)) }}
        onPointerCancel={() => { resizeRef.current = null }}
        style={{ position: 'absolute', right: -10, top: '50%', transform: 'translateY(-50%)', cursor: 'col-resize', color: 'var(--muted, #888)', touchAction: 'none', display: 'flex', alignItems: 'center', padding: 2 }}
      >
        <GripVertical size={16} />
      </div>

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
                  {selectedPeer && (state?.typing ?? []).includes(selected) && <span className="subtitle"> · typing…</span>}
                </div>

                {threadLoading && <Loading label="messages" />}
                <div style={{ flex: 1, minHeight: 0, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 6, paddingRight: 4 }}>
                  {messages.map((m, i) => {
                    const showDay = i === 0 || dayKey(messages[i - 1].utc) !== dayKey(m.utc)
                    const showHour = !showDay && hourKey(messages[i - 1].utc) !== hourKey(m.utc)
                    const status = m.outgoing ? (m.seen && m.status === 'sent' ? STATUS_ICON.seen : STATUS_ICON[m.status]) : null
                    return (
                      <Fragment key={m.id}>
                        {showDay && (
                          <div className="subtitle" style={{ display: 'flex', alignItems: 'center', gap: 10, margin: '8px 0', fontSize: 12 }}>
                            <span style={{ flex: 1, height: 1, background: 'var(--border)' }} />
                            <span>{dayLabel(m.utc)}</span>
                            <span style={{ flex: 1, height: 1, background: 'var(--border)' }} />
                          </div>
                        )}
                        {showHour && (
                          <div className="subtitle" style={{ display: 'flex', alignItems: 'center', gap: 10, margin: '4px 0', fontSize: 11, opacity: 0.7 }}>
                            <span style={{ flex: 1, height: 1, background: 'var(--border)' }} />
                            <span>{hourLabel(m.utc)}</span>
                            <span style={{ flex: 1, height: 1, background: 'var(--border)' }} />
                          </div>
                        )}
                        <div style={{ alignSelf: m.outgoing ? 'flex-end' : 'flex-start', maxWidth: '75%', display: 'flex', flexDirection: 'column', alignItems: m.outgoing ? 'flex-end' : 'flex-start', gap: 2 }}>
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
                            {m.attachmentName && (isImageName(m.attachmentName) ? (
                              <a href={messagingApi.fileUrl(m.id)} target="_blank" rel="noreferrer" style={{ display: 'block' }}>
                                <img src={messagingApi.fileUrl(m.id)} alt={m.attachmentName} style={{ display: 'block', maxWidth: '100%', maxHeight: 240, borderRadius: 6 }} />
                              </a>
                            ) : (
                              <a href={messagingApi.fileUrl(m.id)} download={m.attachmentName} style={{ display: 'flex', alignItems: 'center', gap: 6, color: 'inherit' }}>
                                <Paperclip size={14} />
                                <span>{m.attachmentName}</span>
                                <span className="subtitle" style={{ fontSize: 11 }}>{formatSize(m.attachmentSize)}</span>
                              </a>
                            ))}
                            {editing?.id === m.id ? (
                              <div style={{ display: 'flex', flexDirection: 'column', gap: 6, minWidth: 240 }}>
                                <textarea
                                  autoFocus
                                  value={editing.text}
                                  onChange={(e) => setEditing({ ...editing, text: e.target.value })}
                                  onKeyDown={(e) => {
                                    if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); saveEdit() }
                                    if (e.key === 'Escape') setEditing(null)
                                  }}
                                  rows={2}
                                  maxLength={4000}
                                  style={{ width: '100%', boxSizing: 'border-box', resize: 'vertical', font: 'inherit', lineHeight: '20px', padding: '4px 6px', background: 'transparent', color: 'inherit', border: '1px solid var(--border)', borderRadius: 6 }}
                                />
                                <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 4 }}>
                                  <button className="btn ghost btn-icon btn-sm" onClick={() => setEditing(null)} title="Cancel (Esc)" aria-label="Cancel edit"><X size={12} /></button>
                                  <button className="btn primary btn-icon btn-sm" onClick={saveEdit} disabled={busy || !editing.text.trim() && !m.attachmentName} title="Save (Enter)" aria-label="Save edit"><Check size={12} /></button>
                                </div>
                              </div>
                            ) : (
                              m.text && <div style={{ marginTop: m.attachmentName ? 6 : 0 }}>{m.text}</div>
                            )}
                          </div>
                          <div className="subtitle" style={{ fontSize: 10, opacity: 0.45, display: 'flex', alignItems: 'center', gap: 3, paddingRight: 2 }}>
                            <span>{timeLabel(m.utc)}</span>
                            {m.edited && (
                              <span title="Edited" style={{ display: 'inline-flex' }}>
                                <History size={11} />
                              </span>
                            )}
                            {status && (
                              <span title={status.label} style={{ display: 'inline-flex', color: status.color }}>
                                <status.Icon size={12} />
                              </span>
                            )}
                            {m.outgoing && m.status !== 'sending' && editing?.id !== m.id && (
                              <button onClick={() => setEditing({ id: m.id, text: m.text })} title="Edit message" aria-label="Edit message"
                                      style={{ display: 'inline-flex', background: 'none', border: 'none', padding: 2, color: 'inherit', cursor: 'pointer' }}>
                                <Pencil size={11} />
                              </button>
                            )}
                            {m.status !== 'sending' && (
                              <button onClick={() => deleteMessage(m)} disabled={busy} title="Delete message" aria-label="Delete message"
                                      style={{ display: 'inline-flex', background: 'none', border: 'none', padding: 2, color: 'inherit', cursor: 'pointer' }}>
                                <Trash2 size={11} />
                              </button>
                            )}
                          </div>
                        </div>
                      </Fragment>
                    )
                  })}
                  <div ref={bottomRef} />
                </div>

                <div {...dropProps} style={{ position: 'relative', marginTop: 8, border: `1px solid ${dragging ? 'var(--accent)' : 'var(--border)'}`, borderRadius: 8, background: 'var(--surface)' }}>
                  {file && (
                    <div className="subtitle" style={{ display: 'flex', alignItems: 'center', gap: 6, padding: '8px 12px 0', fontSize: 12 }}>
                      <Paperclip size={13} />
                      <span>{file.name}</span>
                      <span>{formatSize(file.size)}</span>
                      <button className="btn ghost btn-icon btn-sm" onClick={() => setFile(null)} title="Remove attachment" aria-label="Remove attachment">
                        <X size={12} />
                      </button>
                    </div>
                  )}
                  <input ref={fileInputRef} type="file" onChange={pickFile} style={{ display: 'none' }} />
                  <button className="btn ghost btn-icon btn-sm" onClick={() => fileInputRef.current?.click()} disabled={!selectedPeer || busy}
                          title="Attach a file (up to 10 MB)" aria-label="Attach a file"
                          style={{ position: 'absolute', left: 8, bottom: 8 }}>
                    <Paperclip />
                  </button>
                  <textarea
                    ref={inputRef}
                    value={draft}
                    onChange={(e) => { setDraft(e.target.value); signalTyping() }}
                    onKeyDown={onKey}
                    onPaste={(e) => {
                      // A pasted file or image (e.g. a screenshot) becomes the attachment; plain text pastes as usual.
                      const pasted = e.clipboardData?.files?.[0]
                      if (!pasted) return
                      e.preventDefault()
                      attachFile(pasted)
                    }}
                    rows={2}
                    maxLength={4000}
                    placeholder="Type a message. Enter sends, Shift+Enter starts a new line."
                    style={{ display: 'block', width: '100%', boxSizing: 'border-box', resize: 'none', border: 'none', outline: 'none', background: 'transparent', padding: '10px 44px 10px 44px', font: 'inherit', lineHeight: '20px', color: 'inherit' }}
                    disabled={!selectedPeer}
                  />
                  <button className="btn primary btn-icon btn-sm" onClick={send} disabled={busy || (!draft.trim() && !file) || !selectedPeer}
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
      </PageShell>
    </div>
  )
}
