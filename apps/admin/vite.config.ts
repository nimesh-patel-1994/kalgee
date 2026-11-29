import path from 'node:path'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: {
      '@': path.resolve(__dirname, './src'),
    },
  },
  server: {
    // Same-origin API in development (refresh cookie, no CORS): /v1 and /health go to the API.
    proxy: {
      '/v1': process.env.VITE_API_PROXY ?? 'http://localhost:5000',
      '/health': process.env.VITE_API_PROXY ?? 'http://localhost:5000',
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    // Above the 5 s waits of the setup file: form journeys typed with userEvent take several seconds under load.
    testTimeout: 30_000,
    include: ['src/**/*.test.{ts,tsx}'],
    coverage: {
      provider: 'v8',
      include: ['src/**/*.{ts,tsx}'],
      exclude: ['src/api/schema.ts', 'src/shared/ui/**', 'src/test/**', 'src/main.tsx', '**/*.test.*'],
    },
  },
})
