import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Two backends:
//  - Automation Manager (jobs/sessions/settings): http://127.0.0.1:5252
//  - AShort (native host API, toast, info):        http://127.0.0.1:5253
// Proxies are for local `npm run dev`; in production AShort serves this app
// and calls to the manager go cross-origin (manager must send CORS headers).
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5174,
    proxy: {
      '/api': {
        target: 'http://127.0.0.1:5252',
        changeOrigin: true,
      },
      '/ashort': {
        target: 'http://127.0.0.1:5253',
        changeOrigin: true,
        rewrite: (path) => path.replace(/^\/ashort/, ''),
      },
    },
  },
})
