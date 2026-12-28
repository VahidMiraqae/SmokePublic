import { backends, request } from '../api.js'

// Bearings client (runs on the Smoke backend).
export const bearingApi = {
  list: (needs = {}) => request(backends.smoke, `/api/bearings?${new URLSearchParams(Object.entries(needs).filter(([, v]) => v !== null && v !== ''))}`),
  recommend: (needs) => request(backends.smoke, '/api/bearings/recommend', { method: 'POST', body: JSON.stringify(needs) }),
  shortlist: () => request(backends.smoke, '/api/bearings/shortlist'),
  keep: (id, note) => request(backends.smoke, '/api/bearings/shortlist', { method: 'POST', body: JSON.stringify({ id, note }) }),
  remove: (id) => request(backends.smoke, `/api/bearings/shortlist/${encodeURIComponent(id)}`, { method: 'DELETE' }),
}
