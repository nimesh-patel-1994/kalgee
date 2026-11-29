import { defineConfig, devices } from '@playwright/test'

// Smoke runs against the production build served by `vite preview` (UI-001, WB-1.1.1: "shell loads").
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  // BUG-005: the accessibility journeys scan many screens and ran past 30 s on a CI runner. `github` names a failed test in
  // the run's annotations, which can be read without opening the log.
  timeout: process.env.CI ? 90_000 : 30_000,
  reporter: process.env.CI ? [['list'], ['github']] : [['list']],
  use: { baseURL: 'http://localhost:4173', trace: 'on-first-retry' },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: {
    command: 'npm run build && npm run preview -- --port 4173 --strictPort',
    url: 'http://localhost:4173',
    reuseExistingServer: !process.env.CI,
    timeout: 120_000,
  },
})
