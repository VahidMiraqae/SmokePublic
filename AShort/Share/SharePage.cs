namespace AShort.Share;

/// <summary>
/// The page a LAN visitor opens from a share link. Self-contained (no bundle, no CDN) so the
/// share listener serves nothing but this and the share's own files. It reads the share id from
/// its own URL, so the HTML never changes and can be cached.
/// </summary>
internal static class SharePage
{
    public const string Html = """
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Shared files</title>
<style>
:root {
  color-scheme: light dark;
  --bg:#f6f7f8; --surface:#fff; --border:#e3e5e8; --border-strong:#d1d5db;
  --text:#1f2933; --text-secondary:#6b7280; --accent:#2563eb; --accent-soft:#eef2ff;
  --row-hover:#f3f4f6; --radius:6px; --control-h:34px;
}
@media (prefers-color-scheme: dark) {
  :root {
    --bg:#16181c; --surface:#1e2126; --border:#2b2f36; --border-strong:#3a3f47;
    --text:#e6e8eb; --text-secondary:#9aa1ab; --accent:#4f83f1; --accent-soft:#232a3a;
    --row-hover:#262a31;
  }
}
* { box-sizing: border-box; }
body { margin:0; background:var(--bg); color:var(--text);
  font:14px/1.5 system-ui,-apple-system,"Segoe UI",Roboto,sans-serif; }
a { color:inherit; }
.bar { display:flex; align-items:center; gap:12px; padding:10px 16px;
  background:var(--surface); border-bottom:1px solid var(--border); }
.brand { font-size:12px; letter-spacing:.04em; text-transform:uppercase;
  color:var(--text-secondary); white-space:nowrap; }
.crumbs { display:flex; align-items:center; gap:2px; flex-wrap:wrap; min-width:0;
  font-size:13px; overflow:hidden; }
.crumbs button { border:0; background:none; color:var(--accent); font:inherit;
  padding:2px 6px; border-radius:var(--radius); cursor:pointer; }
.crumbs button:hover { background:var(--accent-soft); }
.crumbs .here { color:var(--text); font-weight:500; padding:2px 6px; }
.crumbs .sep { color:var(--text-secondary); }
main { max-width:860px; margin:0 auto; padding:16px; }
.toolbar { display:flex; gap:8px; align-items:center; margin-bottom:12px; flex-wrap:wrap; }
input[type=search] { flex:1 1 180px; height:var(--control-h); padding:0 10px;
  border:1px solid var(--border-strong); border-radius:var(--radius);
  background:var(--surface); color:var(--text); font:inherit; }
input[type=search]:focus { outline:2px solid var(--accent); outline-offset:-1px; }
.btn { display:inline-flex; align-items:center; gap:6px; height:var(--control-h);
  padding:0 12px; border:1px solid var(--border-strong); border-radius:var(--radius);
  background:var(--surface); color:var(--text); font:inherit; cursor:pointer;
  text-decoration:none; white-space:nowrap; }
.btn:hover { background:var(--row-hover); }
.btn svg { width:15px; height:15px; }
.list { list-style:none; margin:0; padding:0; border:1px solid var(--border);
  border-radius:var(--radius); background:var(--surface); overflow:hidden; }
.row { display:flex; align-items:center; gap:10px; padding:8px 12px;
  border-bottom:1px solid var(--border); }
.row:last-child { border-bottom:0; }
.row:hover { background:var(--row-hover); }
.icon { width:16px; height:16px; flex:0 0 auto; color:var(--text-secondary); }
.name { flex:1 1 auto; min-width:0; overflow:hidden; text-overflow:ellipsis;
  white-space:nowrap; cursor:pointer; color:var(--text); text-decoration:none; }
.name:hover { color:var(--accent); }
.meta { flex:0 0 auto; color:var(--text-secondary); font-size:12px;
  font-variant-numeric:tabular-nums; white-space:nowrap; }
.dl { flex:0 0 auto; border:0; background:none; color:var(--text-secondary);
  cursor:pointer; padding:4px; border-radius:var(--radius); display:inline-flex; }
.dl:hover { background:var(--accent-soft); color:var(--accent); }
.dl svg { width:15px; height:15px; }
.note { color:var(--text-secondary); font-size:13px; padding:14px 2px; }
.up { color:var(--accent); cursor:pointer; }
@media (max-width:560px) { .meta.date { display:none; } main { padding:12px; } }

/* Viewer: opens over the list for previews. Media, PDFs and text are read from this same origin. */
.viewer { position:fixed; inset:0; z-index:50; display:flex; flex-direction:column;
  background:rgba(12,14,18,.94); color:#e6e8eb; }
.viewer[hidden] { display:none; }
.viewer-bar { display:flex; align-items:center; gap:6px; padding:8px 12px; background:rgba(0,0,0,.35); }
.viewer-title { flex:1 1 auto; min-width:0; display:flex; flex-direction:column; }
.viewer-name, .viewer-meta { overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
.viewer-name { font-weight:500; }
.viewer-meta { font-size:12px; color:#9aa1ab; }
.vbtn { flex:0 0 auto; display:inline-flex; align-items:center; justify-content:center; width:34px; height:34px;
  border:0; border-radius:var(--radius); background:transparent; color:inherit; cursor:pointer; text-decoration:none; }
.vbtn:hover:not(:disabled) { background:rgba(255,255,255,.12); }
.vbtn:disabled { opacity:.35; cursor:default; }
.vbtn svg { width:18px; height:18px; }
.viewer-body { flex:1 1 auto; min-height:0; display:flex; flex-direction:column; align-items:center;
  justify-content:center; gap:10px; padding:12px; box-sizing:border-box; }
.viewer-body.pdf { padding:0; }
.v-img { max-width:100%; max-height:100%; object-fit:contain; }
.v-video { max-width:100%; max-height:100%; }
.v-frame { flex:1 1 auto; width:100%; min-height:0; border:0; background:#fff; }
.v-audio { width:min(520px,100%); box-sizing:border-box; padding:24px; border-radius:10px; background:#1e2126; text-align:center; }
.v-audio-name { margin-bottom:14px; overflow-wrap:anywhere; }
.v-audio audio { width:100%; }
.v-text { flex:1 1 auto; min-height:0; width:100%; margin:0; padding:14px; box-sizing:border-box; overflow:auto;
  white-space:pre-wrap; overflow-wrap:anywhere; font:13px/1.5 ui-monospace,Consolas,monospace;
  background:#111418; color:#e6e8eb; border-radius:8px; }
.v-note { margin:0; color:#9aa1ab; font-size:14px; text-align:center; }
body.viewing { overflow:hidden; }
@media (max-width:560px) { .viewer-bar { padding:6px 8px; } }
</style>
</head>
<body>
<div class="bar">
  <span class="brand" id="brand">AShort</span>
  <nav class="crumbs" id="crumbs"></nav>
</div>
<main>
  <div class="toolbar">
    <input type="search" id="filter" placeholder="Filter this folder" autocomplete="off" spellcheck="false">
    <a class="btn" id="zip" hidden title="Download this folder as a zip">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>
      Download folder
    </a>
  </div>
  <ul class="list" id="list"></ul>
  <p class="note" id="note" hidden></p>
</main>

<div class="viewer" id="viewer" role="dialog" aria-modal="true" aria-label="File preview" hidden>
  <div class="viewer-bar">
    <button class="vbtn" id="v-prev" type="button" title="Previous file (Left arrow)" aria-label="Previous file">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="15 18 9 12 15 6"/></svg>
    </button>
    <button class="vbtn" id="v-next" type="button" title="Next file (Right arrow)" aria-label="Next file">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="9 18 15 12 9 6"/></svg>
    </button>
    <div class="viewer-title"><span class="viewer-name" id="v-name"></span><span class="viewer-meta" id="v-meta"></span></div>
    <a class="vbtn" id="v-download" title="Download" aria-label="Download">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>
    </a>
    <button class="vbtn" id="v-close" type="button" title="Close (Esc)" aria-label="Close">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><line x1="18" y1="6" x2="6" y2="18"/><line x1="6" y1="6" x2="18" y2="18"/></svg>
    </button>
  </div>
  <div class="viewer-body" id="v-body"></div>
</div>

<script>
const FOLDER_SVG = '<svg class="icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"/></svg>'
const FILE_SVG = '<svg class="icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><polyline points="14 2 14 8 20 8"/></svg>'
const DL_SVG = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>'

const list = document.getElementById('list')
const crumbs = document.getElementById('crumbs')
const note = document.getElementById('note')
const filter = document.getElementById('filter')
const zipBtn = document.getElementById('zip')
const viewer = document.getElementById('viewer')
const vBody = document.getElementById('v-body')
const vName = document.getElementById('v-name')
const vMeta = document.getElementById('v-meta')
const vPrev = document.getElementById('v-prev')
const vNext = document.getElementById('v-next')
const vDownload = document.getElementById('v-download')
const vClose = document.getElementById('v-close')

const id = decodeURIComponent(location.pathname.split('/')[2] || '')
let path = new URLSearchParams(location.search).get('path') || ''
let entries = []
let shownFiles = []      // the files the list shows, in order: what the viewer steps through
let shareName = 'Shared files'
let viewIndex = -1
let viewToken = 0        // changes whenever the viewer moves on or closes, so late loads are ignored
let viewReturn = null    // the element that had focus before the viewer opened
const TEXT_LIMIT = 512 * 1024

// What the viewer shows inline. Anything else gets a check for text, then a "no preview" note.
const KINDS = [
  ['image', /\.(png|jpe?g|gif|webp|bmp)$/i],
  ['video', /\.(mp4|webm|ogv|m4v|mov)$/i],
  ['audio', /\.(mp3|wav|ogg|oga|opus|m4a|aac|flac)$/i],
  ['pdf', /\.pdf$/i],
  ['text', /\.(txt|md|markdown|log|csv|tsv|json|xml|ya?ml|ini|cfg|conf|toml|srt|vtt|html?|css|js|jsx|ts|tsx|cs|java|kt|go|rs|py|rb|php|c|h|cpp|hpp|sql|sh|ps1|psm1|bat|cmd|properties)$/i],
]
function kindOf(name) {
  const hit = KINDS.find(([, re]) => re.test(name))
  return hit ? hit[0] : 'other'
}

const api = (p) => '/s/' + encodeURIComponent(id) + '/api/' + p

function esc(s) {
  return String(s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]))
}
function size(n) {
  if (!n && n !== 0) return ''
  const u = ['B', 'KB', 'MB', 'GB', 'TB']
  let i = 0
  while (n >= 1024 && i < u.length - 1) { n /= 1024; i++ }
  return (i === 0 ? n : n.toFixed(n >= 10 ? 0 : 1)) + ' ' + u[i]
}
function when(iso) {
  const d = new Date(iso)
  if (isNaN(d)) return ''
  const sameYear = d.getFullYear() === new Date().getFullYear()
  return d.toLocaleDateString(undefined, sameYear ? { month: 'short', day: 'numeric' } : { year: 'numeric', month: 'short', day: 'numeric' }) +
    ' ' + d.toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' })
}
function fileUrl(p, inline) {
  return api('file') + '?path=' + encodeURIComponent(p) + (inline ? '&inline=1' : '')
}

function renderCrumbs() {
  const parts = path ? path.split('/') : []
  let out = '<button data-p="">' + esc(shareName) + '</button>'
  parts.forEach((part, i) => {
    const sub = parts.slice(0, i + 1).join('/')
    out += '<span class="sep">/</span>'
    out += (i === parts.length - 1)
      ? '<span class="here">' + esc(part) + '</span>'
      : '<button data-p="' + esc(sub) + '">' + esc(part) + '</button>'
  })
  crumbs.innerHTML = out
  document.title = (parts.length ? parts[parts.length - 1] : shareName) + ' - AShort'
  zipBtn.hidden = parts.length === 0
  zipBtn.href = api('zip') + '?path=' + encodeURIComponent(path)
}

function render() {
  const q = filter.value.trim().toLowerCase()
  const shown = q ? entries.filter((e) => e.name.toLowerCase().includes(q)) : entries
  shownFiles = shown.filter((e) => !e.isDir)
  list.innerHTML = shown.map((e) => {
    const nameAttr = esc(e.name)
    const pathAttr = esc(e.path)
    return '<li class="row">' +
      (e.isDir ? FOLDER_SVG : FILE_SVG) +
      (e.isDir
        ? '<a class="name" href="?path=' + encodeURIComponent(e.path) + '" data-dir="' + pathAttr + '">' + nameAttr + '</a>'
        : '<a class="name" href="' + esc(fileUrl(e.path, true)) + '" data-file="' + pathAttr + '">' + nameAttr + '</a>') +
      '<span class="meta date">' + when(e.modifiedUtc) + '</span>' +
      '<span class="meta">' + (e.isDir ? '' : size(e.size)) + '</span>' +
      (e.isDir
        ? '<a class="dl" href="' + esc(api('zip') + '?path=' + encodeURIComponent(e.path)) + '" title="Download folder" aria-label="Download folder">' + DL_SVG + '</a>'
        : '<a class="dl" href="' + esc(fileUrl(e.path, false)) + '" title="Download" aria-label="Download">' + DL_SVG + '</a>') +
      '</li>'
  }).join('')
  note.hidden = shown.length !== 0
  note.textContent = entries.length === 0
    ? 'This folder is empty.'
    : (q ? 'Nothing here matches "' + q + '".' : '')
}

async function load() {
  renderCrumbs()
  try {
    const res = await fetch(api('list') + '?path=' + encodeURIComponent(path), { credentials: 'same-origin' })
    const body = await res.json().catch(() => ({}))
    if (!res.ok) {
      list.innerHTML = ''
      note.hidden = false
      note.textContent = body.error || 'Could not load this folder.'
      return
    }
    shareName = body.name || shareName
    document.getElementById('brand').textContent = shareName
    entries = body.entries || []
    render()
  } catch (err) {
    list.innerHTML = ''
    note.hidden = false
    note.textContent = 'Connection lost.'
  }
}

function go(p, push) {
  path = p
  const url = location.pathname + (p ? '?path=' + encodeURIComponent(p) : '')
  if (push) history.pushState({ path: p }, '', url)
  filter.value = ''
  load()
}

// --- Viewer ----------------------------------------------------------------

function message(text) {
  const p = document.createElement('p')
  p.className = 'v-note'
  p.textContent = text
  return p
}

function openViewer(p) {
  const at = shownFiles.findIndex((e) => e.path === p)
  if (at < 0) return
  viewReturn = document.activeElement
  viewer.hidden = false
  document.body.classList.add('viewing')
  show(at)
  vClose.focus()
}

function show(at) {
  viewIndex = at
  const e = shownFiles[at]
  const token = ++viewToken
  vName.textContent = e.name
  vName.title = e.name
  vMeta.textContent = [size(e.size), (at + 1) + ' of ' + shownFiles.length].filter(Boolean).join(' - ')
  vDownload.href = fileUrl(e.path, false)
  vPrev.disabled = at === 0
  vNext.disabled = at === shownFiles.length - 1
  vBody.className = 'viewer-body'
  vBody.replaceChildren(message('Loading...'))
  const url = fileUrl(e.path, true)
  const kind = kindOf(e.name)
  if (kind === 'image') showImage(url, e.name, token)
  else if (kind === 'video' || kind === 'audio') showMedia(kind, url, e.name, token)
  else if (kind === 'pdf') showPdf(url)
  else showText(url, token)
}

function showImage(url, name, token) {
  const img = new Image()
  img.className = 'v-img'
  img.alt = name
  img.onload = () => { if (token === viewToken) vBody.replaceChildren(img) }
  img.onerror = () => { if (token === viewToken) vBody.replaceChildren(message('This image cannot be shown here. Download it to open it.')) }
  img.src = url
}

function showMedia(kind, url, name, token) {
  const el = document.createElement(kind)
  el.controls = true
  el.preload = 'metadata'
  el.onerror = () => { if (token === viewToken) vBody.replaceChildren(message('This browser cannot play this file. Download it to open it.')) }
  if (kind === 'video') {
    el.className = 'v-video'
    vBody.replaceChildren(el)
  } else {
    const card = document.createElement('div')
    card.className = 'v-audio'
    const label = document.createElement('div')
    label.className = 'v-audio-name'
    label.textContent = name
    card.append(label, el)
    vBody.replaceChildren(card)
  }
  el.src = url
}

function showPdf(url) {
  vBody.className = 'viewer-body pdf'
  const frame = document.createElement('iframe')
  frame.className = 'v-frame'
  frame.title = 'PDF preview'
  frame.src = url
  vBody.replaceChildren(frame)
}

// Text is read in pieces (the first TEXT_LIMIT bytes), so a large log does not stall the viewer.
// A file with a NUL byte in it is not text, whatever its name says, and gets the "no preview" note.
async function showText(url, token) {
  try {
    const res = await fetch(url, { credentials: 'same-origin', headers: { Range: 'bytes=0-' + (TEXT_LIMIT - 1) } })
    if (!res.ok && res.status !== 206) throw new Error('HTTP ' + res.status)
    const total = Number((res.headers.get('Content-Range') || '').split('/')[1]) || 0
    const bytes = new Uint8Array(await res.arrayBuffer())
    if (token !== viewToken) return
    if (bytes.includes(0)) {
      vBody.replaceChildren(message('No preview for this type of file. Download it to open it.'))
      return
    }
    const pre = document.createElement('pre')
    pre.className = 'v-text'
    pre.textContent = new TextDecoder().decode(bytes)
    const parts = [pre]
    if (total > bytes.length) parts.push(message('Showing the first ' + size(bytes.length) + ' of ' + size(total) + '. Download the file for the rest.'))
    vBody.replaceChildren(...parts)
  } catch {
    if (token === viewToken) vBody.replaceChildren(message('This file could not be loaded. Download it instead.'))
  }
}

function closeViewer() {
  viewToken++
  viewer.hidden = true
  vBody.replaceChildren()   // removing a playing media element stops it
  document.body.classList.remove('viewing')
  if (viewReturn && viewReturn.focus) viewReturn.focus()
  viewReturn = null
}

function step(delta) {
  const at = viewIndex + delta
  if (at >= 0 && at < shownFiles.length) show(at)
}

// --- Events ------------------------------------------------------------------

crumbs.addEventListener('click', (ev) => {
  const btn = ev.target.closest('button[data-p]')
  if (btn) go(btn.dataset.p, true)
})

list.addEventListener('click', (ev) => {
  const dir = ev.target.closest('[data-dir]')
  if (dir) {
    ev.preventDefault()
    go(dir.dataset.dir, true)
    return
  }
  const file = ev.target.closest('[data-file]')
  // A plain click previews the file here; with a modifier the link's own behaviour (a new tab) is kept.
  if (file && !ev.ctrlKey && !ev.metaKey && !ev.shiftKey && !ev.altKey) {
    ev.preventDefault()
    openViewer(file.dataset.file)
  }
})

vClose.addEventListener('click', closeViewer)
vPrev.addEventListener('click', () => step(-1))
vNext.addEventListener('click', () => step(1))
// A click on the dark surround, not on the file or its controls, closes the viewer.
viewer.addEventListener('click', (ev) => { if (ev.target === viewer || ev.target === vBody) closeViewer() })

window.addEventListener('popstate', () => {
  go(new URLSearchParams(location.search).get('path') || '', false)
})

filter.addEventListener('input', render)

const MEDIA_TAGS = ['VIDEO', 'AUDIO', 'INPUT']
document.addEventListener('keydown', (ev) => {
  if (!viewer.hidden) {
    if (ev.key === 'Escape') { ev.preventDefault(); closeViewer() }
    else if ((ev.key === 'ArrowLeft' || ev.key === 'ArrowRight') && !MEDIA_TAGS.includes(document.activeElement?.tagName)) {
      ev.preventDefault()
      step(ev.key === 'ArrowLeft' ? -1 : 1)
    }
    return
  }
  if (ev.key === '/' && document.activeElement !== filter) { ev.preventDefault(); filter.focus() }
})

fetch(api('meta'), { credentials: 'same-origin' })
  .then((r) => (r.ok ? r.json() : null))
  .then((m) => {
    if (!m || !m.name) return
    shareName = m.name
    document.getElementById('brand').textContent = shareName
    renderCrumbs()
  })
  .catch(() => {})

load()
</script>
</body>
</html>
""";
}
