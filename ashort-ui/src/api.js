// Two backends:
//  - Automation Manager: jobs, sessions, settings, cron (port 5252)
//  - AShort:             native host API (port 5253)
//
// Base URLs. In production the app is served BY AShort, so AShort is
// same-origin and the manager is cross-origin (needs CORS). In dev, Vite
// proxies /api -> 5252 and /ashort -> 5253.

const IS_DEV = import.meta.env.DEV

export const backends = {
  manager: {
    name: 'Automation Manager',
    base: IS_DEV ? '/api/v1' : 'http://127.0.0.1:5252/api/v1',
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
  const base = backend === backends.manager
    ? (IS_DEV ? 'http://127.0.0.1:5252/api/v1' : 'http://127.0.0.1:5252/api/v1')
    : backend.base
  return `${base}${path}`
}

function getToken(backend) {
  try {
    return localStorage.getItem(backend.tokenKey) || null
  } catch {
    return null
  }
}

async function request(backend, url, options = {}) {
  const token = getToken(backend)
  const headers = {
    'Content-Type': 'application/json',
    ...(token ? { Authorization: `Bearer ${token}` } : {}),
    ...options.headers,
  }

  const res = await fetch(`${backend.base}${url}`, { ...options, headers })

  if (!res.ok) {
    const err = await res.json().catch(() => ({ error: { message: res.statusText } }))
    throw new Error(err.error?.message || res.statusText)
  }
  if (res.status === 204) return null
  return res.json()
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

  // Service
  getStatus: () => request(backends.manager, '/service/status'),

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

// --- Service client (AutomationService Windows service) ---
export const serviceApi = {
  getStatus: () => request(backends.ashort, '/api/service/status'),
  start: () => request(backends.ashort, '/api/service/start', { method: 'POST' }),
  stop: () => request(backends.ashort, '/api/service/stop', { method: 'POST' }),
  restart: () => request(backends.ashort, '/api/service/restart', { method: 'POST' }),
  getStartup: () => request(backends.ashort, '/api/service/startup'),
  setStartup: (enabled) =>
    request(backends.ashort, '/api/service/startup', { method: 'PUT', body: JSON.stringify({ enabled }) }),
}

// --- Jira client (runs on the AShort backend) ---
export const jiraApi = {
  getState: () => request(backends.ashort, '/api/jira/state'),
  login: (host, username, password) =>
    request(backends.ashort, '/api/jira/login', { method: 'POST', body: JSON.stringify({ host, username, password }) }),
  logout: () => request(backends.ashort, '/api/jira/logout', { method: 'POST' }),
  setJql: (jql) =>
    request(backends.ashort, '/api/jira/jql', { method: 'PUT', body: JSON.stringify({ jql }) }),
  refresh: () => request(backends.ashort, '/api/jira/refresh', { method: 'POST' }),
  saveQuery: (name, jql) =>
    request(backends.ashort, '/api/jira/queries', { method: 'POST', body: JSON.stringify({ name, jql }) }),
  deleteQuery: (name) =>
    request(backends.ashort, '/api/jira/queries/delete', { method: 'POST', body: JSON.stringify({ name }) }),
  setColumn: (key, visible) =>
    request(backends.ashort, '/api/jira/columns', { method: 'PUT', body: JSON.stringify({ key, visible }) }),
  toggleTimer: (taskId) =>
    request(backends.ashort, '/api/jira/timer/toggle', { method: 'POST', body: JSON.stringify({ taskId }) }),
  logTime: (taskId, description) =>
    request(backends.ashort, '/api/jira/logtime', { method: 'POST', body: JSON.stringify({ taskId, description }) }),
}

// SSE endpoint for live hoster output. Returns the path the UI should open.

export function hosterStreamPath() {
  return `${backends.ashort.base}/api/hoster/stream`
}

// Convenience: probe both backends.
export async function probeBackends() {
  const [manager, ashort] = await Promise.allSettled([
    managerApi.getStatus(),
    ashortApi.ping(),
  ])
  return {
    manager: manager.status === 'fulfilled',
    ashort: ashort.status === 'fulfilled',
  }
}
