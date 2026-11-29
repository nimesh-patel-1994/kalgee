// Journey J-4 and the WB-1.1.4 acceptance criteria against the real API, database and Mailpit.
// Needs the same LIVE_* variables as access.live.spec.ts. Throwaway stack only: it changes and deletes companies.
import { execFileSync } from 'node:child_process'
import { randomBytes } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, request, test, type APIRequestContext, type APIResponse, type Browser, type Page } from '@playwright/test'

const env = (name: string) => {
  const value = process.env[name]
  if (!value) throw new Error(`${name} is not set`)
  return value
}
test.skip(!process.env.LIVE_SUPER_EMAIL, 'needs a live throwaway stack (LIVE_* variables)')
test.describe.configure({ mode: 'serial' })

const BASE = process.env.LIVE_BASE ?? 'http://localhost:5183'
const RUN = randomBytes(3).toString('hex')
const SYSTEM_ADMIN_ROLE = '01900000-0000-7000-8000-000000000001'
const mail = (who: string) => `${who}-${RUN}@verify.example.test`
const staffPhrase = `t-${randomBytes(18).toString('base64url')}`
const sql = (query: string) =>
  execFileSync('docker', ['exec', env('LIVE_DB_CONTAINER'), 'psql', '-U', 'kalgee', '-d', 'kalgee_dev', '-v', 'ON_ERROR_STOP=1', '-qtAc', query], {
    encoding: 'utf8',
    stdio: ['ignore', 'pipe', 'pipe'],
  }).trim()

// One client address per caller: the API trusts X-Forwarded-For from the loopback dev proxy (rate limits are per address).
let address = 0
const nextAddress = () => `10.30.${process.pid % 200}.${++address}`

interface Caller {
  api: APIRequestContext
  userId: string
  refreshToken: string
}

async function apiSignIn(identifier: string, password: string) {
  const anonymous = await request.newContext({ baseURL: BASE, extraHTTPHeaders: { 'X-Forwarded-For': nextAddress() } })
  const answer = await anonymous.post('/v1/auth/login', {
    data: { identifier, password, clientType: 'mobile', device: { name: 'verify device', platform: 'android' } },
  })
  return { answer, anonymous }
}

async function caller(identifier: string, password: string): Promise<Caller> {
  const { answer } = await apiSignIn(identifier, password)
  expect(answer.status(), await answer.text()).toBe(200)
  const body = await answer.json()
  const api = await request.newContext({
    baseURL: BASE,
    extraHTTPHeaders: { Authorization: `Bearer ${body.accessToken}`, 'X-Forwarded-For': nextAddress() },
  })
  return { api, userId: body.user.id, refreshToken: body.refreshToken }
}

async function device(browser: Browser) {
  const context = await browser.newContext({ baseURL: BASE, extraHTTPHeaders: { 'X-Forwarded-For': nextAddress() } })
  const page = await context.newPage()
  const bad: string[] = []
  page.on('response', (r) => {
    const path = new URL(r.url()).pathname
    if (path.startsWith('/v1/') && (r.status() === 404 || r.status() >= 500)) bad.push(`${r.status()} ${path}`)
  })
  return { context, page, bad }
}

async function signIn(page: Page, identifier: string, password: string) {
  await page.getByLabel('Email or mobile number').fill(identifier)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
}

async function signedIn(browser: Browser, identifier: string, password: string) {
  const d = await device(browser)
  await d.page.goto('/login')
  await signIn(d.page, identifier, password)
  await expect(d.page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  return d
}

const menu = (page: Page) => page.getByRole('navigation', { name: 'Main' })

async function expectNoViolations(page: Page, state: string) {
  await page.evaluate(() => Promise.allSettled(document.getAnimations().filter((a) => a.effect?.getTiming().iterations !== Infinity).map((a) => a.finished)))
  await page.waitForTimeout(400)
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze()
  expect(result.violations.map((v) => `${state}: ${v.id} (${v.impact})`)).toEqual([])
}

async function mailLink(to: string): Promise<string> {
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

async function ok<T = Record<string, never>>(response: Promise<import('@playwright/test').APIResponse>, status = 200): Promise<T> {
  const answer = await response
  const text = await answer.text()
  expect(answer.status(), `${answer.url()} ${text}`).toBe(status)
  return (text ? JSON.parse(text) : {}) as T
}

/** Appends the GSTIN check character to the first 14 characters. */
const completeGstin = (body: string) => {
  const chars = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ'
  const sum = [...body].reduce((total, c, i) => {
    const product = chars.indexOf(c) * (i % 2 ? 2 : 1)
    return total + Math.floor(product / 36) + (product % 36)
  }, 0)
  return body + chars[(36 - (sum % 36)) % 36]
}

const superPassword = () => env('LIVE_PASSWORD')
const asSuper = () => caller(env('LIVE_SUPER_EMAIL'), superPassword())

const phraseTwo = `n-${randomBytes(18).toString('base64url')}`
const digits = String(parseInt(randomBytes(2).toString('hex'), 16) % 10000).padStart(4, '0')
// Random letters as well: GSTIN and PAN are unique, and the database may be reused between runs.
const tag = Array.from(randomBytes(4), (byte) => String.fromCharCode(65 + (byte % 26))).join('')
const PAN = `Q${tag}${digits}Q`
const GSTIN = completeGstin(`24${PAN}1Z`)
const SAME_PAN_GSTIN = completeGstin(`27${PAN}1Z`)
const BAD_CHECKSUM = GSTIN.slice(0, 14) + (GSTIN[14] === '0' ? '1' : '0')
const NAME = `Sunrise ${RUN}`
const state = { id: '', adminEmail: mail('kiran'), adminPhrase: staffPhrase, staffId: '', staffEmail: mail('ravi') }

const key = () => ({ 'Idempotency-Key': crypto.randomUUID() })
const companyBody = (name: string, gstin: string, pan = gstin.slice(2, 12).toUpperCase()) => ({
  name,
  gstin,
  pan,
  address: { line1: '12 Market Road', city: 'Ahmedabad', pincode: '380001' },
  contactEmail: 'office@verify.example.test',
  contactPhone: '+91 79 4000 0000',
})
const companies = () => sql('select count(*) from companies')

async function fillCompany(page: Page, name: string, gstin: string) {
  await page.getByLabel('Company name').fill(name)
  await page.getByLabel('GSTIN').fill(gstin)
  await page.getByLabel('Address line 1').fill('12 Market Road')
  await page.getByLabel('City').fill('Ahmedabad')
  await page.getByLabel('Pincode').fill('380001')
  await page.getByLabel('Contact email').fill('office@verify.example.test')
  await page.getByLabel('Contact phone').fill('+91 79 4000 0000')
}

async function problem(response: Promise<APIResponse>, status: number, code?: string) {
  const body = await ok<{ code?: string; errors?: Record<string, unknown> }>(response, status)
  if (code) expect(body.code).toBe(code)
  return body
}

async function openCompany(browser: Browser) {
  const d = await signedIn(browser, env('LIVE_SUPER_EMAIL'), superPassword())
  await menu(d.page).getByRole('link', { name: 'Companies' }).click()
  await d.page.getByRole('link', { name: NAME, exact: true }).click()
  await expect(d.page.getByRole('heading', { name: NAME, level: 1 })).toBeVisible()
  return d
}

async function setPassword(page: Page, link: string, password: string) {
  const url = new URL(link)
  await page.goto(url.pathname + url.search)
  await page.getByLabel('New password', { exact: true }).fill(password)
  await page.getByLabel('Confirm new password').fill(password)
  const answered = page.waitForResponse((r) => r.url().endsWith('/v1/auth/reset'))
  await page.getByRole('button', { name: 'Set password' }).click()
  expect([200, 204]).toContain((await answered).status())
}

const bearer = (token: string) =>
  request.newContext({ baseURL: BASE, extraHTTPHeaders: { Authorization: `Bearer ${token}`, 'X-Forwarded-For': nextAddress() } })

test('REQ-085 AC-1 / batch AC 2: an invalid GSTIN shows a field error and saves nothing', async ({ browser }) => {
  const superAdmin = await asSuper()
  const states = await ok<{ items: { code: string }[] }>(superAdmin.api.get('/v1/reference/gst-states?pageSize=100'))
  expect(states.items.map((s) => s.code)).toEqual(expect.arrayContaining(['24', '27']))
  const before = companies()

  const { page, context, bad } = await signedIn(browser, env('LIVE_SUPER_EMAIL'), superPassword())
  const posts: string[] = []
  page.on('request', (r) => r.method() === 'POST' && r.url().endsWith('/v1/platform/companies') && posts.push(r.url()))
  await menu(page).getByRole('link', { name: 'Companies' }).click()
  await page.getByRole('link', { name: 'New company' }).click()
  for (const gstin of [BAD_CHECKSUM, 'NOTAGSTIN', completeGstin(`00${PAN}1Z`)]) {
    await fillCompany(page, NAME, gstin)
    await page.getByRole('button', { name: 'Create company' }).click()
    await expect(page.getByLabel('GSTIN'), gstin).toHaveAttribute('aria-invalid', 'true')
  }
  await expectNoViolations(page, 'company form with errors')
  expect(posts).toEqual([])

  for (const gstin of [BAD_CHECKSUM, 'NOTAGSTIN', completeGstin(`40${PAN}1Z`)]) {
    const body = await problem(superAdmin.api.post('/v1/platform/companies', { data: companyBody(NAME, gstin, PAN), headers: key() }), 400)
    expect(Object.keys(body.errors ?? {}), gstin).toContain('gstin')
  }
  await problem(superAdmin.api.post('/v1/platform/companies', { data: companyBody(NAME, GSTIN, 'ABCDE1234F'), headers: key() }), 400)
  expect(companies()).toBe(before)
  expect(bad).toEqual([])
  await context.close()
})

test('REQ-006 AC-1 AC-2 / batch AC 1 / J-4: create a company; the same GSTIN or PAN is refused @smoke', async ({ browser }) => {
  const { page, context, bad } = await signedIn(browser, env('LIVE_SUPER_EMAIL'), superPassword())
  await menu(page).getByRole('link', { name: 'Companies' }).click()
  await page.getByRole('link', { name: 'New company' }).click()
  await fillCompany(page, NAME, GSTIN.toLowerCase())
  await expect(page.getByLabel('PAN', { exact: true })).toHaveValue(PAN)
  await expect(page.getByLabel('State')).toHaveValue('Gujarat')
  await page.getByRole('button', { name: 'Create company' }).click()
  await expect(page.getByRole('heading', { name: NAME, level: 1 })).toBeVisible()
  state.id = sql(`select id from companies where gstin='${GSTIN}'`)
  expect(sql(`select state_code||'|'||status||'|'||pan from companies where id='${state.id}'`)).toBe(`24|trial|${PAN}`)
  await expectNoViolations(page, 'company detail')

  const before = companies()
  await menu(page).getByRole('link', { name: 'Companies' }).click()
  await expectNoViolations(page, 'company list')
  await page.getByRole('link', { name: 'New company' }).click()
  await fillCompany(page, `Copy ${RUN}`, GSTIN)
  await page.getByRole('button', { name: 'Create company' }).click()
  await expect(page.getByText('Another company already uses this GSTIN.')).toBeVisible()
  const superAdmin = await asSuper()
  await problem(superAdmin.api.post('/v1/platform/companies', { data: companyBody(`Copy ${RUN}`, GSTIN.toLowerCase()), headers: key() }), 409, 'gstin-taken')
  await problem(superAdmin.api.post('/v1/platform/companies', { data: companyBody(`Copy ${RUN}`, SAME_PAN_GSTIN), headers: key() }), 409, 'pan-taken')
  expect(companies()).toBe(before)

  // Two concurrent creates with one GSTIN: one wins.
  const twin = completeGstin(`24T${tag}${digits}T1Z`)
  const answers = await Promise.all(
    [0, 1].map((i) => superAdmin.api.post('/v1/platform/companies', { data: companyBody(`Twin ${i} ${RUN}`, twin), headers: key() })),
  )
  expect(answers.map((a) => a.status()).sort()).toEqual([201, 409])
  expect(sql(`select count(*) from companies where gstin='${twin}'`)).toBe('1')
  // The browser's own 409 is expected; no 404 or 5xx.
  expect(bad).toEqual([])
  await context.close()
})

test('REQ-005 AC-1 / batch AC 3 / J-4: one Company Admin, a second is refused; the invite sets a password and signs in', async ({ browser }) => {
  const { page, context, bad } = await openCompany(browser)
  await page.getByRole('tab', { name: 'Company Admin' }).click()
  await expect(page.getByText('This company has no Company Admin yet.')).toBeVisible()
  // The empty state may be a 404 of getCompanyAdmin by contract.
  expect(bad.filter((b) => !/^404 .*\/admin$/.test(b))).toEqual([])
  bad.length = 0
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await page.getByLabel('Full name').fill('Kiran Patel')
  await page.getByLabel('Email').fill(state.adminEmail)
  await page.getByRole('combobox', { name: 'Admin role' }).click()
  await page.getByRole('option', { name: /full/i }).first().click()
  await page.getByRole('button', { name: 'Create Admin' }).click()
  await expect(page.getByRole('button', { name: 'Reset credentials' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Create Admin' })).toHaveCount(0)
  await expectNoViolations(page, 'company admin tab')

  const superAdmin = await asSuper()
  const second = { fullName: 'Second Admin', email: mail('second'), adminRoleId: SYSTEM_ADMIN_ROLE }
  await problem(superAdmin.api.post(`/v1/platform/companies/${state.id}/admin`, { data: second, headers: key() }), 409, 'company-admin-exists')
  expect(sql(`select count(*) from users where company_id='${state.id}' and role_kind='company_admin'`)).toBe('1')
  // Concurrent creates on a company without an Admin.
  const twin = sql(`select id from companies where name like 'Twin % ${RUN}'`)
  const answers = await Promise.all(
    [0, 1].map((i) =>
      superAdmin.api.post(`/v1/platform/companies/${twin}/admin`, { data: { ...second, email: mail(`race-${i}`) }, headers: key() }),
    ),
  )
  expect(answers.map((a) => a.status()).sort()).toEqual([201, 409])
  expect(sql(`select count(*) from users where company_id='${twin}' and role_kind='company_admin'`)).toBe('1')
  expect(bad).toEqual([])
  await context.close()

  expect((await apiSignIn(state.adminEmail, state.adminPhrase)).answer.status()).toBe(401)
  const guest = await device(browser)
  await setPassword(guest.page, await mailLink(state.adminEmail), state.adminPhrase)
  await guest.page.goto('/login')
  await signIn(guest.page, state.adminEmail, state.adminPhrase)
  await expect(guest.page.getByTestId('company-name')).toHaveText(NAME)
  await expect(menu(guest.page).getByRole('link', { name: 'Roles' })).toBeVisible()
  await expect(menu(guest.page).getByRole('link', { name: 'Companies' })).toHaveCount(0)
  expect(guest.bad).toEqual([])
  await guest.context.close()

  const admin = await caller(state.adminEmail, state.adminPhrase)
  await ok(admin.api.get('/v1/platform/companies'), 403)
  await ok(admin.api.patch(`/v1/platform/companies/${state.id}`, { data: { version: 1, gstin: SAME_PAN_GSTIN } }), 403)
  await ok(admin.api.post(`/v1/platform/companies/${state.id}/impersonation`, { data: { reason: 'not allowed to do this' } }), 403)
  const role = await ok<{ id: string }>(
    admin.api.post('/v1/roles', { data: { name: `Viewer ${RUN}`, permissions: [{ module: 'staff', actions: ['view'] }] }, headers: key() }),
    201,
  )
  const staff = await ok<{ id: string }>(
    admin.api.post('/v1/staff', { data: { fullName: 'Ravi Shah', email: state.staffEmail, roleIds: [role.id] }, headers: key() }),
    201,
  )
  state.staffId = staff.id
})

test('REQ-007 AC-1 / batch AC 4: a change made through login-as names the Super Admin and the company', async ({ browser }) => {
  const { page, context, bad } = await openCompany(browser)
  const detail = page.url()
  const banner = page.getByRole('region', { name: 'Login as a company' })
  let token = ''
  page.on('response', async (r) => {
    if (r.url().endsWith('/impersonation') && r.request().method() === 'POST') token = (await r.json()).accessToken
  })
  const start = async () => {
    await page.getByRole('button', { name: 'Log in as this company' }).click()
    await page.getByLabel('Reason').fill('Support: correct a staff name')
    await page.getByRole('button', { name: 'Start login-as' }).click()
    await expect(banner).toContainText(`You are acting as ${NAME} (Super Admin). Every change is recorded.`)
  }
  await start()
  await expectNoViolations(page, 'login-as dashboard')
  await menu(page).getByRole('link', { name: 'Staff' }).click()
  await page.getByRole('link', { name: 'Ravi Shah', exact: true }).click()
  await expect(banner).toBeVisible()
  await page.getByLabel('Full name').fill('Ravi K Shah')
  await page.getByRole('button', { name: /^Save/ }).click()
  await expect.poll(() => sql(`select full_name from users where id='${state.staffId}'`)).toBe('Ravi K Shah')
  const history = page.getByRole('button', { name: 'History' })
  const link = page.getByRole('link', { name: 'Ravi K Shah', exact: true })
  await expect(history.or(link).first()).toBeVisible()
  if (!(await history.isVisible())) await link.click()
  await history.click()
  const drawer = page.getByRole('dialog', { name: 'History' })
  await expect(drawer).toContainText('via login-as')
  const superName = sql(`select full_name from users where role_kind='super_admin' limit 1`)
  await expect(drawer).toContainText(`by ${superName}`)
  await expectNoViolations(page, 'history under login-as')
  await page.keyboard.press('Escape')
  const superId = sql(`select id from users where role_kind='super_admin' limit 1`)
  expect(
    sql(`select count(*) from audit_log where entity_id='${state.staffId}' and actor_user_id='${superId}' and company_id='${state.id}'
         and via_impersonation and actor_role_kind='super_admin' and changes::text like '%Ravi K Shah%'`),
  ).toBe('1')
  // The Company Admin sees the same attribution.
  const admin = await caller(state.adminEmail, state.adminPhrase)
  const log = await (await admin.api.get(`/v1/audit-log?entityId=${state.staffId}`)).text()
  expect(log).toContain(superName)

  // Review F1: the own account is out of reach of the login-as token.
  const acting = await bearer(token)
  await ok(acting.get('/v1/me'))
  const own = sql(`select id from user_sessions where user_id='${superId}' and revoked_at is null and company_id is null limit 1`)
  const mine = () =>
    sql(`select password_hash||full_name||(select count(*) from user_sessions where user_id='${superId}' and revoked_at is null) from users where id='${superId}'`)
  const unchanged = mine()
  const refused: [string, () => Promise<APIResponse>][] = [
    ['change-password', () => acting.post('/v1/auth/change-password', { data: { currentPassword: superPassword(), newPassword: phraseTwo } })],
    ['logout-all', () => acting.post('/v1/auth/logout-all')],
    ['sessions list', () => acting.get('/v1/auth/sessions')],
    ['session delete', () => acting.delete(`/v1/auth/sessions/${own}`)],
    ['PATCH /me', () => acting.patch('/v1/me', { data: { version: 1, fullName: 'Changed' } })],
    ['push token put', () => acting.put('/v1/devices/current/push-token', { data: { token: 'x'.repeat(40), platform: 'android' } })],
    ['push token delete', () => acting.delete('/v1/devices/current/push-token')],
    ['platform list', () => acting.get('/v1/platform/companies')],
    ['nested login-as', () => acting.post(`/v1/platform/companies/${state.id}/impersonation`, { data: { reason: 'nested login as' } })],
  ]
  for (const [name, call] of refused) expect((await call()).status(), name).toBe(403)
  expect(mine()).toBe(unchanged)
  expect((await acting.post('/v1/auth/refresh', { data: {} })).status()).not.toBe(200)

  // End returns to the company detail and kills the token.
  await banner.getByRole('button', { name: 'End' }).click()
  await expect(page.getByRole('heading', { name: NAME, level: 1 })).toBeVisible()
  expect(page.url()).toBe(detail)
  await expect(banner).toHaveCount(0)
  expect((await acting.get('/v1/me')).status()).toBe(401)
  expect(await page.evaluate(() => localStorage.length + sessionStorage.length)).toBe(0)

  // Review F5: signing out while acting ends the login-as session first.
  token = ''
  await start()
  await expect.poll(() => token).not.toBe('')
  const calls: string[] = []
  page.on('request', (r) => r.method() === 'POST' && calls.push(new URL(r.url()).pathname))
  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: 'Sign out' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  expect(calls.filter((c) => c.includes('logout') || c.includes('impersonation'))).toEqual(['/v1/platform/impersonation/end', '/v1/auth/logout'])
  expect((await (await bearer(token)).get('/v1/me')).status()).toBe(401)
  expect(sql(`select count(*) from user_sessions where user_id='${superId}' and company_id is not null and revoked_at is null`)).toBe('0')
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  expect(sql(`select count(*) from audit_log where company_id='${state.id}' and action ilike '%impersonation%'`)).toBe('4')
  expect(bad).toEqual([])
  await context.close()
})

test('REQ-005 AC-2 / J-4: suspend cuts access at once and reactivate restores it', async ({ browser }) => {
  const admin = await caller(state.adminEmail, state.adminPhrase)
  await ok(admin.api.get('/v1/staff'))
  const open = await signedIn(browser, state.adminEmail, state.adminPhrase)
  const { page, context, bad } = await openCompany(browser)
  const change = async (button: string, confirm: string, reason: string) => {
    await page.getByRole('button', { name: button, exact: true }).click()
    const dialog = page.getByRole('dialog').or(page.getByRole('alertdialog'))
    await dialog.getByLabel('Reason').fill(reason)
    await expectNoViolations(page, `${button} dialog`)
    await dialog.getByRole('button', { name: confirm }).click()
    await expect(dialog).toHaveCount(0)
  }
  await change('Suspend', 'Suspend company', 'Invoice unpaid')
  await expect(page.getByRole('button', { name: 'Reactivate', exact: true })).toBeVisible()
  expect([401, 403]).toContain((await admin.api.get('/v1/staff')).status())
  expect([401, 403]).toContain((await admin.api.get('/v1/me')).status())
  const refresh = await admin.api.post('/v1/auth/refresh', { data: { refreshToken: admin.refreshToken, clientType: 'mobile' } })
  expect([401, 403]).toContain(refresh.status())
  const attempt = await apiSignIn(state.adminEmail, state.adminPhrase)
  expect(attempt.answer.status()).toBe(403)
  expect((await attempt.answer.json()).code).toBe('company-suspended')
  await open.page.reload()
  await expect(open.page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  await signIn(open.page, state.adminEmail, state.adminPhrase)
  await expect(open.page.getByRole('alert')).toContainText(/suspended/i)
  await page.getByRole('tab', { name: 'Status history' }).click()
  await expect(page.getByRole('table')).toContainText('Invoice unpaid')
  await expectNoViolations(page, 'status history')

  await change('Reactivate', 'Reactivate company', 'Payment received')
  await expect(page.getByRole('button', { name: 'Suspend', exact: true })).toBeVisible()
  await expect(page.getByRole('table')).toContainText('Payment received')
  const again = await caller(state.adminEmail, state.adminPhrase)
  await ok(again.api.get('/v1/staff'))
  await open.page.goto('/login')
  await signIn(open.page, state.adminEmail, state.adminPhrase)
  await expect(open.page.getByTestId('company-name')).toHaveText(NAME)
  expect(sql(`select count(*) from company_status_history where company_id='${state.id}'`)).toBe('3')
  const superAdmin = await asSuper()
  await problem(
    superAdmin.api.post(`/v1/platform/companies/${state.id}/status`, { data: { action: 'reactivate', reason: 'twice over' } }),
    422,
    'invalid-status-transition',
  )
  await open.context.close()
  expect(bad).toEqual([])
  await context.close()
})

test('REQ-005 AC-3: reset credentials refuses the old password, ends sessions and mails a link', async ({ browser }) => {
  const admin = await caller(state.adminEmail, state.adminPhrase)
  const mails = async () => {
    const found = await (await fetch(`${env('LIVE_MAILPIT')}/api/v1/search?query=${encodeURIComponent(`to:${state.adminEmail}`)}`)).json()
    return (found as { messages: unknown[] }).messages.length
  }
  const before = await mails()
  const { page, context, bad } = await openCompany(browser)
  await page.getByRole('tab', { name: 'Company Admin' }).click()
  await page.getByRole('button', { name: 'Reset credentials' }).click()
  await expectNoViolations(page, 'reset dialog')
  await page.getByRole('button', { name: 'Reset now' }).click()
  await expect.poll(mails, { timeout: 20_000 }).toBe(before + 1)
  expect((await apiSignIn(state.adminEmail, state.adminPhrase)).answer.status()).toBe(401)
  expect((await admin.api.get('/v1/me')).status()).toBe(401)
  const guest = await device(browser)
  await setPassword(guest.page, await mailLink(state.adminEmail), phraseTwo)
  state.adminPhrase = phraseTwo
  await caller(state.adminEmail, state.adminPhrase)
  await guest.context.close()
  expect(bad).toEqual([])
  await context.close()
})

test('REQ-006 AC-3, usage and soft delete: correction audited; a deleted company is hidden, locked out and keeps its GSTIN', async ({ browser }) => {
  const { page, context } = await openCompany(browser)
  await page.getByRole('tab', { name: 'Usage' }).click()
  await expect(page.getByText('Orders this month')).toBeVisible()
  await expectNoViolations(page, 'usage')
  const superAdmin = await asSuper()
  const usage = await ok(superAdmin.api.get(`/v1/platform/companies/${state.id}/usage`))
  expect(usage).toMatchObject({ users: 2, products: 0, storageBytes: 0 })

  const fixed = completeGstin(`24R${tag}${digits}R1Z`)
  await page.getByRole('link', { name: 'Edit', exact: true }).click()
  await expect(page.getByText('Corrections are recorded in the audit trail.').first()).toBeVisible()
  await page.getByLabel('GSTIN').fill(fixed)
  await page.getByLabel('PAN', { exact: true }).fill(fixed.slice(2, 12))
  await page.getByRole('button', { name: /^Save/ }).click()
  await expect(page.getByRole('heading', { name: NAME, level: 1 })).toBeVisible()
  expect(
    sql(`select count(*) from audit_log where entity_id='${state.id}' and actor_role_kind='super_admin' and changes::text like '%${fixed}%' and changes::text like '%${GSTIN}%'`),
  ).toBe('1')

  const admin = await caller(state.adminEmail, state.adminPhrase)
  await page.getByRole('button', { name: 'Delete', exact: true }).click()
  const dialog = page.getByRole('alertdialog')
  await expect(dialog.getByRole('button', { name: 'Delete company' })).toBeDisabled()
  await dialog.getByLabel('Company name').fill(NAME)
  await dialog.getByRole('button', { name: 'Delete company' }).click()
  await expect(dialog).toHaveCount(0)
  expect(sql(`select deleted_at is not null from companies where id='${state.id}'`)).toBe('t')
  const list = await ok<{ items: unknown[] }>(superAdmin.api.get(`/v1/platform/companies?q=${encodeURIComponent(NAME)}`))
  expect(list.items).toEqual([])
  await problem(superAdmin.api.post('/v1/platform/companies', { data: companyBody(`Reuse ${RUN}`, fixed), headers: key() }), 409, 'gstin-taken')
  expect([401, 403]).toContain((await admin.api.get('/v1/me')).status())
  expect([401, 403]).toContain((await apiSignIn(state.adminEmail, state.adminPhrase)).answer.status())
  await context.close()
})
