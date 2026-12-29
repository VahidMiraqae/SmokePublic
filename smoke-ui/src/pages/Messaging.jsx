import { Fragment, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { Send, RefreshCw, Check, CheckCheck, Clock, AlertCircle, ArrowLeft, MessageSquare, Paperclip, X, Pencil, Trash2, History } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import EmptyState from '../components/EmptyState.jsx'
import Loading from '../components/Loading.jsx'
import ErrorText from '../components/ErrorText.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { messagingApi } from '../api.js'
import { askConfirm } from '../lib/confirm.js'
import { clickable } from '../lib/clickable.js'
import { usePrompt } from '../components/PromptDialog.jsx'

// Plain text messages between Smoke instances on the same network. Peers find each other by UDP
// announce; messages travel over the peer listener on port 5255. Only text for now.

// Outgoing status shown as an icon; the label becomes the tooltip.
const STATUS_ICON = {
  sending: { Icon: Clock, label: 'Sending' },
  sent: { Icon: Check, label: 'Sent' },
  seen: { Icon: CheckCheck, label: 'Seen', color: 'var(--accent)' },
  failed: { Icon: AlertCircle, label: 'Not delivered', color: 'var(--danger)' },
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
  const prompt = usePrompt()
  const [file, setFile] = useState(null)
  const [dragging, setDragging] = useState(false)
  const [editing, setEditing] = useState(null) // { id, text } of the bubble being edited
  const fileInputRef = useRef(null)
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

  // The other machines show this name; it is up to 40 characters long.
  const rename = async () => {
    const name = (await prompt('Name', 'Your name for others', { action: 'Rename', initial: state.self.name }))?.trim().slice(0, 40)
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

  const peopleList = (
    <nav className="chat-people" aria-label="People">
      <div className="chat-people-list">
        {people.length === 0 && <div className="chat-none">No one else is here yet. Start Smoke on another computer in this network.</div>}
        {people.map((p) => (
          <div key={p.peerId} className={`line clickable${selected === p.peerId ? ' selected' : ''}${p.online ? '' : ' offline'}`}
            aria-current={selected === p.peerId || undefined} {...clickable(() => setSelected(p.peerId))}>
            <span className="chat-dot" title={p.online ? 'Online' : 'Offline'} />
            <div className="row-text"><div>{p.peerName}</div></div>
            {p.unread ? <span className="count-badge">{p.unread}</span> : null}
          </div>
        ))}
      </div>
      <button className="chat-me" onClick={rename} title="Change your name">
        <span className="row-text"><span className="block">You are <strong>{state?.self.name}</strong></span></span><Pencil />
      </button>
    </nav>
  )

  const separator = (label, small) => <div className={`chat-sep${small ? ' small' : ''}`}><span>{label}</span></div>

  const bubble = (m) => {
    const status = m.outgoing ? (m.seen && m.status === 'sent' ? STATUS_ICON.seen : STATUS_ICON[m.status]) : null
    return (
      <div className={`chat-message${m.outgoing ? ' mine' : ''}`}>
        <div className="chat-bubble" title={m.error || undefined}>
          {m.attachmentName && (isImageName(m.attachmentName) ? (
            <a href={messagingApi.fileUrl(m.id)} target="_blank" rel="noreferrer">
              <img src={messagingApi.fileUrl(m.id)} alt={m.attachmentName} />
            </a>
          ) : (
            <a className="chat-file" href={messagingApi.fileUrl(m.id)} download={m.attachmentName}>
              <Paperclip /><span>{m.attachmentName}</span><small>{formatSize(m.attachmentSize)}</small>
            </a>
          ))}
          {editing?.id === m.id ? (
            <div className="chat-edit">
              <textarea
                autoFocus
                aria-label="Message"
                value={editing.text}
                onChange={(e) => setEditing({ ...editing, text: e.target.value })}
                onKeyDown={(e) => {
                  if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); saveEdit() }
                  if (e.key === 'Escape') setEditing(null)
                }}
                rows={2}
                maxLength={4000}
              />
              <button className="btn btn-ghost btn-icon btn-sm" onClick={() => setEditing(null)} title="Cancel (Esc)" aria-label="Cancel edit"><X /></button>
              <button className="btn btn-primary btn-icon btn-sm" onClick={saveEdit} disabled={busy || (!editing.text.trim() && !m.attachmentName)} title="Save (Enter)" aria-label="Save edit"><Check /></button>
            </div>
          ) : m.text && <div>{m.text}</div>}
        </div>
        <div className="chat-meta">
          <span className="chat-tools">
            {m.outgoing && m.status !== 'sending' && editing?.id !== m.id && (
              <button onClick={() => setEditing({ id: m.id, text: m.text })} title="Edit message" aria-label="Edit message"><Pencil /></button>
            )}
            {m.status !== 'sending' && (
              <button onClick={() => deleteMessage(m)} disabled={busy} title="Delete message" aria-label="Delete message"><Trash2 /></button>
            )}
          </span>
          <span>{timeLabel(m.utc)}</span>
          {m.edited && <span title="Edited"><History aria-label="Edited" /></span>}
          {status && <span title={status.label} style={{ color: status.color }}><status.Icon aria-label={status.label} /></span>}
        </div>
      </div>
    )
  }

  return (
    <PageShell
      title="Messages"
      subtitle="Messages and files to other Smoke computers in this network."
      fill
      actions={
        <button className="btn btn-ghost btn-icon" onClick={() => { loadState(); loadThreads() }} title="Refresh" aria-label="Refresh"><RefreshCw /></button>
      }
    >
      <ErrorText message={loadError} className="mb-8" />
      {!state && !loadError && <Loading label="messages" />}

      {state && (
        <div className="chat-frame">
          <div className={`chat${selected ? ' open' : ''}`}>
            {peopleList}
            <section className="chat-thread">
              {!selected && <EmptyState icon={MessageSquare} title="Choose a person" />}
              {selected && (
                <>
                  <header className="chat-head">
                    <button className="btn btn-ghost btn-icon btn-sm chat-back" onClick={() => setSelected(null)} title="People" aria-label="People"><ArrowLeft /></button>
                    <strong>{selectedName}</strong>
                    {!selectedPeer && <span className="text-warning">Offline, messages cannot be sent</span>}
                    {selectedPeer && (state.typing ?? []).includes(selected) && <span className="text-secondary">typing…</span>}
                  </header>

                  <div className="chat-messages">
                    {threadLoading && <Loading label="messages" />}
                    {messages.map((m, i) => {
                      const showDay = i === 0 || dayKey(messages[i - 1].utc) !== dayKey(m.utc)
                      const showHour = !showDay && hourKey(messages[i - 1].utc) !== hourKey(m.utc)
                      return (
                        <Fragment key={m.id}>
                          {showDay && separator(dayLabel(m.utc))}
                          {showHour && separator(hourLabel(m.utc), true)}
                          {bubble(m)}
                        </Fragment>
                      )
                    })}
                    <div ref={bottomRef} />
                  </div>

                  <div {...dropProps} className={`chat-compose${dragging ? ' dragging' : ''}`}>
                    {file && (
                      <div className="chat-attached">
                        <Paperclip /><span>{file.name}</span><small>{formatSize(file.size)}</small>
                        <button className="btn btn-ghost btn-icon btn-sm" onClick={() => setFile(null)} title="Remove attachment" aria-label="Remove attachment"><X /></button>
                      </div>
                    )}
                    <input ref={fileInputRef} type="file" onChange={pickFile} hidden />
                    <button className="btn btn-ghost btn-icon btn-sm" onClick={() => fileInputRef.current?.click()} disabled={!selectedPeer || busy}
                      title="Attach a file (up to 10 MB)" aria-label="Attach a file"><Paperclip /></button>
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
                      rows={1}
                      maxLength={4000}
                      placeholder="Message"
                      aria-label="Message"
                      title="Enter sends, Shift+Enter starts a new line"
                      disabled={!selectedPeer}
                    />
                    <button className="btn btn-primary btn-icon btn-sm" onClick={send} disabled={busy || (!draft.trim() && !file) || !selectedPeer}
                      title="Send (Enter)" aria-label="Send"><Send /></button>
                  </div>
                </>
              )}
            </section>
          </div>
        </div>
      )}
    </PageShell>
  )
}
