import { fileURLToPath, URL } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vitest/config'

// Im Dev-Betrieb läuft die API hinter dem Vite-Proxy. Für den Browser ist alles same-origin,
// dadurch gilt der HttpOnly-Refresh-Cookie (SameSite=Strict, Pfad /api/auth) ohne CORS-Tricks.
const apiTarget = process.env.VITE_API_PROXY_TARGET ?? 'http://localhost:5272'

export default defineConfig({
  plugins: [vue(), tailwindcss()],
  resolve: {
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  server: {
    port: 5173,
    strictPort: true,
    proxy: { '/api': { target: apiTarget, changeOrigin: false } },
  },
  test: {
    environment: 'jsdom',
    include: ['src/**/*.test.ts'],
    globals: false,
  },
})
