// Smoke sign-in (UI-019, WB-1.1.5) against the running app: sign in, see the dashboard, sign out. It changes no data
// (the session it opens is ended again). Credentials come only from SMOKE_EMAIL and SMOKE_PASSWORD.
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { expect, test } from '@playwright/test'

// Five failed sign-ins lock an account; the count starts again 15 minutes after the last failure. After a failed run the
// next attempt therefore waits that long, so smoke alone can never lock the account.
const WAIT_MS = 15 * 60_000
const MARKER = 'node_modules/.cache/smoke-signin-failed'

test('sign in, see the dashboard, sign out @smoke', async ({ page }) => {
  const email = process.env.SMOKE_EMAIL
  const secret = process.env.SMOKE_PASSWORD
  // A skipped test would let run/smoke.ps1 report PASS, so leaving the sign-in out has to be asked for.
  test.skip(process.env.SMOKE_SKIP_SIGNIN === '1', 'SMOKE_SKIP_SIGNIN=1: the sign-in was not checked')
  if (!email || !secret) {
    throw new Error('The sign-in was not checked: set SMOKE_EMAIL and SMOKE_PASSWORD (or SMOKE_SKIP_SIGNIN=1 to leave it out on purpose). Nothing was sent.')
  }
  const failedAt = existsSync(MARKER) ? Number(readFileSync(MARKER, 'utf8')) : 0
  expect(
    Date.now() - failedAt >= WAIT_MS,
    `The last smoke sign-in failed less than 15 minutes ago; not trying again, to keep the account unlocked. Check SMOKE_EMAIL and SMOKE_PASSWORD, then wait or delete apps/admin/${MARKER}.`,
  ).toBe(true)

  await page.goto('/login')
  await page.getByLabel('Email or mobile number').fill(email)
  const field = page.getByLabel('Password', { exact: true })
  await expect(field).toBeVisible()
  // Playwright's own error text repeats the typed value: replace it.
  await field.fill(secret).catch(() => {
    throw new Error('The password could not be typed into the sign-in form.')
  })
  const answer = page.waitForResponse((r) => new URL(r.url()).pathname === '/v1/auth/login')
  await page.getByRole('button', { name: 'Sign in' }).click()
  const status = (await answer).status()
  if (status !== 200) {
    mkdirSync('node_modules/.cache', { recursive: true })
    writeFileSync(MARKER, String(Date.now()))
  }
  expect(status, 'status of the sign-in answer (401: wrong credentials, 403: account or company not active, 429: locked or too many requests)').toBe(200)
  rmSync(MARKER, { force: true })
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()

  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: 'Sign out' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
})
