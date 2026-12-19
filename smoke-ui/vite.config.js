import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

const BACKEND = 'http://127.0.0.1:5253'

// Two backends:
//  - Automation runs inside Smoke, so /api/v1 and /api both go to http://127.0.0.1:5253
//  - /smoke is the same host, rewritten to the root.
// Proxies are for local `npm run dev`; in production Smoke serves this app.
//
// Smoke only accepts requests whose Origin is its own port (SmokeTokenAuthMiddleware), to
// block cross-site writes. The dev server runs on 5174 and browsers send an Origin header on
// POST/PUT/DELETE, so writes would be rejected with 403. `changeOrigin` only fixes Host, so
// forward the backend's own Origin too - that makes dev behave like production.
function asSameOrigin(proxy) {
  proxy.on('proxyReq', (proxyReq, req) => {
    if (req.headers.origin) proxyReq.setHeader('origin', BACKEND)
  })
}

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5174,
    proxy: {
      '/api': {
        target: BACKEND,
        changeOrigin: true,
        configure: asSameOrigin,
      },
      '/smoke': {
        target: BACKEND,
        changeOrigin: true,
        configure: asSameOrigin,
        rewrite: (path) => path.replace(/^\/smoke/, ''),
      },
    },
  },
})
