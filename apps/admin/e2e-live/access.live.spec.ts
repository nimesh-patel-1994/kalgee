// Journey J-3 and the WB-1.1.3 acceptance criteria against the real API, database and Mailpit.
// Needs: LIVE_SUPER_EMAIL, LIVE_PASSWORD (the seeded Super Admin of a THROWAWAY stack), LIVE_MAILPIT, LIVE_DB_CONTAINER.
// No API creates companies or Company Admins yet (WB-1.1.4), so they are inserted by SQL: never point this at a database you keep.
import { execFileSync } from 'node:child_process'
import { randomBytes } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, request, test, type APIRequestContext, type Browser, type Page } from '@playwright/test'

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
const letters = (count: number) => Array.from(randomBytes(count), (byte) => String.fromCharCode(65 + (byte % 26))).join('')
const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhWMrLAAAAABJRU5ErkJggg==', 'base64')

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

/** In-app navigation, so the test does not depend on a reload. */
const go = (page: Page, path: string) =>
  page.evaluate((to) => {
    history.pushState({}, '', to)
    dispatchEvent(new PopStateEvent('popstate'))
  }, path)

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

interface Grant {
  module: string
  actions: string[]
}
interface Role {
  id: string
  name: string
  version: number
  permissions: Grant[]
}

const state = {
  companyA: '',
  companyB: '',
  adminA: mail('admin-a'),
  adminB: mail('admin-b'),
  staff: mail('meena'),
  noExportRole: '',
  noExportGrants: [] as Grant[],
  viewerRole: '',
  staffId: '',
  staffPhoto: '',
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

test('setup: Super Admin defines a Company Admin role without export; two companies are seeded (REQ-001 level 1)', async () => {
  const superAdmin = await asSuper()
  const modules = await ok<{ items: { code: string; allowedActions: string[] }[] }>(superAdmin.api.get('/v1/modules?pageSize=100'))
  state.noExportGrants = modules.items.map((m) => ({ module: m.code, actions: m.allowedActions.filter((a) => a !== 'export') }))
  const role = await ok<Role>(superAdmin.api.post('/v1/platform/admin-roles', { data: { name: `No export ${RUN}`, permissions: state.noExportGrants } }), 201)
  state.noExportRole = role.id

  // Since the CompanyManagement migration a company needs GSTIN, PAN, state and contact details.
  const seed = (name: string, email: string, adminRole: string) => {
    // Random PAN letters: GSTIN and PAN are unique, and the database may be reused between runs.
    const gstin = completeGstin(`24${letters(5)}${String(randomBytes(2).readUInt16BE() % 10000).padStart(4, '0')}Z1Z`)
    const company = sql(
      `insert into companies (id,name,status,gstin,pan,state_code,address_line1,city,pincode,contact_email,contact_phone,currency,timezone,fy_start_month,created_at,updated_at)
       values (gen_random_uuid(),'${name}','active','${gstin}','${gstin.slice(2, 12)}','24','1 Seed Road','Surat','395003','seed@verify.example.test','+91 261 400 0000','INR','Asia/Kolkata',4,now(),now()) returning id`,
    )
    // The Super Admin's password hash is copied, so the seeded admin signs in with the same throwaway password.
    sql(`insert into users (id,company_id,role_kind,full_name,email,password_hash,status,admin_role_id,created_at,updated_at)
         select gen_random_uuid(),'${company}','company_admin','Admin ${name}','${email}',password_hash,'active','${adminRole}',now(),now()
         from users where role_kind='super_admin' limit 1`)
    return company
  }
  state.companyA = seed(`Alpha ${RUN}`, state.adminA, state.noExportRole)
  state.companyB = seed(`Beta ${RUN}`, state.adminB, SYSTEM_ADMIN_ROLE)
})

test('REQ-001 AC-2 a Company Admin without export cannot grant export, in the screen or by the API @smoke', async ({ browser }) => {
  const { page, context, bad } = await signedIn(browser, state.adminA, superPassword())
  await expect(menu(page).getByRole('link', { name: 'Staff' })).toBeVisible()
  await expect(menu(page).getByRole('link', { name: 'Roles' })).toBeVisible()
  await menu(page).getByRole('link', { name: 'Roles' }).click()
  await page.getByRole('link', { name: 'Add role' }).click()
  await page.getByLabel('Name').fill('Viewer')
  const exportBox = page.getByRole('checkbox', { name: 'Products: Export' })
  await expect(exportBox).toHaveAttribute('aria-disabled', 'true')
  await exportBox.click({ force: true })
  await expect(exportBox).not.toBeChecked()
  await page.getByRole('checkbox', { name: 'Staff: View' }).click()
  await page.getByRole('checkbox', { name: 'Products: View' }).click()
  await expectNoViolations(page, 'role form')
  await page.getByRole('button', { name: 'Save role' }).click()
  await expect(page.getByRole('link', { name: 'Viewer', exact: true })).toBeVisible()

  // Editing the role: export stays disabled.
  await page.getByRole('link', { name: 'Viewer', exact: true }).click()
  await expect(page.getByRole('checkbox', { name: 'Products: Export' })).toHaveAttribute('aria-disabled', 'true')
  expect(bad).toEqual([])
  await context.close()

  const admin = await caller(state.adminA, superPassword())
  const roles = await ok<{ items: Role[] }>(admin.api.get('/v1/roles?q=Viewer'))
  state.viewerRole = roles.items[0].id
  const role = await ok<Role>(admin.api.get(`/v1/roles/${state.viewerRole}`))
  const withExport = [...role.permissions.filter((p) => p.module !== 'products'), { module: 'products', actions: ['view', 'export'] }]
  for (const refusedCall of [
    admin.api.put(`/v1/roles/${role.id}`, { data: { name: 'Viewer', version: role.version, permissions: withExport } }),
    admin.api.post('/v1/roles', { data: { name: 'Exporter', permissions: withExport } }),
  ]) {
    const problem = await ok<{ code: string; refused: unknown }>(refusedCall, 422)
    expect(problem.code).toBe('permission-not-grantable')
    expect(problem.refused).toEqual([{ module: 'products', action: 'export' }])
  }
  expect((await ok<Role>(admin.api.get(`/v1/roles/${role.id}`))).permissions).toEqual(role.permissions)
  expect(sql(`select count(*) from role_permissions where company_id='${state.companyA}' and action='export'`)).toBe('0')
})

test('J-3 staff invite email, set password, sign in', async ({ browser }) => {
  const admin = await signedIn(browser, state.adminA, superPassword())
  await menu(admin.page).getByRole('link', { name: 'Staff' }).click()
  await admin.page.getByRole('link', { name: 'Add staff' }).click()
  await admin.page.getByLabel('Full name').fill('Meena Iyer')
  await admin.page.getByLabel('Email').fill(state.staff)
  await admin.page.getByRole('checkbox', { name: 'Viewer' }).click()
  await expectNoViolations(admin.page, 'staff form')
  await admin.page.getByRole('button', { name: 'Add staff member' }).click()
  await expect(admin.page.getByRole('row', { name: /Meena Iyer/ })).toContainText('Invitation sent')
  expect(admin.bad).toEqual([])
  await admin.context.close()
  state.staffId = sql(`select id from users where email='${state.staff}'`)

  const early = await apiSignIn(state.staff, staffPhrase)
  expect(early.answer.status()).toBe(401)
  expect((await early.answer.json()).code).toBe('invalid-credentials')

  const link = await mailLink(state.staff)
  expect(link.startsWith(`${BASE}/reset-password?token=`)).toBe(true)
  const { page, context } = await device(browser)
  await page.goto(link)
  await page.getByLabel('New password', { exact: true }).fill(staffPhrase)
  await page.getByLabel('Confirm new password').fill(staffPhrase)
  await page.getByRole('button', { name: 'Set password' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  await signIn(page, state.staff, staffPhrase)
  await expect(page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  expect(sql(`select status from users where id='${state.staffId}'`)).toBe('active')
  await context.close()
})

test('REQ-001 AC-1 view-only staff sees no create, edit or delete control and the API answers 403', async ({ browser }) => {
  const { page, context, bad } = await device(browser)
  await page.goto('/login')
  await signIn(page, state.staff, staffPhrase)
  await expect(menu(page).getByRole('link', { name: 'Staff' })).toBeVisible()
  await expect(menu(page).getByRole('link', { name: 'Roles' })).toHaveCount(0)
  await menu(page).getByRole('link', { name: 'Staff' }).click()
  await expect(page.getByRole('link', { name: 'Meena Iyer', exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Add staff' })).toHaveCount(0)
  await expect(page.getByRole('link', { name: /^Edit/ })).toHaveCount(0)
  await expect(page.getByRole('button', { name: /^(Deactivate|Activate|Delete)/ })).toHaveCount(0)
  await expectNoViolations(page, 'restricted staff list')
  await page.getByRole('link', { name: 'Meena Iyer', exact: true }).click()
  await expect(page.getByLabel('Full name')).toBeDisabled()
  await expect(page.getByRole('button', { name: /Save|History|Delete|Deactivate/ })).toHaveCount(0)
  for (const path of ['/roles', '/roles/new', `/roles/${state.viewerRole}`, '/staff/new', '/platform/admin-roles']) {
    await go(page, path)
    await expect(page.getByText("You don't have access to this page."), path).toBeVisible()
  }
  await expectNoViolations(page, '403 page')
  const me = page.waitForResponse((r) => new URL(r.url()).pathname === '/v1/me')
  await page.reload()
  expect((await me).status()).toBe(200)
  await expect(page.getByText("You don't have access to this page.")).toBeVisible()
  expect(bad).toEqual([])
  await context.close()

  const staff = await caller(state.staff, staffPhrase)
  const mine = await ok<{ permissions: Grant[] }>(staff.api.get('/v1/me/permissions'))
  expect(mine.permissions.map((p) => `${p.module}:${p.actions.join(',')}`).sort()).toEqual(['products:view', 'staff:view'])
  await ok(staff.api.get('/v1/me'))
  await ok(staff.api.get('/v1/staff'))
  await ok(staff.api.get(`/v1/staff/${state.staffId}`))
  const grants = [{ module: 'staff', actions: ['view'] }]
  const refused = {
    createStaff: staff.api.post('/v1/staff', { data: { fullName: 'X', email: mail('x'), roleIds: [state.viewerRole] } }),
    updateStaff: staff.api.patch(`/v1/staff/${state.staffId}`, { data: { version: 1, fullName: 'X' } }),
    deactivate: staff.api.post(`/v1/staff/${state.staffId}/deactivate`, { data: { version: 1 } }),
    activate: staff.api.post(`/v1/staff/${state.staffId}/activate`, { data: { version: 1 } }),
    listRoles: staff.api.get('/v1/roles'),
    getRole: staff.api.get(`/v1/roles/${state.viewerRole}`),
    createRole: staff.api.post('/v1/roles', { data: { name: 'X', permissions: grants } }),
    updateRole: staff.api.put(`/v1/roles/${state.viewerRole}`, { data: { name: 'X', version: 1, permissions: grants } }),
    deleteRole: staff.api.delete(`/v1/roles/${state.viewerRole}`),
    audit: staff.api.get('/v1/audit-log'),
    adminRoles: staff.api.get('/v1/platform/admin-roles'),
  }
  for (const [name, call] of Object.entries(refused)) expect((await call).status(), name).toBe(403)
  // Repeats are audited once a minute per user and route, and every answer stays 403.
  for (let i = 0; i < 3; i++) expect((await staff.api.get('/v1/audit-log')).status()).toBe(403)
  expect(
    sql(`select count(*) from audit_log where actor_user_id='${staff.userId}' and action ilike '%denied%' and changes::text like '%audit-log%'`),
  ).toBe('1')
  const anonymous = await request.newContext({ baseURL: BASE })
  expect((await anonymous.get('/v1/staff')).status()).toBe(401)
})

test('profile: the staff member changes name and photo; size and type limits hold (BE-015, UI-012)', async ({ browser }) => {
  const { page, context, bad } = await signedIn(browser, state.staff, staffPhrase)
  await page.getByRole('button', { name: 'User menu' }).click()
  await page.getByRole('menuitem', { name: /profile/i }).click()
  await expect(page.getByLabel('Full name')).toHaveValue('Meena Iyer')
  const file = page.locator('input[type="file"]')
  await file.setInputFiles({ name: 'big.png', mimeType: 'image/png', buffer: Buffer.concat([PNG, Buffer.alloc(3 * 1024 * 1024)]) })
  await expect(page.getByText(/larger than 2 MB/)).toBeVisible()
  await file.setInputFiles({ name: 'me.png', mimeType: 'image/png', buffer: PNG })
  await expect(page.getByRole('img', { name: 'Profile preview' })).toBeVisible()
  await page.getByLabel('Full name').fill('Meena R Iyer')
  await page.getByRole('button', { name: 'Save profile' }).click()
  await expect(page.getByText('Profile saved.')).toBeVisible()
  await expectNoViolations(page, 'profile')
  await page.reload()
  await expect(page.getByLabel('Full name')).toHaveValue('Meena R Iyer')
  await expect(page.getByRole('img', { name: 'Profile preview' })).toBeVisible()
  expect(bad).toEqual([])
  await context.close()

  const staff = await caller(state.staff, staffPhrase)
  const me = await ok<{ photoFileId: string; fullName: string }>(staff.api.get('/v1/me'))
  state.staffPhoto = me.photoFileId
  const download = await staff.api.get(`/v1/files/${me.photoFileId}`)
  expect(download.status()).toBe(200)
  expect(download.headers()['content-type']).toBe('image/png')
  expect(download.headers()['x-content-type-options']).toBe('nosniff')
  expect(Buffer.compare(await download.body(), PNG)).toBe(0)
  const upload = (buffer: Buffer) =>
    staff.api.post('/v1/files', { multipart: { purpose: 'avatar', file: { name: 'a.png', mimeType: 'image/png', buffer } } })
  await ok(upload(Buffer.concat([PNG, Buffer.alloc(1_500_000)])), 201)
  const tooLarge = await ok<{ maxBytes: number }>(upload(Buffer.concat([PNG, Buffer.alloc(3 * 1024 * 1024)])), 413)
  expect(tooLarge.maxBytes).toBe(2 * 1024 * 1024)
  await ok(upload(Buffer.from('MZ\x90\x00 not an image')), 415)
})

test('REQ-004 AC-1 / REQ-NFR-005 AC-1 every create and edit has an audit entry with who, when, old and new values, shown with no edit control', async ({ browser }) => {
  const started = Date.now() - 5_000
  const { page, context, bad } = await signedIn(browser, state.adminA, superPassword())
  await menu(page).getByRole('link', { name: 'Staff' }).click()
  await page.getByRole('link', { name: /^Edit Meena/ }).click()
  await page.getByLabel('Full name').fill('Meena Rao')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByRole('row', { name: /Meena Rao/ })).toBeVisible()
  await page.getByRole('link', { name: /^Edit Meena/ }).click()
  await page.getByRole('button', { name: 'History' }).click()
  const drawer = page.getByRole('dialog', { name: 'History' })
  await expect(drawer).toContainText(`by Admin Alpha ${RUN}`)
  await expect(drawer).toContainText('Meena R Iyer')
  await expect(drawer).toContainText('Meena Rao')
  await expect(drawer).toContainText('Create')
  await expect(drawer).toContainText('hidden')
  await expect(drawer.locator('time').first()).toBeVisible()
  await expect(drawer.locator('input, textarea, select')).toHaveCount(0)
  await expect(drawer.getByRole('button', { name: /edit|delete|save/i })).toHaveCount(0)
  expect(await drawer.innerText()).not.toContain('argon2')
  await expectNoViolations(page, 'history drawer')
  expect(bad).toEqual([])
  await context.close()

  const admin = await caller(state.adminA, superPassword())
  interface Entry {
    actorUserId: string
    actorName: string
    occurredAt: string
    action: string
    entityType: string
    changes: Record<string, { old?: unknown; new?: unknown }>
  }
  const history = await ok<{ items: Entry[] }>(admin.api.get(`/v1/audit-log?entityId=${state.staffId}&pageSize=100`))
  const edit = history.items.find((e) => e.changes?.fullName?.new === 'Meena Rao')!
  expect(edit).toMatchObject({ actorUserId: admin.userId, actorName: `Admin Alpha ${RUN}` })
  expect(edit.changes.fullName.old).toBe('Meena R Iyer')
  expect(Date.parse(edit.occurredAt)).toBeGreaterThan(started)

  const role = await ok<Role>(admin.api.get(`/v1/roles/${state.viewerRole}`))
  await ok(admin.api.put(`/v1/roles/${role.id}`, { data: { name: 'Viewer', description: 'Read only', version: role.version, permissions: role.permissions } }))
  const roleHistory = await ok<{ items: Entry[] }>(admin.api.get(`/v1/audit-log?entityId=${role.id}`))
  expect(roleHistory.items.length).toBeGreaterThanOrEqual(2)
  expect(roleHistory.items[0].changes.description.new).toBe('Read only')
  expect(roleHistory.items.every((e) => e.actorUserId === admin.userId)).toBe(true)

  // The profile change by the staff member and the seeded Super Admin's admin role are recorded too.
  expect(sql(`select count(*) from audit_log where entity_id='${state.staffId}' and actor_user_id='${state.staffId}' and changes ? 'photoFileId'`)).not.toBe('0')
  expect(sql(`select count(*) from audit_log where entity_id='${state.noExportRole}' and actor_role_kind='super_admin' and company_id is null`)).not.toBe('0')
  expect(sql(`select count(*) from audit_log where changes::text like '%argon2%' or changes::text like '%${staffPhrase}%'`)).toBe('0')
  await ok(admin.api.get('/v1/audit-log?from=2024-01-01T00:00:00Z&to=2026-01-01T00:00:00Z'), 400)

  // Append-only, with no session bypass (review F1).
  const before = sql('select count(*) from audit_log')
  for (const attack of [
    `update audit_log set action='x'`,
    `delete from audit_log`,
    `truncate audit_log`,
    `set kalgee.purge = 'on'; delete from audit_log`,
  ]) {
    expect(() => sql(attack), attack).toThrow(/append-only/)
  }
  expect(sql('select count(*) from audit_log')).toBe(before)
})

test('tenant isolation: company B cannot read or change anything of company A, and the reverse (SEC-BE-006)', async () => {
  const adminA = await caller(state.adminA, superPassword())
  const adminB = await caller(state.adminB, superPassword())
  const roleB = await ok<Role>(adminB.api.post('/v1/roles', { data: { name: 'Viewer', permissions: [{ module: 'staff', actions: ['view'] }] } }), 201)
  const listB = await ok<{ items: { id: string }[] }>(adminB.api.get('/v1/staff?pageSize=100'))
  expect(listB.items.map((s) => s.id)).not.toContain(state.staffId)
  const rolesB = await ok<{ items: { id: string }[] }>(adminB.api.get('/v1/roles?pageSize=100'))
  expect(rolesB.items.map((r) => r.id)).toEqual([roleB.id])
  const grants = [{ module: 'staff', actions: ['view'] }]
  const crossing = {
    getStaff: adminB.api.get(`/v1/staff/${state.staffId}`),
    updateStaff: adminB.api.patch(`/v1/staff/${state.staffId}`, { data: { version: 1, fullName: 'Taken' } }),
    deactivate: adminB.api.post(`/v1/staff/${state.staffId}/deactivate`, { data: { version: 1 } }),
    activate: adminB.api.post(`/v1/staff/${state.staffId}/activate`, { data: { version: 1 } }),
    getRole: adminB.api.get(`/v1/roles/${state.viewerRole}`),
    updateRole: adminB.api.put(`/v1/roles/${state.viewerRole}`, { data: { name: 'Taken', version: 1, permissions: grants } }),
    deleteRole: adminB.api.delete(`/v1/roles/${state.viewerRole}`),
    assignRole: adminB.api.post('/v1/staff', { data: { fullName: 'Cross', email: mail('cross'), roleIds: [state.viewerRole] } }),
    file: adminB.api.get(`/v1/files/${state.staffPhoto}`),
    photo: adminB.api.patch('/v1/me', {
      data: { version: (await ok<{ version: number }>(adminB.api.get('/v1/me'))).version, photoFileId: state.staffPhoto },
    }),
  }
  // PATCH /me answers 400 for any file that is not the caller's company photo (the contract lists no 404 there).
  for (const [name, call] of Object.entries(crossing)) expect((await call).status(), name).toBe(name === 'photo' ? 400 : 404)
  for (const query of [`entityId=${state.staffId}`, `actorUserId=${adminA.userId}`]) {
    expect((await ok<{ totalCount?: number; items: unknown[] }>(adminB.api.get(`/v1/audit-log?${query}`))).items).toEqual([])
  }
  const logB = await ok<{ items: { companyId: string }[] }>(adminB.api.get('/v1/audit-log?pageSize=100'))
  expect(logB.items.length).toBeGreaterThan(0)
  expect([...new Set(logB.items.map((e) => e.companyId))]).toEqual([state.companyB])
  await ok(adminA.api.get(`/v1/roles/${roleB.id}`), 404)
  // A forged company header changes nothing.
  expect((await adminB.api.get(`/v1/staff/${state.staffId}`, { headers: { 'X-Company-Id': state.companyA } })).status()).toBe(404)
  expect(sql(`select full_name || '|' || status from users where id='${state.staffId}'`)).toBe('Meena Rao|active')
})

test('REQ-001 AC-3 deactivating a staff user revokes every session and refuses sign-in; activate restores it', async ({ browser }) => {
  const phone = await caller(state.staff, staffPhrase)
  const web = await signedIn(browser, state.staff, staffPhrase)
  const admin = await signedIn(browser, state.adminA, superPassword())
  await menu(admin.page).getByRole('link', { name: 'Staff' }).click()
  await admin.page.getByRole('button', { name: 'Deactivate Meena Rao' }).click()
  await expectNoViolations(admin.page, 'deactivate dialog')
  await admin.page.getByRole('button', { name: 'Deactivate staff member' }).click()
  await expect(admin.page.getByRole('row', { name: /Meena Rao/ })).toContainText('Inactive')

  expect((await phone.api.get('/v1/me')).status()).toBe(401)
  const refresh = await phone.api.post('/v1/auth/refresh', { data: { refreshToken: phone.refreshToken }, headers: { Authorization: '' } })
  expect(refresh.status()).toBe(401)
  expect(sql(`select count(*) from user_sessions where user_id='${state.staffId}' and revoked_at is null`)).toBe('0')
  await web.page.reload()
  await expect(web.page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  await signIn(web.page, state.staff, staffPhrase)
  await expect(web.page.getByRole('alert')).toHaveText('Your account is not active. Contact your administrator.')

  await admin.page.getByRole('button', { name: /^Activate Meena/ }).click()
  const confirm = admin.page.getByRole('alertdialog').getByRole('button', { name: /^Activate/ })
  if (await confirm.isVisible().catch(() => false)) await confirm.click()
  await expect(admin.page.getByRole('row', { name: /Meena Rao/ })).toContainText('Active')
  await signIn(web.page, state.staff, staffPhrase)
  await expect(web.page.getByRole('heading', { name: 'Dashboard', level: 1 })).toBeVisible()
  await web.context.close()
  await admin.context.close()
})

test('reducing the admin role reaches staff on the next request; system and used admin roles are protected (UI-014, review F2)', async ({ browser }) => {
  const superAdmin = await asSuper()
  const staff = await caller(state.staff, staffPhrase)
  await ok(staff.api.get('/v1/staff'))
  const role = await ok<Role>(superAdmin.api.get(`/v1/platform/admin-roles/${state.noExportRole}`))
  const reduced = role.permissions.filter((p) => p.module !== 'staff')
  await ok(superAdmin.api.put(`/v1/platform/admin-roles/${role.id}`, { data: { name: role.name, version: role.version, permissions: reduced } }))
  await ok(staff.api.get('/v1/staff'), 403)
  const inUse = await ok<{ code: string }>(superAdmin.api.delete(`/v1/platform/admin-roles/${role.id}`), 409)
  expect(inUse.code).toBe('role-in-use')
  const system = await superAdmin.api.delete(`/v1/platform/admin-roles/${SYSTEM_ADMIN_ROLE}`)
  expect((await system.json()).code).toBe('system-role')
  const usedStaffRole = await caller(state.adminA, superPassword())
  expect((await usedStaffRole.api.delete(`/v1/roles/${state.viewerRole}`)).status()).toBe(409)
  await ok(superAdmin.api.get('/v1/me'))
  const admin = await caller(state.adminB, superPassword())
  await ok(admin.api.get('/v1/platform/admin-roles'), 403)

  const { page, context, bad } = await signedIn(browser, env('LIVE_SUPER_EMAIL'), superPassword())
  await go(page, '/platform/admin-roles')
  await expect(page.getByRole('table', { name: 'Company Admin roles' })).toBeVisible()
  await expectNoViolations(page, 'admin roles')
  await page.getByRole('link', { name: 'Company Admin – full' }).click()
  await expect(page.getByText('The system role cannot be changed or deleted.')).toBeVisible()
  await expectNoViolations(page, 'system role')
  expect(bad).toEqual([])
  await context.close()
})
