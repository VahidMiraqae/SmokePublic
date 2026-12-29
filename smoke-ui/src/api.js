// Two backends, both served by the Smoke host (port 5253):
//  - Automation: jobs, sessions, settings, cron (/api/v1, runs inside Smoke)
//  - Smoke:      native host API (/api)
//
// In production the app is served BY Smoke, so both are same-origin. In dev,
// Vite proxies /api -> 5253 and /smoke -> 5253.

const IS_DEV = import.meta.env.DEV

export const backends = {
  manager: {
    name: 'Automation Manager',
    base: '/api/v1',
    tokenKey: 'automationToken',
  },
  smoke: {
    name: 'Smoke',
    base: IS_DEV ? '/smoke' : '',
    tokenKey: 'ashortToken',
  },
}

// Absolute base URL for a backend, for window.open (downloads) that bypass fetch.
export function absoluteUrl(backend, path) {
  return `${backend.base}${path}`
}

export async function request(backend, url, options = {}) {
  const { withTag, ...init } = options
  const headers = {
    // Only advertise a JSON body when there is one. Sending this header on a
    // GET forces a CORS preflight for every cross-origin manager call.
    ...(options.body ? { 'Content-Type': 'application/json' } : {}),
    ...options.headers,
  }

  const res = await fetch(`${backend.base}${url}`, { ...init, headers })

  if (!res.ok) {
    const err = await res.json().catch(() => ({ error: { message: res.statusText } }))
    // The contract is { error: { code, message } }; the top bar API, which outside scripts use, sends a plain string.
    const message = typeof err.error === 'string' ? err.error : err.error?.message
    const error = new Error(message || res.statusText || `The request failed (status ${res.status}).`)
    error.status = res.status
    error.code = err.error?.code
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

// --- Smoke client ---
export const smokeApi = {
  ping: () => request(backends.smoke, '/api/ping'),
  getInfo: () => request(backends.smoke, '/api/info'),
  showToast: (title, body) =>
    request(backends.smoke, '/toast', { method: 'POST', body: JSON.stringify({ title, body }) }),
  getToastMessage: (messageId) => request(backends.smoke, `/api/toast/messages/${messageId}`),
  postTopbar: (text, level = 'info') =>
    request(backends.smoke, '/api/topbar', { method: 'POST', body: JSON.stringify({ text, level }) }),
  getTopbarNotify: () => request(backends.smoke, '/api/topbar/notify'),
  setTopbarNotify: (owner, enabled) =>
    request(backends.smoke, `/api/topbar/notify/${owner}`, { method: 'PUT', body: JSON.stringify({ enabled }) }),
  getTopbarStrip: () => request(backends.smoke, '/api/topbar/strip'),
  setTopbarStrip: (owner, enabled) =>
    request(backends.smoke, `/api/topbar/strip/${owner}`, { method: 'PUT', body: JSON.stringify({ enabled }) }),
  setTopbarIcon: (key, enabled) =>
    request(backends.smoke, `/api/topbar/hidden/${encodeURIComponent(key)}`, { method: 'PUT', body: JSON.stringify({ enabled }) }),
}

// --- Hoster client (runs on the Smoke backend) ---
export const hosterApi = {
  getState: () => request(backends.smoke, '/api/hoster/state'),
  setHostRoot: (path) =>
    request(backends.smoke, '/api/hoster/host-root', { method: 'PUT', body: JSON.stringify({ path }) }),
  setProjectDirectory: (path) =>
    request(backends.smoke, '/api/hoster/project-directory', { method: 'PUT', body: JSON.stringify({ path }) }),
  addPort: (port, projectDirectory = '') =>
    request(backends.smoke, '/api/hoster/ports', { method: 'POST', body: JSON.stringify({ port, projectDirectory }) }),
  setPortProjectDirectory: (port, projectDirectory) =>
    request(backends.smoke, `/api/hoster/ports/${port}/project-directory`, { method: 'PUT', body: JSON.stringify({ projectDirectory }) }),
  start: (port, { publish = false } = {}) =>
    request(backends.smoke, `/api/hoster/ports/${port}/start?publish=${publish}`, { method: 'POST' }),
  stop: (port) => request(backends.smoke, `/api/hoster/ports/${port}/stop`, { method: 'POST' }),
  publish: (port) => request(backends.smoke, `/api/hoster/ports/${port}/publish`, { method: 'POST' }),
  deletePort: (port) => request(backends.smoke, `/api/hoster/ports/${port}`, { method: 'DELETE' }),
  getLog: (port) => request(backends.smoke, `/api/hoster/ports/${port}/log`),
  browse: (path) =>
    request(backends.smoke, `/api/hoster/fs${path ? `?path=${encodeURIComponent(path)}` : ''}`),
}

// --- Turns client (runs on the Smoke backend) ---
export const turnsApi = {
  getState: () => request(backends.smoke, '/api/turns/state'),
  addPerson: (name) =>
    request(backends.smoke, '/api/turns/people', { method: 'POST', body: JSON.stringify({ name }) }),
  deletePerson: (id) => request(backends.smoke, `/api/turns/people/${id}`, { method: 'DELETE' }),
  createRotation: (input) =>
    request(backends.smoke, '/api/turns/rotations', { method: 'POST', body: JSON.stringify(input) }),
  updateRotation: (id, input) =>
    request(backends.smoke, `/api/turns/rotations/${id}`, { method: 'PUT', body: JSON.stringify(input) }),
  deleteRotation: (id) => request(backends.smoke, `/api/turns/rotations/${id}`, { method: 'DELETE' }),
  pause: (id) => request(backends.smoke, `/api/turns/rotations/${id}/pause`, { method: 'POST' }),
  resume: (id) => request(backends.smoke, `/api/turns/rotations/${id}/resume`, { method: 'POST' }),
  done: (id, note) =>
    request(backends.smoke, `/api/turns/rotations/${id}/done`, { method: 'POST', body: JSON.stringify({ note: note || null }) }),
  skip: (id, note) =>
    request(backends.smoke, `/api/turns/rotations/${id}/skip`, { method: 'POST', body: JSON.stringify({ note: note || null }) }),
  getHistory: (id, skip = 0, count = 20) =>
    request(backends.smoke, `/api/turns/rotations/${id}/history?skip=${skip}&count=${count}`),
}

// --- Data workspaces: one list for this PC and its GitHub account (switching restarts Smoke) ---
// A row is { id, remoteId }: id is the local workspace (null when it exists only on GitHub), remoteId its GitHub copy.
const workspaceBody = (w, extra = {}) => JSON.stringify({ id: w.id, remoteId: w.remoteId, ...extra })
export const workspacesApi = {
  list: () => request(backends.smoke, '/api/workspaces'),
  create: (name) => request(backends.smoke, '/api/workspaces', { method: 'POST', body: JSON.stringify({ name }) }),
  use: (w) => request(backends.smoke, '/api/workspaces/use', { method: 'POST', body: workspaceBody(w) }),
  rename: (w, name) => request(backends.smoke, '/api/workspaces/rename', { method: 'POST', body: workspaceBody(w, { name }) }),
  remove: (w) => request(backends.smoke, '/api/workspaces/delete', { method: 'POST', body: workspaceBody(w) }),
  // remoteId: the GitHub workspace to merge into, or null to create a new one named after the workspace.
  link: (w, remoteId) => request(backends.smoke, '/api/workspaces/link', { method: 'POST', body: workspaceBody(w, { remoteId, name: w.name }) }),
  transferItems: (from) => request(backends.smoke, `/api/workspaces/transfer?from=${encodeURIComponent(from)}`),
  transfer: (from, keys, move) =>
    request(backends.smoke, '/api/workspaces/transfer', { method: 'POST', body: JSON.stringify({ from, keys, move }) }),
  // One item out of the workspace in use into another workspace on this PC. The workspace in use does not change, so
  // this does not restart Smoke; a move leaves the item in this workspace's trash, like a delete.
  transferItem: (kind, id, to, move) =>
    request(backends.smoke, '/api/workspaces/transfer-item', { method: 'POST', body: JSON.stringify({ kind, id, to, move }) }),
}

// --- Start at sign-in (per-user Run key) ---
export const startupApi = {
  getStartup: () => request(backends.smoke, '/api/startup'),
  setStartup: (enabled) =>
    request(backends.smoke, '/api/startup', { method: 'PUT', body: JSON.stringify({ enabled }) }),
}

// --- SMTP tester (runs on the Smoke backend) ---
export const smtpApi = {
  test: (options) =>
    request(backends.smoke, '/api/smtp/test', { method: 'POST', body: JSON.stringify(options) }),
}

// --- Shortcuts (runs on the Smoke backend) ---
export const notesApi = {
  list: () => request(backends.smoke, '/api/notes'),
  get: (id) => request(backends.smoke, `/api/notes/${id}`),
  // Image URL for an <img src>; the list carries only imageCount.
  imageUrl: (id, i) => `${backends.smoke.base}/api/notes/${id}/images/${i}`,
  add: (n) => request(backends.smoke, '/api/notes', { method: 'POST', body: JSON.stringify(n) }),
  update: (id, n) =>
    request(backends.smoke, `/api/notes/${id}`, { method: 'PUT', body: JSON.stringify(n) }),
  remove: (id) => request(backends.smoke, `/api/notes/${id}`, { method: 'DELETE' }),
}

export const timeTrackerApi = {
  status: () => request(backends.smoke, '/api/timetracker/status'),
  act: (step) => request(backends.smoke, `/api/timetracker/run/${step}`, { method: 'POST' }),
}

export const gitlabApi = {
  mergeRequests: () => request(backends.smoke, '/api/gitlab/merge-requests'),
}

export const dataApi = {
  getAll: () => request(backends.smoke, '/api/data'),
  // Value plus the version tag to pass back to putIfMatch.
  getVersioned: (key) => request(backends.smoke, `/api/data/${encodeURIComponent(key)}`, { withTag: true }),
  put: (key, value) => request(backends.smoke, `/api/data/${encodeURIComponent(key)}`, { method: 'PUT', body: JSON.stringify(value) }),
  // Saves and returns the new version tag. With a tag, the save is refused (412) if the stored value changed since the tag was read.
  putVersioned: (key, value, tag, options = {}) => request(backends.smoke, `/api/data/${encodeURIComponent(key)}`, {
    method: 'PUT', body: JSON.stringify(value), withTag: true, ...options, headers: tag ? { 'If-Match': tag } : {},
  }),
  // Fails with status 412 if the saved value changed since the tag was read.
  putIfMatch: (key, value, tag) =>
    request(backends.smoke, `/api/data/${encodeURIComponent(key)}`, { method: 'PUT', body: JSON.stringify(value), headers: { 'If-Match': tag } }),
  importBackup: (file) => request(backends.smoke, '/api/backup/import', { method: 'POST', body: JSON.stringify(file) }),
  // The copies Smoke keeps on this PC: when each was taken, how big it is, and what it had to leave out.
  snapshots: () => request(backends.smoke, '/api/backup/snapshots'),
  // Queues a restore of one copy and restarts Smoke, since a running Smoke holds the data it replaces open.
  restoreSnapshot: (folder) => request(backends.smoke, '/api/backup/restore', { method: 'POST', body: JSON.stringify({ folder }) }),
}

export const syncApi = {
  status: () => request(backends.smoke, '/api/sync'),
  accounts: () => request(backends.smoke, '/api/sync/accounts'),
  saveSections: (sections, confirmed = []) => request(backends.smoke, '/api/sync/sections', { method: 'PUT', body: JSON.stringify({ sections, confirmed }) }),
  connect: (target) => request(backends.smoke, '/api/sync/connect', { method: 'POST', body: JSON.stringify({ target }) }),
  disconnect: () => request(backends.smoke, '/api/sync/disconnect', { method: 'POST' }),
  signIn: () => request(backends.smoke, '/api/sync/signin', { method: 'POST' }),
  syncNow: () => request(backends.smoke, '/api/sync/now', { method: 'POST' }),
  forgetEncryption: () => request(backends.smoke, '/api/sync/forget-encryption', { method: 'POST' }),
  setPassphrase: (passphrase) => request(backends.smoke, '/api/sync/passphrase', { method: 'POST', body: JSON.stringify({ passphrase }) }),
  resolve: (section, useGitHub) =>
    request(backends.smoke, '/api/sync/resolve', { method: 'POST', body: JSON.stringify({ section, useGitHub }) }),
}

export const notificationsApi = {
  list: () => request(backends.smoke, '/api/notifications'),
  remove: (id) => request(backends.smoke, `/api/notifications/${id}`, { method: 'DELETE' }),
  clear: () => request(backends.smoke, '/api/notifications', { method: 'DELETE' }),
}

export const clipboardApi = {
  list: () => request(backends.smoke, '/api/clipboard'),
  pin: (id) => request(backends.smoke, `/api/clipboard/${id}/pin`, { method: 'POST' }),
  remove: (id) => request(backends.smoke, `/api/clipboard/${id}`, { method: 'DELETE' }),
  clear: () => request(backends.smoke, '/api/clipboard', { method: 'DELETE' }),
  pause: (paused) => request(backends.smoke, `/api/clipboard/paused/${paused}`, { method: 'POST' }),
}

export const vaultApi = {
  list: () => request(backends.smoke, '/api/vault'),
  add: (v) => request(backends.smoke, '/api/vault', { method: 'POST', body: JSON.stringify(v) }),
  update: (id, v) => request(backends.smoke, `/api/vault/${id}`, { method: 'PUT', body: JSON.stringify(v) }),
  secret: (id) => request(backends.smoke, `/api/vault/${id}/secret`),
  copy: (id) => request(backends.smoke, `/api/vault/${id}/copy`, { method: 'POST' }),
  remove: (id) => request(backends.smoke, `/api/vault/${id}`, { method: 'DELETE' }),
}

export const httpApi = {
  send: (r) => request(backends.smoke, '/api/http/send', { method: 'POST', body: JSON.stringify(r) }),
}

export const shortcutsApi = {
  list: () => request(backends.smoke, '/api/shortcuts'),
  add: (s) => request(backends.smoke, '/api/shortcuts', { method: 'POST', body: JSON.stringify(s) }),
  update: (id, s) =>
    request(backends.smoke, `/api/shortcuts/${id}`, { method: 'PUT', body: JSON.stringify(s) }),
  remove: (id) => request(backends.smoke, `/api/shortcuts/${id}`, { method: 'DELETE' }),
  // A shortcut that asks a question is run with the typed value; the others send an empty one.
  run: (id, input) => request(backends.smoke, `/api/shortcuts/${id}/run`, { method: 'POST', body: JSON.stringify({ input: input ?? '' }) }),
  addFolder: (name) => request(backends.smoke, '/api/shortcuts/folders', { method: 'POST', body: JSON.stringify({ name }) }),
  removeFolder: (name) =>
    request(backends.smoke, `/api/shortcuts/folders?name=${encodeURIComponent(name)}`, { method: 'DELETE' }),
}

// --- Environment variables, ports and processes, Trash (run on the Smoke backend) ---
export const envApi = {
  list: () => request(backends.smoke, '/api/env'),
  setUser: (name, value) =>
    request(backends.smoke, `/api/env/${encodeURIComponent(name)}`, { method: 'PUT', body: JSON.stringify({ value }) }),
  removeUser: (name) => request(backends.smoke, `/api/env/${encodeURIComponent(name)}`, { method: 'DELETE' }),
}

// The system report: hardware, drivers, services and installed software. `report` returns the same markdown the
// system_info MCP tool gives an AI, so what is copied is what an outside tool would read.
export const systemApi = {
  inventory: (refresh = false) => request(backends.smoke, `/api/system${refresh ? '?refresh=true' : ''}`),
  report: (section) =>
    request(backends.smoke, `/api/system/report${section ? `?section=${encodeURIComponent(section)}` : ''}`),
}

// --- File plans: named copy/move steps that run one after another (runs on the Smoke backend) ---
// One run is active at a time, so `run` answers whether one is going and where it has got to; the page reads it
// while it is open rather than opening a stream, the way the Transfers page reads BITS jobs.
export const filesApi = {
  list: () => request(backends.smoke, '/api/files'),
  save: (plan) => request(backends.smoke, '/api/files', { method: 'POST', body: JSON.stringify(plan) }),
  update: (id, plan) => request(backends.smoke, `/api/files/${encodeURIComponent(id)}`, { method: 'PUT', body: JSON.stringify(plan) }),
  remove: (id) => request(backends.smoke, `/api/files/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  start: (id) => request(backends.smoke, `/api/files/${encodeURIComponent(id)}/start`, { method: 'POST' }),
  run: () => request(backends.smoke, '/api/files/run'),
  pause: () => request(backends.smoke, '/api/files/run/pause', { method: 'POST' }),
  resume: () => request(backends.smoke, '/api/files/run/resume', { method: 'POST' }),
  cancel: () => request(backends.smoke, '/api/files/run/cancel', { method: 'POST' }),
}

// --- Disk: sizes, the folders that grow, and emptying the safe ones (runs on the Smoke backend) ---
export const storageApi = {
  overview: () => request(backends.smoke, '/api/storage'),
  // Walks the folders again: the one call here that costs, so the page asks for it on a click, not on every visit.
  refresh: () => request(backends.smoke, '/api/storage/refresh', { method: 'POST' }),
  folders: (path) => request(backends.smoke, `/api/storage/folders?path=${encodeURIComponent(path)}`),
  empty: (key) => request(backends.smoke, '/api/storage/empty', { method: 'POST', body: JSON.stringify({ key }) }),
  changes: () => request(backends.smoke, '/api/storage/changes'),
}

export const portsApi = {
  listPorts: () => request(backends.smoke, '/api/ports'),
  listProcesses: () => request(backends.smoke, '/api/processes'),
  stopProcess: (pid) => request(backends.smoke, `/api/processes/${pid}`, { method: 'DELETE' }),
}

export const lanApi = {
  get: () => request(backends.smoke, '/api/lan'),
  allowed: () => request(backends.smoke, '/api/lan/allowed'),
  save: (allowed) => request(backends.smoke, '/api/lan', { method: 'PUT', body: JSON.stringify({ allowed }) }),
}

// --- AI gateway dashboard (Smoke talks to the AI server over SSH; its only writes change who and how
//     many are admitted, and it never sends a model request) ---
export const gatewayApi = {
  refresh: () => request(backends.smoke, '/api/ai-gateway'),
  state: () => request(backends.smoke, '/api/ai-gateway/state'),
  saveSettings: (settings) =>
    request(backends.smoke, '/api/ai-gateway/settings', { method: 'PUT', body: JSON.stringify(settings) }),
  connect: (account) =>
    request(backends.smoke, '/api/ai-gateway/connect', { method: 'POST', body: JSON.stringify(account) }),
  setOperators: (change) =>
    request(backends.smoke, '/api/ai-gateway/operators', { method: 'POST', body: JSON.stringify(change) }),
  setSharedMax: (value) =>
    request(backends.smoke, '/api/ai-gateway/shared-max', { method: 'POST', body: JSON.stringify({ value }) }),
  // Strata: the engine flags on the AI server. Setting writes one flag on the launch line (the
  // server checks the value and keeps a backup); restarting starts the service over, and chat is
  // down while the model loads, so the page only ever does it on an explicit press.
  strata: () => request(backends.smoke, '/api/ai-gateway/strata'),
  strataSet: (change) =>
    request(backends.smoke, '/api/ai-gateway/strata/set', { method: 'POST', body: JSON.stringify(change) }),
  strataRestart: () => request(backends.smoke, '/api/ai-gateway/strata/restart', { method: 'POST' }),
  strataStatus: () => request(backends.smoke, '/api/ai-gateway/strata/status'),
  // The image unit is its own service on the server; restarting it never interrupts chat.
  imagegen: () => request(backends.smoke, '/api/ai-gateway/imagegen'),
  imagegenApply: (settings) =>
    request(backends.smoke, '/api/ai-gateway/imagegen/apply', { method: 'POST', body: JSON.stringify(settings) }),
  // The settings account changes settings only (admission, engine flags, image unit); the
  // watching account stays read-only. Same body as connect, a different Vault entry.
  connectSettings: (account) =>
    request(backends.smoke, '/api/ai-gateway/connect-settings', { method: 'POST', body: JSON.stringify(account) }),
}

// --- OpenCode on this PC: its config file, API key, video/image tools, ffmpeg, and the real
//     tests that ask the gateway for a completion or generate content. ---
export const opencodeApi = {
  state: () => request(backends.smoke, '/api/opencode'),
  apply: (s) => request(backends.smoke, '/api/opencode/apply', { method: 'POST', body: JSON.stringify(s) }),
  setKey: (value) => request(backends.smoke, '/api/opencode/key', { method: 'POST', body: JSON.stringify({ value }) }),
  tools: (t) => request(backends.smoke, '/api/opencode/tools', { method: 'POST', body: JSON.stringify(t) }),
  ffmpegInstall: () => request(backends.smoke, '/api/opencode/ffmpeg/install', { method: 'POST' }),
  test: (kind) => request(backends.smoke, '/api/opencode/test', { method: 'POST', body: JSON.stringify({ kind }) }),
}

export const trashApi = {
  list: () => request(backends.smoke, '/api/trash'),
  add: (entries) => request(backends.smoke, '/api/trash', { method: 'POST', body: JSON.stringify({ entries }) }),
  restore: (id) => request(backends.smoke, `/api/trash/${encodeURIComponent(id)}/restore`, { method: 'POST' }),
  remove: (id) => request(backends.smoke, `/api/trash/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  empty: () => request(backends.smoke, '/api/trash', { method: 'DELETE' }),
}

// --- JSON viewer (runs on the Smoke backend) ---
export const jsonApi = {
  links: () => request(backends.smoke, '/api/json/links'),
  addLink: (path) =>
    request(backends.smoke, '/api/json/links', { method: 'POST', body: JSON.stringify({ path }) }),
  removeLink: (path) =>
    request(backends.smoke, `/api/json/links?path=${encodeURIComponent(path)}`, { method: 'DELETE' }),
  pins: (path) => request(backends.smoke, `/api/json/pins?path=${encodeURIComponent(path)}`),
  setPins: (path, pins) =>
    request(backends.smoke, '/api/json/pins', { method: 'PUT', body: JSON.stringify({ path, pins }) }),
  browse: (path) =>
    request(backends.smoke, `/api/json/browse${path ? `?path=${encodeURIComponent(path)}` : ''}`),
  read: (path) => request(backends.smoke, `/api/json/file?path=${encodeURIComponent(path)}`),
  setValue: (path, keys, value) =>
    request(backends.smoke, '/api/json/value', { method: 'PUT', body: JSON.stringify({ path, keys, value }) }),
  write: (path, content) =>
    request(backends.smoke, '/api/json/file', { method: 'PUT', body: JSON.stringify({ path, content }) }),
}

// --- Markdown preview (runs on the Smoke backend) ---
export const markdownApi = {
  links: () => request(backends.smoke, '/api/markdown/links'),
  addLink: (path) =>
    request(backends.smoke, '/api/markdown/links', { method: 'POST', body: JSON.stringify({ path }) }),
  removeLink: (path) =>
    request(backends.smoke, `/api/markdown/links?path=${encodeURIComponent(path)}`, { method: 'DELETE' }),
  browse: (path) =>
    request(backends.smoke, `/api/markdown/browse${path ? `?path=${encodeURIComponent(path)}` : ''}`),
  read: (path) => request(backends.smoke, `/api/markdown/file?path=${encodeURIComponent(path)}`),
  write: (path, content) =>
    request(backends.smoke, '/api/markdown/file', { method: 'PUT', body: JSON.stringify({ path, content }) }),
}

// --- LAN file sharing (runs on the Smoke backend; visitors use the share listener) ---
// LAN peer messaging (Smoke.Peers): who is online and plain text messages between them.
export const messagingApi = {
  state: () => request(backends.smoke, '/api/peers'),
  rename: (name) => request(backends.smoke, '/api/peers/self', { method: 'PUT', body: JSON.stringify({ name }) }),
  threads: () => request(backends.smoke, '/api/messages/threads'),
  thread: (peerId) => request(backends.smoke, `/api/messages/${encodeURIComponent(peerId)}`),
  markRead: (peerId) => request(backends.smoke, `/api/messages/${encodeURIComponent(peerId)}/read`, { method: 'POST' }),
  typing: (peerId) => request(backends.smoke, `/api/messages/${encodeURIComponent(peerId)}/typing`, { method: 'POST' }),
  send: (to, text) => request(backends.smoke, '/api/messages', { method: 'POST', body: JSON.stringify({ to, text }) }),
  sendFile: (to, text, name, data) =>
    request(backends.smoke, '/api/messages/file', { method: 'POST', body: JSON.stringify({ to, text, name, data }) }),
  edit: (messageId, text) =>
    request(backends.smoke, `/api/messages/item/${encodeURIComponent(messageId)}`, { method: 'PUT', body: JSON.stringify({ text }) }),
  remove: (messageId) =>
    request(backends.smoke, `/api/messages/item/${encodeURIComponent(messageId)}`, { method: 'DELETE' }),
  fileUrl: (messageId) => `${backends.smoke.base}/api/messages/files/${encodeURIComponent(messageId)}`,
}

export const gameApi = {
  state: () => request(backends.smoke, '/api/game/state'),
  createRace: (difficulty) =>
    request(backends.smoke, '/api/game/races', { method: 'POST', body: JSON.stringify({ difficulty }) }),
  notifyPeer: (peerId) =>
    request(backends.smoke, '/api/game/races/notify', { method: 'POST', body: JSON.stringify({ peerId }) }),
  startRace: () => request(backends.smoke, '/api/game/races/start', { method: 'POST' }),
  cancelRace: () => request(backends.smoke, '/api/game/races/cancel', { method: 'POST' }),
  joinRace: (lobbyId) =>
    request(backends.smoke, `/api/game/races/${encodeURIComponent(lobbyId)}/join`, { method: 'POST' }),
  reportProgress: (report) =>
    request(backends.smoke, '/api/game/races/progress', { method: 'POST', body: JSON.stringify(report) }),
  dismissRace: () => request(backends.smoke, '/api/game/races/dismiss', { method: 'POST' }),
}

export const shareApi = {
  state: () => request(backends.smoke, '/api/share/state'),
  setServer: (on) =>
    request(backends.smoke, '/api/share/server', { method: 'POST', body: JSON.stringify({ on }) }),
  create: (name) =>
    request(backends.smoke, '/api/share/shares', { method: 'POST', body: JSON.stringify({ name }) }),
  rename: (id, name) =>
    request(backends.smoke, `/api/share/shares/${encodeURIComponent(id)}`, { method: 'PUT', body: JSON.stringify({ name }) }),
  remove: (id) =>
    request(backends.smoke, `/api/share/shares/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  tree: (id, path) =>
    request(backends.smoke, `/api/share/tree?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path || '')}`),
  mkdir: (id, path, name) =>
    request(backends.smoke, '/api/share/mkdir', { method: 'POST', body: JSON.stringify({ id, path, name }) }),
  removeItem: (id, path) =>
    request(backends.smoke, `/api/share/item?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path)}`, { method: 'DELETE' }),
  renameItem: (id, path, name) =>
    request(backends.smoke, '/api/share/rename', { method: 'POST', body: JSON.stringify({ id, path, name }) }),
  // Plain URLs for opening and downloading: a navigation cannot send the bearer header, and loopback needs none.
  fileUrl: (id, path, inline) =>
    `${backends.smoke.base}/api/share/file?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path)}${inline ? '&inline=true' : ''}`,
  zipUrl: (id, path) =>
    `${backends.smoke.base}/api/share/zip?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path)}`,
}

// ShareIt: offering one item of this machine's data to another Smoke on the LAN. The offer itself travels over the
// peer channel; this client only asks this machine to send, and answers the offers it was sent.
export const shareItApi = {
  state: () => request(backends.smoke, '/api/shareit/state'),
  items: (moduleId) => request(backends.smoke, `/api/shareit/items?module=${encodeURIComponent(moduleId)}`),
  // mode is 'readonly' or 'editable': what the other machine may do with the copy.
  send: (peerId, moduleId, itemId, mode) =>
    request(backends.smoke, '/api/shareit/send', { method: 'POST', body: JSON.stringify({ peerId, moduleId, itemId, mode }) }),
  accept: (id) => request(backends.smoke, `/api/shareit/${encodeURIComponent(id)}/accept`, { method: 'POST' }),
  // mode is 'readonly' or 'editable': what the other machine may do with the copy, changed after the share was sent.
  setMode: (id, mode) =>
    request(backends.smoke, `/api/shareit/${encodeURIComponent(id)}/mode`, { method: 'POST', body: JSON.stringify({ mode }) }),
  decline: (id) => request(backends.smoke, `/api/shareit/${encodeURIComponent(id)}/decline`, { method: 'POST' }),
  install: (id) => request(backends.smoke, `/api/shareit/${encodeURIComponent(id)}/install`, { method: 'POST' }),
  forget: (id) => request(backends.smoke, `/api/shareit/${encodeURIComponent(id)}/forget`, { method: 'POST' }),
  // approve is true when the owner agrees the change; false sends this machine's copy back instead.
  decide: (id, approve) =>
    request(backends.smoke, `/api/shareit/proposals/${encodeURIComponent(id)}/decide`, { method: 'POST', body: JSON.stringify({ approve }) }),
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
    const url = `${backends.smoke.base}/api/share/upload?id=${encodeURIComponent(id)}&path=${encodeURIComponent(path || '')}`
    const xhr = new XMLHttpRequest()
    xhr.open('POST', url)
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

// --- Jira client (runs on the Smoke backend) ---
export const jiraApi = {
  getState: () => request(backends.smoke, '/api/jira/state'),
  login: (host, username, password) =>
    request(backends.smoke, '/api/jira/login', { method: 'POST', body: JSON.stringify({ host, username, password }) }),
  logout: () => request(backends.smoke, '/api/jira/logout', { method: 'POST' }),
  setJql: (jql, savedQueryName) =>
    request(backends.smoke, '/api/jira/jql', { method: 'PUT', body: JSON.stringify({ jql, savedQueryName }) }),
  refresh: () => request(backends.smoke, '/api/jira/refresh', { method: 'POST' }),
  saveQuery: (name, jql) =>
    request(backends.smoke, '/api/jira/queries', { method: 'POST', body: JSON.stringify({ name, jql }) }),
  deleteQuery: (name) =>
    request(backends.smoke, '/api/jira/queries/delete', { method: 'POST', body: JSON.stringify({ name }) }),
  setColumn: (key, visible) =>
    request(backends.smoke, '/api/jira/columns', { method: 'PUT', body: JSON.stringify({ key, visible }) }),
  setColumnPreset: (preset) =>
    request(backends.smoke, '/api/jira/columns/preset', { method: 'PUT', body: JSON.stringify({ preset }) }),
  setColumnView: (key, view) =>
    request(backends.smoke, '/api/jira/column-view', { method: 'PUT', body: JSON.stringify({ key, view }) }),
  setColor: (kind, name, color) =>
    request(backends.smoke, '/api/jira/colors', { method: 'PUT', body: JSON.stringify({ kind, name, color }) }),
  setPinned: (taskId, pinned) =>
    request(backends.smoke, '/api/jira/pin', { method: 'PUT', body: JSON.stringify({ taskId, pinned }) }),
  toggleTimer: (taskId) =>
    request(backends.smoke, '/api/jira/timer/toggle', { method: 'POST', body: JSON.stringify({ taskId }) }),
  correctTime: (taskId, seconds) =>
    request(backends.smoke, '/api/jira/timer/correct', { method: 'POST', body: JSON.stringify({ taskId, seconds }) }),
  correctDay: (date, taskId, seconds) =>
    request(backends.smoke, '/api/jira/timer/correct-day', { method: 'POST', body: JSON.stringify({ date, taskId, seconds }) }),
  logTime: (taskId, description, minutes) =>
    request(backends.smoke, '/api/jira/logtime', { method: 'POST', body: JSON.stringify({ taskId, description, minutes }) }),
}

// --- Git client (runs on the Smoke backend) ---
const gitPost = (url, body) => request(backends.smoke, url, { method: 'POST', body: JSON.stringify(body) })
const gitPut = (url, body) => request(backends.smoke, url, { method: 'PUT', body: JSON.stringify(body) })

export const gitApi = {
  getState: () => request(backends.smoke, '/api/git/state'),
  getRepo: (id) => request(backends.smoke, `/api/git/repo/${id}`),
  getCommitPage: (id, skip, count, query = '', allRefs = false) => gitPost('/api/git/commits', { id, skip, count, query, allRefs }),
  addRepo: (directory) => gitPost('/api/git/repo', { directory }),
  initRepo: (directory) => gitPost('/api/git/repo/init', { directory }),
  cloneRepo: (url, parentDirectory, name) => gitPost('/api/git/repo/clone', { url, parentDirectory, name }),
  closeRepo: (id) => gitPost('/api/git/repo/close', { id }),
  moveRepo: (id, index) => gitPost('/api/git/repo/move', { id, index }),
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
  return `${backends.smoke.base}/api/hoster/stream`
}

// Convenience: probe both backends.
export async function probeBackends() {
  const [manager, smoke] = await Promise.allSettled([
    managerApi.getSettings(),
    smokeApi.ping(),
  ])
  return {
    manager: manager.status === 'fulfilled',
    smoke: smoke.status === 'fulfilled',
  }
}
