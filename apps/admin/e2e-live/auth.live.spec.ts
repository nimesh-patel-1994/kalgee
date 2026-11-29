// Journey J-2 and the WB-1.1.2 acceptance criteria against the real API, database and Mailpit.
// Needs: LIVE_EMAIL, LIVE_MOBILE (10 digits), LIVE_PASSWORD of a throwaway account, LIVE_MAILPIT, LIVE_DB_CONTAINER.
// The mobile number is stored on that account (as +91 and the 10 digits) before the tests: no screen sets it for a Super Admin.
// Run this file against a database where that account is the first user (REQ-NFR-002 reads the first password hash).
// Tags: @journey (idle timeout 30 min), @idle (API started with Auth__IdleTimeoutMinutes=2), @lockout (run last).
import { execFileSync } from 'node:child_process'
import { randomBytes } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Browser, type BrowserContext, type Page } from '@playwright/test'

const env = (name: string) => {
  const value = process.env[name]
  if (!value) throw new Error(`${name} is not set`)
  return value
}
const live = Boolean(process.env.LIVE_PASSWORD)
test.skip(!live, 'needs a live throwaway stack (LIVE_* variables)')

const BASE = process.env.LIVE_BASE ?? 'http://localhost:5183'
const COOKIE = '__Secure-kalgee_rt'
const phrase = () => `t-${randomBytes(18).toString('base64url')}`

/** SQL on the throwaway database only. */
const sql = (query: string) =>
  execFileSync('docker', ['exec', env('LIVE_DB_CONTAINER'), 'psql', '-U', 'kalgee', '-d', 'kalgee_dev', '-tAc', query], { encoding: 'utf8' }).trim()

test.beforeAll(() => {
  const mobile = env('LIVE_MOBILE')
  expect(mobile, 'LIVE_MOBILE is 10 digits, without +91').toMatch(/^\d{10}$/)
  sql(`update users set mobile = '+91${mobile}' where lower(email) = lower('${env('LIVE_EMAIL')}')`)
})

// Each context gets its own client address (the API trusts X-Forwarded-For from the loopback dev proxy), so the
// per-address rate limits of one journey do not throttle the next.
let address = 0
const nextAddress = () => `10.20.${process.pid % 200}.${++address}`

async function newDevice(browser: Browser) {
  const context = await browser.newContext({ baseURL: BASE, extraHTTPHeaders: { 'X-Forwarded-For': nextAddress() } })
  const page = await context.newPage()
  return { context, page }
}

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
}

const dashboard = (page: Page) => page.getByRole('heading', { name: 'Dashboard', level: 1 })

async function signedInDevice(browser: Browser, identifier = env('LIVE_MOBILE'), passphrase = env('LIVE_PASSWORD')) {
  const device = await newDevice(browser)
  await device.page.goto('/login')
  await signIn(device.page, identifier, passphrase)
  await expect(dashboard(device.page)).toBeVisible()
  return device
}

const refreshCookie = async (context: BrowserContext) => (await context.cookies(`${BASE}/v1/auth/refresh`)).find((c) => c.name === COOKIE)

async function userMenu(page: Page, item: string) {
  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: item }).click()
  await expect(page.getByRole('menu')).toHaveCount(0)
}

async function expectNoViolations(page: Page, state: string) {
  // Toasts and dialogs animate in; scan the settled page.
  await page.waitForTimeout(400)
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze()
  expect(result.violations.map((v) => `${state}: ${v.id} (${v.impact})`)).toEqual([])
}

async function changePassword(page: Page, current: string, next: string) {
  await page.getByLabel('Current password').fill(current)
  await page.getByLabel('New password', { exact: true }).fill(next)
  await page.getByLabel('Confirm new password').fill(next)
  await page.getByRole('button', { name: 'Change password' }).click()
}

async function resetLink(to: string): Promise<string> {
  const mailpit = env('LIVE_MAILPIT')
  let link = ''
  await expect
    .poll(
      async () => {
        const found = (await (await fetch(`${mailpit}/api/v1/search?query=${encodeURIComponent(`to:${to}`)}`)).json()) as { messages: { ID: string }[] }
        if (!found.messages.length) return false
        const message = (await (await fetch(`${mailpit}/api/v1/message/${found.messages[0].ID}`)).json()) as { Text: string }
        link = /https?:\/\/\S+\/reset-password\?token=[A-Za-z0-9_%-]+/.exec(message.Text)?.[0] ?? ''
        return link !== ''
      },
      { timeout: 20_000 },
    )
    .toBe(true)
  return link
}

test.describe('J-2 live', { tag: '@journey' }, () => {
  test.describe.configure({ mode: 'default' })

  test('REQ-002 AC-1 sign in with the mobile number reaches the dashboard; the browser keeps the __Secure- cookie; reload stays signed in', { tag: ['@smoke', '@cookie'] }, async ({ browser }) => {
    const { context, page } = await newDevice(browser)
    const failures: string[] = []
    page.on('response', (r) => {
      if (r.status() >= 400 && new URL(r.url()).pathname.startsWith('/v1/')) failures.push(`${r.status()} ${r.request().method()} ${new URL(r.url()).pathname}`)
    })
    const healthWithToken: boolean[] = []
    page.on('request', (r) => {
      if (new URL(r.url()).pathname === '/health') healthWithToken.push(Boolean(r.headers()['authorization']))
    })
    await page.goto('/login')
    await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
    await expectNoViolations(page, 'login')

    const answer = page.waitForResponse('**/v1/auth/login')
    await signIn(page, env('LIVE_MOBILE'), env('LIVE_PASSWORD'))
    const login = await answer
    expect(login.status()).toBe(200)
    expect(await login.json()).not.toHaveProperty('refreshToken')
    expect(login.headers()['cache-control']).toContain('no-store')
    const attributes = ((await login.headerValue('set-cookie')) ?? '').replace(/=[^;]*/, '=<value>').toLowerCase()
    for (const part of ['httponly', 'secure', 'samesite=strict', 'path=/v1/auth']) expect(attributes).toContain(part)
    await expect(dashboard(page)).toBeVisible()
    await expect(page.getByTestId('company-name')).toHaveText('Platform administration')

    const first = await refreshCookie(context)
    expect(first, 'the browser stored the __Secure- cookie over http://localhost').toBeDefined()
    expect(first).toMatchObject({ httpOnly: true, secure: true, sameSite: 'Strict', path: '/v1/auth' })
    expect(await page.evaluate(() => document.cookie)).not.toContain(COOKIE)
    expect(await page.evaluate(() => localStorage.length + sessionStorage.length)).toBe(0)

    const refreshed = page.waitForResponse('**/v1/auth/refresh')
    await page.reload()
    expect((await refreshed).status()).toBe(200)
    await expect(dashboard(page)).toBeVisible()
    await expect(page.getByTestId('company-name')).toHaveText('Platform administration')
    const second = await refreshCookie(context)
    expect(second?.value === first?.value, 'the refresh token rotated').toBe(false)
    await page.getByRole('button', { name: 'User menu' }).click()
    await expect(page.getByText(env('LIVE_EMAIL'))).toBeVisible()
    await page.keyboard.press('Escape')

    // Two tabs reloading at once share one cookie: both stay signed in (409 refresh-race is retried).
    const other = await context.newPage()
    await other.goto('/')
    await expect(dashboard(other)).toBeVisible()
    await Promise.all([page.reload(), other.reload()])
    await expect(dashboard(page)).toBeVisible()
    await expect(dashboard(other)).toBeVisible()
    await other.close()

    await userMenu(page, 'Sign out')
    await expect(page).toHaveURL(/\/login$/)
    await expect.poll(async () => await refreshCookie(context)).toBeUndefined()
    await page.goto('/')
    await expect(page).toHaveURL(/\/login$/)
    test.info().annotations.push({ type: 'api-failures', description: failures.join(' | ') || 'none' })
    console.log(`  API answers >= 400 during sign-in, reload and sign-out: ${failures.join(' | ') || 'none'}`)
    console.log(`  dev health polls carrying the bearer token: ${healthWithToken.filter(Boolean).length} of ${healthWithToken.length}`)
    await context.close()
  })

  test('REQ-002 AC-1 sign in with the email address', async ({ browser }) => {
    const { context } = await signedInDevice(browser, env('LIVE_EMAIL'))
    await context.close()
  })

  test('REQ-002 AC-2 forgot password: the Mailpit link sets a new password once, old refused, sessions ended', async ({ browser }) => {
    const original = env('LIVE_PASSWORD')
    const next = phrase()
    const old = await signedInDevice(browser)
    const { context, page } = await newDevice(browser)
    await page.goto('/login')
    await page.getByRole('link', { name: 'Forgot your password?' }).click()
    await expectNoViolations(page, 'forgot')
    await page.getByLabel('Email or mobile number').fill(env('LIVE_EMAIL'))
    await page.getByRole('button', { name: 'Send link' }).click()
    await expect(page.getByRole('status')).toHaveText('If an account exists for this email or mobile, we sent a link.')
    await expectNoViolations(page, 'forgot sent')

    const link = await resetLink(env('LIVE_EMAIL'))
    expect(new URL(link).origin).toBe(BASE)
    await page.goto(link)
    await expect(page.getByRole('heading', { name: 'Set your password' })).toBeVisible()
    await expect(page).toHaveURL(`${BASE}/reset-password`)
    await expectNoViolations(page, 'reset form')
    await page.getByLabel('New password', { exact: true }).fill(next)
    await page.getByLabel('Confirm new password').fill(next)
    await page.getByRole('button', { name: 'Set password' }).click()
    await expect(page.getByRole('status')).toHaveText('Password set. Please sign in.')

    // Every earlier session ended.
    await userMenu(old.page, 'Active sessions')
    await expect(old.page).toHaveURL(/\/login\?reason=expired$/)

    // The link works once.
    await page.goto(link)
    await page.getByLabel('New password', { exact: true }).fill(phrase())
    const reused = await page.getByLabel('New password', { exact: true }).inputValue()
    await page.getByLabel('Confirm new password').fill(reused)
    await page.getByRole('button', { name: 'Set password' }).click()
    await expect(page.getByRole('alert')).toContainText('This link is invalid or has expired.')
    await expectNoViolations(page, 'invalid link')

    await page.goto('/login')
    await signIn(page, env('LIVE_MOBILE'), original)
    await expect(page.getByRole('alert')).toHaveText('The email/mobile number or password is wrong.')
    await expectNoViolations(page, 'login error')
    await expect(page.getByRole('button', { name: 'Sign in' })).toBeEnabled()
    await signIn(page, env('LIVE_MOBILE'), next)
    await expect(dashboard(page)).toBeVisible()

    // Put the starting password back for the following tests (UI-006 success path).
    await userMenu(page, 'Change password')
    await changePassword(page, next, original)
    await expect(page.getByText('Password changed. Other devices were signed out.')).toBeVisible()
    await context.close()
    await old.context.close()
  })

  test('UI-006 change password: wrong current refused; success signs out other devices and keeps this one', async ({ browser }) => {
    const original = env('LIVE_PASSWORD')
    const next = phrase()
    const here = await signedInDevice(browser)
    const there = await signedInDevice(browser)
    await userMenu(here.page, 'Change password')
    await expectNoViolations(here.page, 'change password')
    await changePassword(here.page, phrase(), next)
    await expect(here.page.getByText('The current password is wrong.')).toBeVisible()
    await expectNoViolations(here.page, 'change password error')
    await changePassword(here.page, original, next)
    await expect(here.page.getByText('Password changed. Other devices were signed out.')).toBeVisible()

    await userMenu(there.page, 'Active sessions')
    await expect(there.page).toHaveURL(/\/login\?reason=expired$/)
    await here.page.reload()
    await expect(here.page.getByLabel('Current password')).toBeVisible()
    await changePassword(here.page, next, original)
    await expect(here.page.getByText('Password changed. Other devices were signed out.')).toBeVisible()
    await here.context.close()
    await there.context.close()
  })

  test('REQ-003 AC-3 a mobile device is listed by name and logging it out removes its push token; one-device logout', async ({ browser, playwright }) => {
    sql("update user_sessions set revoked_at = now(), revoke_reason = 'test-cleanup', push_token = null, push_provider = null where revoked_at is null")
    const here = await signedInDevice(browser)
    const there = await signedInDevice(browser)
    const api = await playwright.request.newContext({ baseURL: BASE, extraHTTPHeaders: { 'X-Forwarded-For': nextAddress() } })
    const pushToken = `live-push-${randomBytes(9).toString('hex')}`
    const mobile = await api.post('/v1/auth/login', {
      data: { identifier: env('LIVE_MOBILE'), password: env('LIVE_PASSWORD'), clientType: 'mobile', device: { name: 'Pixel 8 live', platform: 'android', pushToken, pushProvider: 'fcm' } },
    })
    expect(mobile.status()).toBe(200)
    const token = (await mobile.json()) as { sessionId: string; refreshToken: string }
    expect(sql(`select push_token from user_sessions where id = '${token.sessionId}'`)).toBe(pushToken)

    await userMenu(here.page, 'Active sessions')
    await expect(here.page.getByRole('row', { name: /Pixel 8 live/ })).toContainText('Android')
    await expect(here.page.getByText('This device')).toHaveCount(1)
    await expect(here.page.getByRole('row')).toHaveCount(4)
    await expectNoViolations(here.page, 'sessions')

    await here.page.getByRole('button', { name: 'Log out Pixel 8 live' }).click()
    await expect(here.page.getByText('Pixel 8 live')).toHaveCount(0)
    expect(sql(`select coalesce(push_token, 'NULL') || ' ' || (revoked_at is not null) from user_sessions where id = '${token.sessionId}'`)).toBe('NULL true')
    expect((await api.post('/v1/auth/refresh', { data: { refreshToken: token.refreshToken } })).status()).toBe(401)

    // The other browser is untouched by that, until it is logged out itself.
    await there.page.reload()
    await expect(dashboard(there.page)).toBeVisible()
    await here.page.getByRole('row').filter({ hasNotText: 'This device' }).getByRole('button', { name: /^Log out / }).click()
    await expect(here.page.getByText('No other devices are signed in.')).toBeVisible()
    await userMenu(there.page, 'Change password')
    await expect(there.page.getByRole('heading', { name: 'Change password', level: 1 })).toBeVisible()
    await userMenu(there.page, 'Active sessions')
    await expect(there.page).toHaveURL(/\/login\?reason=expired$/)
    await api.dispose()
    await here.context.close()
    await there.context.close()
  })

  test('REQ-003 AC-1 log out from all devices stops both refresh tokens and signs both browsers out', async ({ browser }) => {
    const a = await signedInDevice(browser)
    const b = await signedInDevice(browser)
    const tokenB = (await refreshCookie(b.context))!.value
    const tokenA = (await refreshCookie(a.context))!.value
    await userMenu(a.page, 'Active sessions')
    await a.page.getByRole('button', { name: 'Log out from all devices' }).click()
    await expect(a.page.getByRole('alertdialog')).toBeVisible()
    await expectNoViolations(a.page, 'log out all dialog')
    await a.page.getByRole('alertdialog').getByRole('button', { name: 'Log out everywhere' }).click()
    await expect(a.page).toHaveURL(/\/login$/)
    await expect.poll(async () => await refreshCookie(a.context)).toBeUndefined()

    for (const [device, value] of [[a, tokenA], [b, tokenB]] as const) {
      const response = await device.context.request.post('/v1/auth/refresh', { headers: { 'X-Requested-With': 'kalgee-admin', Cookie: `${COOKIE}=${value}` } })
      expect(response.status()).toBe(401)
    }
    await b.page.reload()
    await expect(b.page).toHaveURL(/\/login/)
    await a.context.close()
    await b.context.close()
  })

  test('REQ-NFR-002 AC-2 the user table holds no readable password', async () => {
    const row = sql('select password_hash from users')
    expect(row.startsWith('$argon2id$v=19$m=19456,t=2,p=1$')).toBe(true)
    expect(sql('select * from users').includes(env('LIVE_PASSWORD'))).toBe(false)
  })
})

test.describe('idle timeout live', { tag: '@idle' }, () => {
  test('REQ-003 AC-2 without activity the user is signed out, in the open tab and by the server for a closed tab', async ({ browser }) => {
    test.setTimeout(240_000)
    const open = await signedInDevice(browser)
    const closed = await signedInDevice(browser)
    const busy = await signedInDevice(browser)
    const closedSession = sql('select id from user_sessions where revoked_at is null order by created_at desc offset 1 limit 1')
    await closed.page.goto('about:blank') // no timer left in the browser: only the server can end it
    const started = Date.now()

    // A third browser stays active (clicks) without calling the API.
    const clicks = setInterval(() => void busy.page.mouse.click(600, 400).catch(() => undefined), 15_000)
    await expect(open.page).toHaveURL(/\/login\?reason=expired$/, { timeout: 150_000 })
    const seconds = Math.round((Date.now() - started) / 1000)
    expect(seconds).toBeGreaterThanOrEqual(105)
    await expect(open.page.getByRole('status')).toHaveText('You were signed out after inactivity.')
    await expectNoViolations(open.page, 'signed out after inactivity')
    await expect.poll(async () => await refreshCookie(open.context)).toBeUndefined()

    await open.page.waitForTimeout(15_000)
    clearInterval(clicks)
    const answer = closed.page.waitForResponse('**/v1/auth/refresh')
    await closed.page.goto('/')
    const refused = await answer
    expect(refused.status()).toBe(401)
    expect(((await refused.json()) as { code: string }).code).toBe('session-expired')
    await expect(closed.page).toHaveURL(/\/login/)
    expect(sql(`select revoke_reason from user_sessions where id = '${closedSession}'`)).toBe('idle-timeout')

    await userMenu(busy.page, 'Active sessions')
    await busy.page.waitForTimeout(2_000)
    console.log(`  open tab signed out after ${seconds} s; browser with clicks but no API call for ${Math.round((Date.now() - started) / 1000)} s ended at ${new URL(busy.page.url()).pathname}${new URL(busy.page.url()).search}`)
    for (const device of [open, closed, busy]) await device.context.close()
  })
})

test.describe('lockout live', { tag: '@lockout' }, () => {
  test('REQ-NFR-002 AC-1 after 5 failed logins the 6th is refused with a clear message, also with the right password', async ({ browser }) => {
    const { context, page } = await newDevice(browser)
    await page.goto('/login')
    for (let attempt = 1; attempt <= 5; attempt++) {
      const answer = page.waitForResponse('**/v1/auth/login')
      await signIn(page, env('LIVE_MOBILE'), phrase())
      // The 5th failure sets the lock; the answers to the first five are the generic one.
      expect((await answer).status()).toBe(401)
      await expect(page.getByRole('button', { name: 'Sign in' })).toBeEnabled()
    }
    const sixth = page.waitForResponse('**/v1/auth/login')
    await signIn(page, env('LIVE_MOBILE'), env('LIVE_PASSWORD'))
    const refused = await sixth
    expect(refused.status()).toBe(429)
    expect(Number(refused.headers()['retry-after'])).toBeGreaterThan(840)
    await expect(page.getByRole('alert')).toHaveText('Too many attempts. Try again in 15 minutes.')
    await expectNoViolations(page, 'locked')
    // The email address of the same account is locked too.
    await expect(page.getByRole('button', { name: 'Sign in' })).toBeEnabled()
    await signIn(page, env('LIVE_EMAIL'), env('LIVE_PASSWORD'))
    await expect(page.getByRole('alert')).toHaveText('Too many attempts. Try again in 15 minutes.')
    await context.close()
  })
})
