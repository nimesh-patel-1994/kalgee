import { defineConfig, devices } from '@playwright/test'

// Journeys against the REAL API (own database and Mailpit), never part of the default `npm run e2e`.
// Start a throwaway stack first and pass LIVE_* environment variables; see docs/test-results/WB-1.1.2.md.
// The tests change the password and sign-in state of the account given to them: never point them at a database you keep.
export default defineConfig({
  testDir: './e2e-live',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list']],
  timeout: 90_000,
  use: { baseURL: process.env.LIVE_BASE ?? 'http://localhost:5183' },
  projects: [
    { name: 'chrome', use: { ...devices['Desktop Chrome'], channel: 'chrome' } },
    { name: 'edge', use: { ...devices['Desktop Edge'], channel: 'msedge' } },
  ],
})
