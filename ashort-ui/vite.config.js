import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Two backends:
//  - Automation runs inside AShort, so /api/v1 and /api both go to http://127.0.0.1:5253
//  - /ashort is the same host, rewritten to the root.
// Proxies are for local `npm run dev`; in production AShort serves this app.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5174,
    proxy: {
      '/api': {
        target: 'http://127.0.0.1:5253',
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
