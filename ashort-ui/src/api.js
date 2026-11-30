// Two backends, both served by the AShort host (port 5253):
//  - Automation: jobs, sessions, settings, cron (/api/v1, runs inside AShort)
//  - AShort:     native host API (/api)
//
// In production the app is served BY AShort, so both are same-origin. In dev,
// Vite proxies /api -> 5253 and /ashort -> 5253.

const IS_DEV = import.meta.env.DEV

export const backends = {
  manager: {
    name: 'Automation Manager',
    base: '/api/v1',
    tokenKey: 'automationToken',
  },
  ashort: {
    name: 'AShort',
    base: IS_DEV ? '/ashort' : '',
    tokenKey: 'ashortToken',
  },
}

// Absolute base URL for a backend, for window.open (downloads) that bypass fetch.
export function absoluteUrl(backend, path) {
  return `${backend.base}${path}`
}

function getToken(backend) {
  try {
    return localStorage.getItem(backend.tokenKey) || null
  } catch {
    return null
  }
}

async function request(backend, url, options = {}) {
  const { withTag, ...init } = options
  const token = getToken(backend)
  const headers = {
    // Only advertise a JSON body when there is one. Sending this header on a
    // GET forces a CORS preflight for every cross-origin manager call.
    ...(options.body ? { 'Content-Type': 'application/json' } : {}),
    ...(token ? { Authorization: `Bearer ${token}` } : {}),
    ...options.headers,
  }

  const res = await fetch(`${backend.base}${url}`, { ...init, headers })

  if (!res.ok) {
    const err = await res.json().catch(() => ({ error: { message: res.statusText } }))
    const error = new Error(err.error?.message || res.statusText)
    error.status = res.status
    throw error
  }
  if (res.status === 204) return null
  const body = await res.json()
  return withTag ? { value: body, tag: res.headers.get('ETag') } : body
}

// --- Automation Manager client ---
export const managerApi = {
  // Jobs
  getJobs: () => request(backends.manager, '/jobs'),
  getJob: (id) => request(backends.manager, `/jobs/${id}`),
  createJob: (job) => request(backends.manager, '/jobs', { method: 'POST', body: JSON.stringify(job) }),
  updateJob: (id, job) => request(backends.manager, `/jobs/${id}`, { method: 'PUT', body: JSON.stringify(job) }),
  deleteJob: (id) => request(backends.manager, `/jobs/${id}`, { method: 'DELETE' }),
  enableJob: (id) => request(backends.manager, `/jobs/${id}/enable`, { method: 'POST' }),
  disableJob: (id) => request(backends.manager, `/jobs/${id}/disable`, { method: 'POST' }),
  runJob: (id) => request(backends.manager, `/jobs/${id}/run`, { method: 'POST' }),

  // Sessions
  getSessions: (params = {}) => {
    const qs = new URLSearchParams(params).toString()
    return request(backends.manager, `/sessions${qs ? `?${qs}` : ''}`)
  },
  getSession: (id) => request(backends.manager, `/sessions/${id}`),
  getSessionProgress: (id) => request(backends.manager, `/sessions/${id}/progress`),
  deleteSessions: (olderThan) => request(backends.manager, `/sessions?olderThan=${olderThan}`, { method: 'DELETE' }),

  // Export/Import
  exportJob: (id) => request(backends.manager, `/jobs/${id}/export`),
  importJob: (job) => request(backends.manager, '/jobs/import', { method: 'POST', body: JSON.stringify(job) }),

  // Settings
  getSettings: () => request(backends.manager, '/settings'),
  updateSettings: (settings) => request(backends.manager, '/settings', { method: 'PUT', body: JSON.stringify(settings) }),

  // Cron preview
  cronPreview: (expression, count = 10) =>
    request(backends.manager, `/utils/cron-preview?expression=${encodeURIComponent(expression)}&count=${count}`),
}

// --- AShort client ---
export const ashortApi = {
  ping: () => request(backends.ashort, '/api/ping'),
  getInfo: () => request(backends.ashort, '/api/info'),
  showToast: (title, body) =>
    request(backends.ashort, '/toast', { method: 'POST', body: JSON.stringify({ title, body }) }),
  getToastMessage: (messageId) => request(backends.ashort, `/api/toast/messages/${messageId}`),
  postTopbar: (text, level = 'info') =>
    request(backends.ashort, '/api/topbar', { method: 'POST', body: JSON.stringify({ text, level }) }),
}

// --- Hoster client (runs on the AShort backend) ---
export const hosterApi = {
  getState: () => request(backends.ashort, '/api/hoster/state'),
  setHostRoot: (path) =>
    request(backends.ashort, '/api/hoster/host-root', { method: 'PUT', body: JSON.stringify({ path }) }),
  setProjectDirectory: (path) =>
    request(backends.ashort, '/api/hoster/project-directory', { method: 'PUT', body: JSON.stringify({ path }) }),
  addPort: (port, projectDirectory = '') =>
    request(backends.ashort, '/api/hoster/ports', { method: 'POST', body: JSON.stringify({ port, projectDirectory }) }),
  setPortProjectDirectory: (port, projectDirectory) =>
    request(backends.ashort, `/api/hoster/ports/${port}/project-directory`, { method: 'PUT', body: JSON.stringify({ projectDirectory }) }),
  start: (port, { publish = false } = {}) =>
    request(backends.ashort, `/api/hoster/ports/${port}/start?publish=${publish}`, { method: 'POST' }),
  stop: (port) => request(backends.ashort, `/api/hoster/ports/${port}/stop`, { method: 'POST' }),
  deletePort: (port) => request(backends.ashort, `/api/hoster/ports/${port}`, { method: 'DELETE' }),
  getLog: (port) => request(backends.ashort, `/api/hoster/ports/${port}/log`),
  browse: (path) =>
    request(backends.ashort, `/api/hoster/fs${path ? `?path=${encodeURIComponent(path)}` : ''}`),
}

// --- Turns client (runs on the AShort backend) ---
export const turnsApi = {
  getState: () => request(backends.ashort, '/api/turns/state'),
  addPerson: (name) =>
    request(backends.ashort, '/api/turns/people', { method: 'POST', body: JSON.stringify({ name }) }),
  deletePerson: (id) => request(backends.ashort, `/api/turns/people/${id}`, { method: 'DELETE' }),
  createRotation: (input) =>
    request(backends.ashort, '/api/turns/rotations', { method: 'POST', body: JSON.stringify(input) }),
  updateRotation: (id, input) =>
    request(backends.ashort, `/api/turns/rotations/${id}`, { method: 'PUT', body: JSON.stringify(input) }),
  deleteRotation: (id) => request(backends.ashort, `/api/turns/rotations/${id}`, { method: 'DELETE' }),
  pause: (id) => request(backends.ashort, `/api/turns/rotations/${id}/pause`, { method: 'POST' }),
  resume: (id) => request(backends.ashort, `/api/turns/rotations/${id}/resume`, { method: 'POST' }),
  done: (id, note) =>
    request(backends.ashort, `/api/turns/rotations/${id}/done`, { method: 'POST', body: JSON.stringify({ note: note || null }) }),
  skip: (id, note) =>
    request(backends.ashort, `/api/turns/rotations/${id}/skip`, { method: 'POST', body: JSON.stringify({ note: note || null }) }),
  getHistory: (id, skip = 0, count = 20) =>
    request(backends.ashort, `/api/turns/rotations/${id}/history?skip=${skip}&count=${count}`),
}

// --- Start at sign-in (per-user Run key) ---
export const startupApi = {
  getStartup: () => request(backends.ashort, '/api/startup'),
  setStartup: (enabled) =>
    request(backends.ashort, '/api/startup', { method: 'PUT', body: JSON.stringify({ enabled }) }),
}

// --- SMTP tester (runs on the AShort backend) ---
export const smtpApi = {
  test: (options) =>
    request(backends.ashort, '/api/smtp/test', { method: 'POST', body: JSON.stringify(options) }),
}

// --- Shortcuts (runs on the AShort backend) ---
export const notesApi = {
  list: () => request(backends.ashort, '/api/notes'),
  add: (n) => request(backends.ashort, '/api/notes', { method: 'POST', body: JSON.stringify(n) }),
  update: (id, n) =>
    request(backends.ashort, `/api/notes/${id}`, { method: 'PUT', body: JSON.stringify(n) }),
  remove: (id) => request(backends.ashort, `/api/notes/${id}`, { method: 'DELETE' }),
}

export const timeTrackerApi = {
  status: () => request(backends.ashort, '/api/timetracker/status'),
}

export const dataApi = {
  getAll: () => request(backends.ashort, '/api/data'),
  // Value plus the version tag to pass back to putIfMatch.
  getVersioned: (key) => request(backends.ashort, `/api/data/${encodeURIComponent(key)}`, { withTag: true }),
  put: (key, value) => request(backends.ashort, `/api/data/${encodeURIComponent(key)}`, { method: 'PUT', body: JSON.stringify(value) }),
  // Saves and returns the new version tag. With a tag, the save is refused (412) if the stored value changed since the tag was read.
  putVersioned: (key, value, tag, options = {}) => request(backends.ashort, `/api/data/${encodeURIComponent(key)}`, {
    method: 'PUT', body: JSON.stringify(value), withTag: true, ...options, headers: tag ? { 'If-Match': tag } : {},
  }),
  // Fails with status 412 if the saved value changed since the tag was read.
  putIfMatch: (key, value, tag) =>
    request(backends.ashort, `/api/data/${encodeURIComponent(key)}`, { method: 'PUT', body: JSON.stringify(value), headers: { 'If-Match': tag } }),
  importBackup: (file) => request(backends.ashort, '/api/backup/import', { method: 'POST', body: JSON.stringify(file) }),
}

export const notificationsApi = {
  list: () => request(backends.ashort, '/api/notifications'),
  remove: (id) => request(backends.ashort, `/api/notifications/${id}`, { method: 'DELETE' }),
  clear: () => request(backends.ashort, '/api/notifications', { method: 'DELETE' }),
}

export const clipboardApi = {
  list: () => request(backends.ashort, '/api/clipboard'),
  pin: (id) => request(backends.ashort, `/api/clipboard/${id}/pin`, { method: 'POST' }),
  remove: (id) => request(backends.ashort, `/api/clipboard/${id}`, { method: 'DELETE' }),
  clear: () => request(backends.ashort, '/api/clipboard', { method: 'DELETE' }),
  pause: (paused) => request(backends.ashort, `/api/clipboard/paused/${paused}`, { method: 'POST' }),
}

export const vaultApi = {
  list: () => request(backends.ashort, '/api/vault'),
  add: (v) => request(backends.ashort, '/api/vault', { method: 'POST', body: JSON.stringify(v) }),
  update: (id, v) => request(backends.ashort, `/api/vault/${id}`, { method: 'PUT', body: JSON.stringify(v) }),
  secret: (id) => request(backends.ashort, `/api/vault/${id}/secret`),
  copy: (id) => request(backends.ashort, `/api/vault/${id}/copy`, { method: 'POST' }),
  remove: (id) => request(backends.ashort, `/api/vault/${id}`, { method: 'DELETE' }),
}

export const httpApi = {
  send: (r) => request(backends.ashort, '/api/http/send', { method: 'POST', body: JSON.stringify(r) }),
}

export const shortcutsApi = {
  list: () => request(backends.ashort, '/api/shortcuts'),
  add: (s) => request(backends.ashort, '/api/shortcuts', { method: 'POST', body: JSON.stringify(s) }),
  update: (id, s) =>
    request(backends.ashort, `/api/shortcuts/${id}`, { method: 'PUT', body: JSON.stringify(s) }),
  remove: (id) => request(backends.ashort, `/api/shortcuts/${id}`, { method: 'DELETE' }),
  run: (id) => request(backends.ashort, `/api/shortcuts/${id}/run`, { method: 'POST' }),
}

// --- Environment variables, ports and processes, Trash (run on the AShort backend) ---
export const envApi = {
  list: () => request(backends.ashort, '/api/env'),
  setUser: (name, value) =>
    request(backends.ashort, `/api/env/${encodeURIComponent(name)}`, { method: 'PUT', body: JSON.stringify({ value }) }),
  removeUser: (name) => request(backends.ashort, `/api/env/${encodeURIComponent(name)}`, { method: 'DELETE' }),
}

export const portsApi = {
  listPorts: () => request(backends.ashort, '/api/ports'),
  listProcesses: () => request(backends.ashort, '/api/processes'),
  stopProcess: (pid) => request(backends.ashort, `/api/processes/${pid}`, { method: 'DELETE' }),
}

export const lanApi = {
  get: () => request(backends.ashort, '/api/lan'),
  allowed: () => request(backends.ashort, '/api/lan/allowed'),
  save: (allowed) => request(backends.ashort, '/api/lan', { method: 'PUT', body: JSON.stringify({ allowed }) }),
}

export const trashApi = {
  list: () => request(backends.ashort, '/api/trash'),
  add: (entries) => request(backends.ashort, '/api/trash', { method: 'POST', body: JSON.stringify({ entries }) }),
  restore: (id) => request(backends.ashort, `/api/trash/${encodeURIComponent(id)}/restore`, { method: 'POST' }),
  remove: (id) => request(backends.ashort, `/api/trash/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  empty: () => request(backends.ashort, '/api/trash', { method: 'DELETE' }),
}

// --- JSON viewer (runs on the AShort backend) ---
export const jsonApi = {
  links: () => request(backends.ashort, '/api/json/links'),
  addLink: (path) =>
    request(backends.ashort, '/api/json/links', { method: 'POST', body: JSON.stringify({ path }) }),
  removeLink: (path) =>
    request(backends.ashort, `/api/json/links?path=${encodeURIComponent(path)}`, { method: 'DELETE' }),
  pins: (path) => request(backends.ashort, `/api/json/pins?path=${encodeURIComponent(path)}`),
  setPins: (path, pins) =>
    request(backends.ashort, '/api/json/pins', { method: 'PUT', body: JSON.stringify({ path, pins }) }),
  browse: (path) =>
    request(backends.ashort, `/api/json/browse${path ? `?path=${encodeURIComponent(path)}` : ''}`),
  read: (path) => request(backends.ashort, `/api/json/file?path=${encodeURIComponent(path)}`),
  setValue: (path, keys, value) =>
    request(backends.ashort, '/api/json/value', { method: 'PUT', body: JSON.stringify({ path, keys, value }) }),
  write: (path, content) =>
    request(backends.ashort, '/api/json/file', { method: 'PUT', body: JSON.stringify({ path, content }) }),
}

// --- LAN file sharing (runs on the AShort backend; visitors use the share listener) ---
// LAN peer messaging (AShort.Peers): who is online and plain text messages between them.
export const messagingApi = {
  state: () => request(backends.ashort, '/api/peers'),
  rename: (name) => request(backends.ashort, '/api/peers/self', { method: 'PUT', body: JSON.stringify({ name }) }),
  threads: () => request(backends.ashort, '/api/messages/threads'),
  thread: (peerId) => request(backends.ashort, `/api/messages/${encodeURIComponent(peerId)}`),
  markRead: (peerId) => request(backends.ashort, `/api/messages/${encodeURIComponent(peerId)}/read`, { method: 'POST' }),
  send: (to, text) => request(backends.ashort, '/api/messages', { method: 'POST', body: JSON.stringify({ to, text }) }),
}

export const shareApi = {
  state: () => request(backends.ashort, '/api/share/state'),
  setServer: (on) =>
    request(backends.ashort, '/api/share/server', { method: 'POST', body: JSON.stringify({ on }) }),
  create: (name) =>
    request(backends.ashort, '/api/share/shares', { method: 'POST', body: JSON.stringify({ name }) }),
  rename: (id, name) =>
    request(backends.ashort, `/api/share/shares/${encodeURIComponent(id)}`, { method: 'PUT', body: JSON.stringify({ name }) }),
  remove: (id) =>
    request(backends.ashort, `/api/share/shares/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  tree: (id, path) =>
    request(backends.ashort, `/api/share/tree?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path || '')}`),
  mkdir: (id, path, name) =>
    request(backends.ashort, '/api/share/mkdir', { method: 'POST', body: JSON.stringify({ id, path, name }) }),
  removeItem: (id, path) =>
    request(backends.ashort, `/api/share/item?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path)}`, { method: 'DELETE' }),
  renameItem: (id, path, name) =>
    request(backends.ashort, '/api/share/rename', { method: 'POST', body: JSON.stringify({ id, path, name }) }),
  // Plain URLs for opening and downloading: a navigation cannot send the bearer header, and loopback needs none.
  fileUrl: (id, path, inline) =>
    `${backends.ashort.base}/api/share/file?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path)}${inline ? '&inline=true' : ''}`,
  zipUrl: (id, path) =>
    `${backends.ashort.base}/api/share/zip?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path)}`,
}

// Uploads use XHR: FormData must not carry a JSON content type, and it reports progress.
// `items` are { file, rel } pairs; rel is the picked folder path (webkitRelativePath or a
// dropped entry's path), which tells the server which folder the file belongs to.
function uploadCancelled() {
  return Object.assign(new Error('Upload cancelled.'), { name: 'AbortError' })
}

export function shareUpload(id, path, items, onProgress, signal) {
  if (signal?.aborted) return Promise.reject(uploadCancelled())
  return new Promise((resolve, reject) => {
    const form = new FormData()
    for (const { file, rel } of items) {
      form.append('file', file)
      form.append('folder', rel || '')
    }
    const url = `${backends.ashort.base}/api/share/upload?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path || '')}`
    const xhr = new XMLHttpRequest()
    xhr.open('POST', url)
    const token = getToken(backends.ashort)
    if (token) xhr.setRequestHeader('Authorization', `Bearer ${token}`)
    if (onProgress) {
      xhr.upload.onprogress = (e) => { if (e.lengthComputable) onProgress(e.loaded, e.total) }
    }
    xhr.onload = () => {
      let body = null
      try { body = JSON.parse(xhr.responseText) } catch { /* non-JSON error page */ }
      if (xhr.status >= 200 && xhr.status < 300) resolve(body)
      else reject(new Error(body?.error?.message || `Upload failed (${xhr.status})`))
    }
    xhr.onerror = () => reject(new Error('Upload failed: the connection was lost.'))
    xhr.onabort = () => reject(uploadCancelled())
    // Cancelling aborts the request before the server acts on it, so no part of the batch is saved.
    const stop = () => xhr.abort()
    signal?.addEventListener('abort', stop, { once: true })
    xhr.onloadend = () => signal?.removeEventListener('abort', stop)
    xhr.send(form)
  })
}

// --- Jira client (runs on the AShort backend) ---
export const jiraApi = {
  getState: () => request(backends.ashort, '/api/jira/state'),
  login: (host, username, password) =>
    request(backends.ashort, '/api/jira/login', { method: 'POST', body: JSON.stringify({ host, username, password }) }),
  logout: () => request(backends.ashort, '/api/jira/logout', { method: 'POST' }),
  setJql: (jql, savedQueryName) =>
    request(backends.ashort, '/api/jira/jql', { method: 'PUT', body: JSON.stringify({ jql, savedQueryName }) }),
  refresh: () => request(backends.ashort, '/api/jira/refresh', { method: 'POST' }),
  saveQuery: (name, jql) =>
    request(backends.ashort, '/api/jira/queries', { method: 'POST', body: JSON.stringify({ name, jql }) }),
  deleteQuery: (name) =>
    request(backends.ashort, '/api/jira/queries/delete', { method: 'POST', body: JSON.stringify({ name }) }),
  setColumn: (key, visible) =>
    request(backends.ashort, '/api/jira/columns', { method: 'PUT', body: JSON.stringify({ key, visible }) }),
  setColumnPreset: (preset) =>
    request(backends.ashort, '/api/jira/columns/preset', { method: 'PUT', body: JSON.stringify({ preset }) }),
  setColumnView: (key, view) =>
    request(backends.ashort, '/api/jira/column-view', { method: 'PUT', body: JSON.stringify({ key, view }) }),
  setColor: (kind, name, color) =>
    request(backends.ashort, '/api/jira/colors', { method: 'PUT', body: JSON.stringify({ kind, name, color }) }),
  setPinned: (taskId, pinned) =>
    request(backends.ashort, '/api/jira/pin', { method: 'PUT', body: JSON.stringify({ taskId, pinned }) }),
  toggleTimer: (taskId) =>
    request(backends.ashort, '/api/jira/timer/toggle', { method: 'POST', body: JSON.stringify({ taskId }) }),
  correctTime: (taskId, seconds) =>
    request(backends.ashort, '/api/jira/timer/correct', { method: 'POST', body: JSON.stringify({ taskId, seconds }) }),
  correctDay: (date, taskId, seconds) =>
    request(backends.ashort, '/api/jira/timer/correct-day', { method: 'POST', body: JSON.stringify({ date, taskId, seconds }) }),
  logTime: (taskId, description, minutes) =>
    request(backends.ashort, '/api/jira/logtime', { method: 'POST', body: JSON.stringify({ taskId, description, minutes }) }),
}

// --- Git client (runs on the AShort backend) ---
const gitPost = (url, body) => request(backends.ashort, url, { method: 'POST', body: JSON.stringify(body) })
const gitPut = (url, body) => request(backends.ashort, url, { method: 'PUT', body: JSON.stringify(body) })

export const gitApi = {
  getState: () => request(backends.ashort, '/api/git/state'),
  getRepo: (id) => request(backends.ashort, `/api/git/repo/${id}`),
  getCommitPage: (id, skip, count, query = '', allRefs = false) => gitPost('/api/git/commits', { id, skip, count, query, allRefs }),
  addRepo: (directory) => gitPost('/api/git/repo', { directory }),
  initRepo: (directory) => gitPost('/api/git/repo/init', { directory }),
  cloneRepo: (url, parentDirectory, name) => gitPost('/api/git/repo/clone', { url, parentDirectory, name }),
  closeRepo: (id) => gitPost('/api/git/repo/close', { id }),
  setDirectory: (id, directory) => gitPut('/api/git/repo/directory', { id, directory }),
  renameRepo: (id, name) => gitPut('/api/git/repo/name', { id, name }),

  refresh: (id) => gitPost('/api/git/refresh', { id }),
  setFilter: (id, filter) => gitPut('/api/git/filter', { id, filter }),
  setExpanded: (id, path, expanded) => gitPut('/api/git/expanded', { id, path, expanded }),
  setAllExpanded: (id, expanded) => gitPut('/api/git/expanded-all', { id, expanded }),
  selectBranch: (id, branch) => gitPut('/api/git/branch/select', { id, branch }),
  openDirectory: (id) => gitPost('/api/git/open-directory', { id }),
  lastCommitMessage: (id, branch) => gitPost('/api/git/last-commit-message', { id, branch }),
  createMergeRequest: (id, branch, target) => gitPost('/api/git/merge-request', { id, branch, target }),

  checkout: (id, branch) => gitPost('/api/git/checkout', { id, branch }),
  createBranch: (id, name, startPoint) => gitPost('/api/git/branch/create', { id, name, startPoint }),
  renameBranch: (id, oldName, newName, renameRemote = false) => gitPost('/api/git/branch/rename', { id, oldName, newName, renameRemote }),
  pinBranch: (id, branch, pinned) => gitPost('/api/git/branch/pin', { id, branch, pinned }),

  fetch: (id, remote = 'origin') => gitPost('/api/git/fetch', { id, remote }),
  pull: (id, remote = 'origin') => gitPost('/api/git/pull', { id, remote }),
  pullRebase: (id, remote = 'origin') => gitPost('/api/git/pull-rebase', { id, remote }),
  resolveConflict: (id, path, side) => gitPost('/api/git/conflict/resolve', { id, path, side }),
  worktrees: (id) => gitPost('/api/git/worktrees', { id }),
  addWorktree: (id, path, branch) => gitPost('/api/git/worktree/add', { id, path, branch }),
  openWorktree: (id, path) => gitPost('/api/git/worktree/open', { id, path }),
  removeWorktree: (id, path) => gitPost('/api/git/worktree/remove', { id, path }),
  submodules: (id) => gitPost('/api/git/submodules', { id }),
  updateSubmodules: (id) => gitPost('/api/git/submodules/update', { id }),
  addRemote: (id, name, url) => gitPost('/api/git/remote/add', { id, name, url }),
  removeRemote: (id, name) => gitPost('/api/git/remote/remove', { id, name }),
  renameRemote: (id, name, newName) => gitPost('/api/git/remote/rename', { id, name, newName }),
  push: (id, branch, forceWithLease = false, remote = 'origin') => gitPost('/api/git/push', { id, branch, forceWithLease, remote }),
  setUpstream: (id, branch, upstreamRef) => gitPost('/api/git/upstream', { id, branch, upstreamRef }),

  merge: (id, branch) => gitPost('/api/git/merge', { id, branch }),
  squashMerge: (id, branch, message, amend, paths) => gitPost('/api/git/squash-merge', { id, branch, message, amend, paths }),
  interactiveRebase: (id, baseId, steps) => gitPost('/api/git/rebase/interactive', { id, baseId, steps }),
  rebase: (id, branch) => gitPost('/api/git/rebase', { id, branch }),

  abortOperation: (id) => gitPost('/api/git/operation/abort', { id }),
  continueOperation: (id) => gitPost('/api/git/operation/continue', { id }),
  skipOperation: (id) => gitPost('/api/git/operation/skip', { id }),

  diffFiles: (id, mode, commit, baseRef) => gitPost('/api/git/diff/files', { id, mode, commit, baseRef }),
  diffPatch: (id, mode, commit, path, oldPath, baseRef) => gitPost('/api/git/diff/patch', { id, mode, commit, path, oldPath, baseRef }),
  commit: (id, message, amend, paths) => gitPost('/api/git/commit', { id, message, amend, paths }),
  uncommit: (id) => gitPost('/api/git/uncommit', { id }),
  fileBlame: (id, path) => gitPost('/api/git/file/blame', { id, path }),
  fileHistory: (id, path) => gitPost('/api/git/file/history', { id, path }),
  stage: (id, paths) => gitPost('/api/git/stage', { id, paths }),
  unstage: (id, paths) => gitPost('/api/git/unstage', { id, paths }),
  discard: (id, paths) => gitPost('/api/git/discard', { id, paths }),
  cleanDryRun: (id) => gitPost('/api/git/clean-dry-run', { id }),
  clean: (id, paths) => gitPost('/api/git/clean', { id, paths }),

  stashSave: (id, message) => gitPost('/api/git/stash/save', { id, message }),
  stashApply: (id, ref) => gitPost('/api/git/stash/apply', { id, ref }),
  stashPop: (id, ref) => gitPost('/api/git/stash/pop', { id, ref }),
  stashDrop: (id, ref) => gitPost('/api/git/stash/drop', { id, ref }),

  createTag: (id, name, message, commitId) => gitPost('/api/git/tag/create', { id, name, message, commitId }),
  pushTag: (id, ref) => gitPost('/api/git/tag/push', { id, ref }),
  deleteTag: (id, name, local, remote) => gitPost('/api/git/tag/delete', { id, name, local, remote }),

  cherryPick: (id, commitId) => gitPost('/api/git/cherry-pick', { id, commitId }),
  revert: (id, commitId) => gitPost('/api/git/revert', { id, commitId }),
  reflog: (id) => gitPost('/api/git/reflog', { id }),
  reset: (id, commitId, mode) => gitPost('/api/git/reset', { id, commitId, mode }),
  resetHard: (id, commitId) => gitPost('/api/git/reset-hard', { id, commitId }),

  deleteBranch: (id, branch, force, local, remote, remoteName) => gitPost('/api/git/branch/delete', { id, branch, force, local, remote, remoteName }),
  deleteBranches: (id, branches, force, local, remote) => gitPost('/api/git/branch/delete-many', { id, branches, force, local, remote }),
  deleteRemoteOnly: (id, name) => gitPost('/api/git/branch/delete-remote-only', { id, name }),
  checkoutRemote: (id, name) => gitPost('/api/git/branch/checkout-remote', { id, name }),

  exportZip: (id) => gitPost('/api/git/export/zip', { id }),
  exportFiles: (id, keepDirectory) => gitPost('/api/git/export/files', { id, keepDirectory }),
}

// SSE endpoint for live hoster output. Returns the path the UI should open.


export function hosterStreamPath() {
  return `${backends.ashort.base}/api/hoster/stream`
}

// Convenience: probe both backends.
export async function probeBackends() {
  const [manager, ashort] = await Promise.allSettled([
    managerApi.getSettings(),
    ashortApi.ping(),
  ])
  return {
    manager: manager.status === 'fulfilled',
    ashort: ashort.status === 'fulfilled',
  }
}
