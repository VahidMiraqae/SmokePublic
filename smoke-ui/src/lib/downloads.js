import { backends, request } from '../api.js'

// Downloads client (runs on the Smoke backend) and the numbers its page shows.
export const downloadsApi = {
  list: () => request(backends.smoke, '/api/downloads'),
  add: (body) => request(backends.smoke, '/api/downloads', { method: 'POST', body: JSON.stringify(body) }),
  pause: (id) => request(backends.smoke, `/api/downloads/${id}/pause`, { method: 'POST' }),
  resume: (id) => request(backends.smoke, `/api/downloads/${id}/resume`, { method: 'POST' }),
  reveal: (id) => request(backends.smoke, `/api/downloads/${id}/reveal`, { method: 'POST' }),
  remove: (id) => request(backends.smoke, `/api/downloads/${id}`, { method: 'DELETE' }),
  clearCompleted: () => request(backends.smoke, '/api/downloads/completed', { method: 'DELETE' }),
}
