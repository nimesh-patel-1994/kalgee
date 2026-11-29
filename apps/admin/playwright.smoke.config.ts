import { defineConfig, devices } from '@playwright/test'

// Smoke (run/run.json, started by smoke.cmd): one sign-in against the app that is already running. No server is started.
// No retries, trace, video or screenshot: a second attempt counts towards the lockout, and the files would hold the password.
// The password is typed into this address, so it must be on this computer.
const baseURL = process.env.SMOKE_BASE ?? 'http://localhost:5173'
if (!['localhost', '127.0.0.1', '[::1]'].includes(new URL(baseURL).hostname)) {
  throw new Error('SMOKE_BASE must be an address on this computer (localhost).')
}

export default defineConfig({
  testDir: './e2e-smoke',
  workers: 1,
  retries: 0,
  reporter: [['list']],
  outputDir: 'test-results/smoke',
  preserveOutput: 'never', // the page snapshot of a failed run can show typed values
  use: { baseURL, trace: 'off', screenshot: 'off', video: 'off' },
  projects: [{ name: 'chrome', use: { ...devices['Desktop Chrome'], channel: 'chrome' } }],
})
