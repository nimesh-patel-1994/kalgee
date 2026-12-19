// A small in-memory stand-in for the /v1 API, served through Playwright request interception, so the journeys run
// against the production build without the backend. Shapes follow docs/api-contract.yaml; the data is dummy.
import type { Page, Route } from '@playwright/test'
import type { components } from '../src/api/schema.ts'
import { accessMock, INVITE_TOKEN, type StaffAccount } from './mock-access.ts'
import { billingMock } from './mock-billing.ts'
import { COMPANY_TOKEN, companyMock, OWNER } from './mock-companies.ts'
import { importsMock } from './mock-imports.ts'
import { productImport, stockOfNewProducts } from './mock-journey.ts'
import { mastersMock } from './mock-masters.ts'
import { newCompanyMocks } from './mock-onboarding.ts'
import { productsMock } from './mock-products.ts'
import { platformMock } from './mock-platform.ts'
import { setupMock } from './mock-setup.ts'
import { stockMock } from './mock-stock.ts'
import { salesMock } from '../src/test/sales-fixtures.ts'

// Contract guard for the mock: these bodies are typed by the types generated from docs/api-contract.yaml (the API is
// compared with the same file by BE-T-012), so `npm run typecheck` fails when the mock drifts from the contract.
type Schemas = components['schemas']

export const USER = { email: 'asha@example.test', mobile: '9800000000', password: 'correct-horse-battery' } // secret-scan:ignore (dummy test value or field name, not a secret)
export const RESET_TOKEN = 'reset-token-0123456789abcdef'

const me: Schemas['Me'] = {
  id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0001',
  fullName: 'Asha Verma',
  email: USER.email,
  mobile: `+91${USER.mobile}`,
  photoFileId: null,
  roleKind: 'company_admin',
  company: { id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0101', name: 'Sunrise Foods', status: 'active', logoFileId: null },
  impersonation: null,
  version: 1,
}

const initialSessions = (): Schemas['Session'][] => [
  { id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0201', deviceName: 'Chrome on Windows', platform: 'web', appVersion: null, createdAt: '2026-11-16T08:00:00Z', lastActivityAt: '2026-11-16T09:00:00Z', hasPushToken: false, current: true },
  { id: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0202', deviceName: 'Pixel 8', platform: 'android', appVersion: '1.0.0', createdAt: '2026-11-14T06:30:00Z', lastActivityAt: '2026-11-15T18:45:00Z', hasPushToken: true, current: false },
]

export interface MockApi {
  /** True while the browser "holds the refresh cookie". */
  signedIn: boolean
  password: string
  failedLogins: number
  /** `METHOD path` of every API call, in order. */
  calls: string[]
  /** The server's webhook confirms the online payments that were started. */
  confirmPayments: () => void
  /** The server's offboarding jobs run. */
  runJobs: () => void
  /**
   * The clock moves until the signed-in Company Admin's subscription ends in `days` days (negative: it has ended) and
   * the daily jobs run. Answers the new end date.
   */
  setDaysToEnd: (days: number) => string
  /** The daily stock alert job runs (WB-1.4.3). */
  runAlertJob: () => void
  /** The label PDFs that were asked for (UI-055). */
  labelPrints: components['schemas']['BarcodeLabelRequest'][]
}

export async function mockApi(
  page: Page,
  {
    signedIn = false,
    role = 'company_admin',
    planExpiredAtStaffLimit = false,
    companyInvoice = false,
    mayExport = false,
    newCompany = false,
    stockStaff = false,
    buyerStaff = false,
    productJourney = false,
  }: {
    /** J-8: products are imported from e2e/data, new ones get a stock item and the company usage counts them. */
    productJourney?: boolean
    /** The staff member's role (Sales) may also view and adjust stock (WB-1.4.2). */
    stockStaff?: boolean
    /** The staff member's role may also raise purchase orders from low-stock alerts (WB-2.1.1). */
    buyerStaff?: boolean
    /** The company a Super Admin creates starts empty, and its imports read the demo files of MS-1.3 (J-7). */
    newCompany?: boolean
    /** The signed-in user holds `export` on every module. */
    mayExport?: boolean
    /** The Company Admin has an unpaid invoice and online payment is set up. */
    companyInvoice?: boolean
    signedIn?: boolean
    role?: 'company_admin' | 'super_admin'
    /** The Company Admin's company is `expired` (grace period) and its plan allows no further staff member. */
    planExpiredAtStaffLimit?: boolean
  } = {},
): Promise<MockApi> {
  const access = accessMock({ salesStock: stockStaff, buyer: buyerStaff })
  const platform = platformMock()
  const companies = companyMock({
    offboardingOpen: platform.openFor,
    ...(productJourney && { productCount: () => products.state.products.filter((item) => item.active).length }),
  })
  const fresh = newCompany ? newCompanyMocks({ access, companies, companyId: () => companyAdmin?.record.companyId ?? '' }) : undefined
  const setup = fresh?.setup ?? setupMock()
  const masters = fresh?.masters ?? mastersMock()
  const imports = fresh?.imports ?? importsMock(productJourney ? productImport(() => products.state.products) : undefined)
  const products = productsMock(() => masters.state.defaults)
  const stock = stockMock()
  const sales = salesMock()
  const billing = billingMock({ companyFacts: companies.billingFacts, offboardingOpen: platform.openFor, onPaid: companies.paid })
  if (companyInvoice && me.company) billing.seedCompanyInvoice(me.company.id ?? '', me.company.name ?? '')
  /** The signed-in staff member; undefined while it is the account chosen with `role`. */
  let staffUser: StaffAccount | undefined
  /** The signed-in Company Admin that the Super Admin created. */
  let companyAdmin: (typeof companies.admins)[number] | undefined
  const superAdmin: Schemas['Me'] = { ...me, fullName: OWNER.fullName, email: OWNER.email, roleKind: 'super_admin', company: null }
  const profile = (): Schemas['Me'] => {
    if (companyAdmin) {
      const { id, fullName, email, mobile, version, companyId } = companyAdmin.record
      return { ...me, id, fullName, email, mobile, version, company: companies.summaryOf(companyId) }
    }
    if (staffUser) {
      const { id, fullName, email, mobile, photoFileId, version } = staffUser.record
      return { ...me, id, fullName, email, mobile, photoFileId, version, roleKind: 'staff' }
    }
    if (role === 'super_admin') return superAdmin
    return planExpiredAtStaffLimit && me.company ? { ...me, company: { ...me.company, status: 'expired' } } : me
  }
  const suspended = (companyId: string) => companies.summaryOf(companyId)?.status === 'suspended'
  function setDaysToEnd(days: number) {
    if (!companyAdmin) throw new Error('Sign in as a Company Admin first.')
    const { companyId } = companyAdmin.record
    const result = companies.setDaysToEnd(companyId, days)
    if (result.remind) billing.remind(days)
    // A suspension ends every session of the company.
    if (suspended(companyId)) state.signedIn = false
    return result.endDate
  }
  const state: MockApi = { signedIn, password: USER.password, failedLogins: 0, calls: [], confirmPayments: billing.confirmPayments, runJobs: platform.runJobs, setDaysToEnd, runAlertJob: stock.runAlertJob, labelPrints: products.state.printed }
  let sessions = initialSessions()
  let tokenCount = 0

  const json = (route: Route, status: number, body: unknown, headers: Record<string, string> = {}) =>
    route.fulfill({ status, contentType: status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(body), headers })
  const problem = (route: Route, status: number, code: string, title: string, headers: Record<string, string> = {}) =>
    json(route, status, { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-e2e-1' } satisfies Schemas['Problem'], headers)
  const empty = (route: Route, status: number) => route.fulfill({ status })
  const token = (): Schemas['TokenResponse'] => ({
    accessToken: `access-token-${++tokenCount}`,
    accessTokenExpiresAt: '2026-11-16T09:10:00Z',
    sessionId: '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0201',
    idleTimeoutMinutes: 30,
    user: profile(),
  })

  await page.route('**/v1/**', async (route) => {
    const request = route.request()
    const path = new URL(request.url()).pathname
    const key = `${request.method()} ${path}`
    state.calls.push(key)
    // An uploaded file is not JSON.
    const upload = request.headers()['content-type']?.startsWith('multipart/')
    const body = ((upload ? undefined : request.postDataJSON()) ?? {}) as Record<string, string>
    const authorization = request.headers()['authorization'] ?? ''
    // The 'login as' token works only while that session is open.
    const impersonation = authorization === `Bearer ${COMPANY_TOKEN}` ? companies.impersonation() : null
    const authorised = state.signedIn && (authorization.startsWith('Bearer access-token-') || impersonation !== null)

    switch (key) {
      case 'POST /v1/auth/refresh':
        if (request.headers()['x-requested-with'] !== 'kalgee-admin') return problem(route, 403, 'csrf-header-missing', 'Missing header')
        return state.signedIn ? json(route, 200, token()) : problem(route, 401, 'refresh-token-invalid', 'Sign in again')
      case 'POST /v1/auth/login': {
        if (state.failedLogins >= 5) return problem(route, 429, 'login-locked', 'Too many attempts', { 'Retry-After': '900' })
        const known = [USER.email, USER.mobile, `+91${USER.mobile}`].includes(body.identifier)
        const member = access.staff.find((s) => s.record.email === body.identifier)
        const admin = companies.admins.find((a) => a.record.email === body.identifier && a.password === body.password)
        companyAdmin = admin
        if (body.identifier === OWNER.email && body.password === OWNER.password) {
          role = 'super_admin'
          staffUser = undefined
        } else if (admin) {
          if (suspended(admin.record.companyId)) return problem(route, 403, 'company-suspended', 'Company suspended')
          role = 'company_admin'
          staffUser = undefined
          if (newCompany) masters.state.actorName = admin.record.fullName
        } else if (member?.password === body.password) {
          if (member.record.status !== 'active') return problem(route, 403, 'account-inactive', 'Inactive')
          staffUser = member
        } else if (!known || body.password !== state.password) {
          state.failedLogins++
          return problem(route, 401, 'invalid-credentials', 'Invalid credentials')
        } else {
          role = 'company_admin'
          staffUser = undefined
        }
        state.signedIn = true
        sessions = initialSessions()
        return json(route, 200, token())
      }
      case 'POST /v1/auth/forgot':
        return empty(route, 202)
      case 'POST /v1/auth/reset':
        if (body.token === INVITE_TOKEN && (companies.acceptInvite(body.newPassword) || access.acceptInvite(body.newPassword))) return empty(route, 204)
        if (body.token !== RESET_TOKEN) return problem(route, 400, 'invalid-reset-token', 'Invalid token')
        state.password = body.newPassword // secret-scan:ignore (dummy test value or field name, not a secret)
        state.signedIn = false
        state.failedLogins = 0
        return empty(route, 204)
    }

    if (!authorised) return problem(route, 401, 'unauthenticated', 'Sign in')
    switch (key) {
      case 'GET /v1/me':
        if (!impersonation) return json(route, 200, profile())
        return json(route, 200, { ...superAdmin, company: companies.summaryOf(impersonation.companyId ?? ''), impersonation } satisfies Schemas['Me'])
      case 'POST /v1/auth/logout':
      case 'POST /v1/auth/logout-all':
        state.signedIn = false
        return empty(route, 204)
      case 'GET /v1/auth/sessions':
        return json(route, 200, { page: 1, pageSize: 100, totalCount: sessions.length, hasNextPage: false, items: sessions } satisfies Schemas['PageSession'])
      case 'POST /v1/auth/change-password':
        if (body.currentPassword !== state.password) return problem(route, 422, 'invalid-current-password', 'Wrong password')
        state.password = body.newPassword // secret-scan:ignore (dummy test value or field name, not a secret)
        sessions = sessions.filter((s) => s.current)
        return empty(route, 204)
    }
    if (request.method() === 'DELETE' && path.startsWith('/v1/auth/sessions/')) {
      sessions = sessions.filter((s) => s.id !== path.split('/').pop())
      return empty(route, 204)
    }
    const isSuperAdmin = !staffUser && !companyAdmin && role === 'super_admin'
    const isCompanyAdmin = !staffUser && (Boolean(companyAdmin) || role === 'company_admin')
    const units = impersonation !== null || access.permissionsOf(staffUser ?? role).permissions.some((p) => p.module === 'units')
    if (await setup.handle(route, { company: isCompanyAdmin || impersonation !== null, grants: units })) return
    const mine = impersonation ? access.everything : access.permissionsOf(staffUser ?? role)
    const can = (module: string, action: Schemas['Action']) => mine.permissions.some((p) => p.module === module && p.actions.includes(action))
    if (mayExport && key === 'GET /v1/me/permissions') {
      const permissions = mine.permissions.map((p) => (p.actions.includes('export') ? p : { ...p, actions: [...p.actions, 'export' as const] }))
      return json(route, 200, { ...mine, permissions } satisfies Schemas['MyPermissions'])
    }
    if (await imports.handle(route, { can: (module, action) => (mayExport && action === 'export') || can(module, action) })) return
    if (await products.handle(route, { companyAdmin: isCompanyAdmin && impersonation === null, can })) return
    if (productJourney) stockOfNewProducts(products.state.products, stock.state.items)
    if (await stock.handle(route, { companyAdmin: isCompanyAdmin || impersonation !== null, can, name: impersonation ? OWNER.fullName : profile().fullName })) return
    // WB-2.2.1: customers, sellable products and sales invoices.
    const answer = /^\/v1\/(customers|sales|sales-invoices|customer-receipts|receivables|credit-notes|delivery-challans)(\/|$)/.test(path)
      ? sales.handle(request.method(), path.slice(4), new URL(request.url()).searchParams, body, request.headers()['idempotency-key'] ?? null)
      : undefined
    if (answer?.status === 204) return empty(route, 204)
    if (answer?.contentType) return route.fulfill({ status: answer.status, contentType: answer.contentType, body: answer.body as string })
    if (answer) return json(route, answer.status, answer.body)
    if (await masters.handle(route, { companyAdmin: isCompanyAdmin && impersonation === null, can })) return
    if (await billing.handle(route, { superAdmin: isSuperAdmin, asCompany: impersonation !== null, companyAdmin: isCompanyAdmin })) return
    if (await platform.handle(route, { superAdmin: isSuperAdmin, asCompany: impersonation !== null }, companies)) return
    if (planExpiredAtStaffLimit && key === 'POST /v1/staff') {
      const upgradeHint = 'Upgrade the plan to add more staff, or deactivate a staff member.'
      return json(route, 422, { type: 'urn:kalgee:problem:plan-limit-reached', title: 'Plan limit reached', status: 422, code: 'plan-limit-reached', traceId: 'trace-e2e-1', limit: 'staff', used: 1, max: 1, upgradeHint } satisfies Schemas['Problem'])
    }
    if (companyAdmin && key === 'POST /v1/staff') {
      // shortcut(UI-032): the mock has one staff list for all companies, so all of it counts against this company's limit.
      const max = companies.staffLimit(companyAdmin.record.companyId)
      const used = access.staff.filter((s) => s.record.status !== 'inactive').length
      if (max !== null && max !== undefined && used >= max) {
        const upgradeHint = 'Upgrade the plan to add more staff, or deactivate a staff member.'
        return json(route, 422, { type: 'urn:kalgee:problem:plan-limit-reached', title: 'Plan limit reached', status: 422, code: 'plan-limit-reached', traceId: 'trace-e2e-1', limit: 'staff', used, max, upgradeHint } satisfies Schemas['Problem'])
      }
    }
    if (await companies.handle(route, { superAdmin: isSuperAdmin, asCompany: impersonation !== null })) return
    const handled = impersonation
      ? await access.handle(route, access.everything, { actorName: OWNER.fullName, actorRoleKind: 'super_admin', viaImpersonation: true })
      : await access.handle(route, access.permissionsOf(staffUser ?? role))
    if (handled) return
    return problem(route, 404, 'not-found', 'Not found')
  })
  return state
}
