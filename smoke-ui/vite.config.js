import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Two backends:
//  - Automation runs inside Smoke, so /api/v1 and /api both go to http://127.0.0.1:5253
//  - /smoke is the same host, rewritten to the root.
// Proxies are for local `npm run dev`; in production Smoke serves this app.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5174,
    proxy: {
      '/api': {
        target: 'http://127.0.0.1:5253',
        changeOrigin: true,
      },
      '/smoke': {
        target: 'http://127.0.0.1:5253',
        changeOrigin: true,
        rewrite: (path) => path.replace(/^\/smoke/, ''),
      },
    },
  },
})
