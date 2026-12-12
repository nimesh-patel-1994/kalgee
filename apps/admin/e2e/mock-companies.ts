// The WB-1.1.4 part of the mock API (companies, Company Admin, 'login as', usage, GST states): in-memory, dummy data,
// with bodies typed by the contract so `npm run typecheck` fails when the mock drifts.
import type { Route } from '@playwright/test'
import type { components } from '../src/api/schema.ts'
import { subscriptionMock } from './mock-subscriptions.ts'

type Schemas = components['schemas']

const uuid = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${String(kind).padStart(2, '0')}${String(n).padStart(2, '0')}`

export const OWNER = { email: 'owner@example.test', password: 'owner-password-1', fullName: 'Platform Owner' } // secret-scan:ignore (dummy test value or field name, not a secret)
export const COMPANY_TOKEN = 'company-token-1'

const states: Schemas['GstState'][] = [
  { code: '24', name: 'Gujarat' },
  { code: '27', name: 'Maharashtra' },
]

export function companyMock({
  offboardingOpen = () => false,
  productCount = () => 0,
}: { offboardingOpen?: (companyId: string) => boolean; /** The active products the usage counter shows. */ productCount?: () => number } = {}) {
  const companies: Schemas['Company'][] = [
    {
      id: uuid(8, 1),
      name: 'Lakshmi Traders and Cold Storage with a long trading name',
      gstin: '27AAPFU0939F1ZV',
      pan: 'AAPFU0939F',
      stateCode: '27',
      stateName: 'Maharashtra',
      status: 'trial',
      adminName: null,
      hasAdmin: false,
      deleted: false,
      createdAt: '2026-11-10T04:15:00Z',
      logoFileId: null,
      address: { line1: '4 Dock Road', line2: null, city: 'Mumbai', pincode: '400001' },
      contactEmail: 'office@lakshmi.example.test',
      contactPhone: '022 4000000',
      currency: 'INR',
      timezone: 'Asia/Kolkata',
      fyStartMonth: 4,
      version: 1,
    },
    {
      id: uuid(8, 2),
      name: 'Old Mill',
      gstin: '24AABCO1234M1Z5',
      pan: 'AABCO1234M',
      stateCode: '24',
      stateName: 'Gujarat',
      status: 'suspended',
      adminName: null,
      hasAdmin: false,
      deleted: false,
      createdAt: '2026-08-01T04:15:00Z',
      logoFileId: null,
      address: { line1: '9 Mill Lane', line2: null, city: 'Surat', pincode: '395001' },
      contactEmail: 'office@oldmill.example.test',
      contactPhone: '0261 4000000',
      currency: 'INR',
      timezone: 'Asia/Kolkata',
      fyStartMonth: 4,
      version: 4,
    },
  ]
  const history: (Schemas['CompanyStatusHistoryEntry'] & { companyId: string })[] = []
  const admins: { record: Schemas['CompanyAdmin']; password?: string }[] = []
  let impersonation: NonNullable<Schemas['Me']['impersonation']> | null = null
  const subscriptions = subscriptionMock({ ownerName: OWNER.fullName })
  subscriptions.seedEnded(uuid(8, 2))
  /** Companies the Super Admin suspended by hand: a subscription never lifts that. */
  const manuallySuspended = new Set<string>()

  function changeStatus(company: Schemas['Company'], toStatus: Schemas['Company']['status'], reason: string) {
    history.unshift({ id: uuid(9, history.length + 1), companyId: company.id, fromStatus: company.status, toStatus, reason, changedByName: OWNER.fullName, changedAt: new Date().toISOString() })
    Object.assign(company, { status: toStatus, version: company.version + 1 })
  }

  /** The company status follows the subscription; a manual suspension stays. */
  function follow(company: Schemas['Company'], status: Schemas['Company']['status'], reason: string) {
    if (status !== company.status && !(company.status === 'suspended' && manuallySuspended.has(company.id))) changeStatus(company, status, reason)
  }

  /** The daily jobs for one company, with the clock moved so that its subscription ends in `days` days. */
  function setDaysToEnd(companyId: string, days: number) {
    const result = subscriptions.setDaysToEnd(companyId, days)
    const company = companies.find((c) => c.id === companyId)
    if (company && result.status) follow(company, result.status, 'Subscription')
    return result
  }

  /** A paid invoice. */
  function paid(companyId: string, periodEnd: string) {
    const status = subscriptions.paidThrough(companyId, periodEnd)
    const company = companies.find((c) => c.id === companyId)
    if (company && status) follow(company, status, 'Payment received')
  }

  const pageOf = <T>(url: URL, items: T[]) => {
    const page = Number(url.searchParams.get('page') ?? 1)
    const pageSize = Number(url.searchParams.get('pageSize') ?? 25)
    return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: items.slice((page - 1) * pageSize, page * pageSize) }
  }

  /** Answers a signed-in request of this part of the API; false when the path is not one of it. */
  async function handle(route: Route, caller: { superAdmin: boolean; asCompany: boolean }): Promise<boolean> {
    const request = route.request()
    const url = new URL(request.url())
    const method = request.method()
    const parts = url.pathname.split('/').slice(2) // after /v1
    const path = parts.join('/')
    const reply = async (status: number, body?: unknown) => {
      await route.fulfill({ status, contentType: status >= 400 ? 'application/problem+json' : 'application/json', body: body === undefined ? '' : JSON.stringify(body) })
      return true
    }
    const problem = (status: number, code: string, title: string) =>
      reply(status, { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-e2e-3' } satisfies Schemas['Problem'])

    if (path === 'reference/gst-states') return reply(200, pageOf(url, states) satisfies Schemas['PageGstState'])
    if (path === 'platform/impersonation/end') {
      if (!caller.asCompany) return problem(403, 'forbidden', 'Forbidden')
      impersonation = null
      return reply(204)
    }
    if (parts[0] !== 'platform' || (parts[1] !== 'companies' && parts[1] !== 'plans')) return false
    // Platform routes refuse company users and impersonation tokens.
    if (!caller.superAdmin || caller.asCompany) return problem(403, 'forbidden', 'Forbidden')
    if (parts[1] === 'plans') return subscriptions.handle(route, parts, undefined, () => {})

    const [, , id, sub, action] = parts
    if (!id) {
      if (method === 'POST') {
        const body = request.postDataJSON() as Schemas['CompanyCreate']
        if (companies.some((c) => c.gstin === body.gstin)) return problem(409, 'gstin-taken', 'Taken')
        const { initialStatus = 'trial', currency = 'INR', timezone = 'Asia/Kolkata', fyStartMonth = 4, ...profile } = body
        const stateCode = body.gstin.slice(0, 2)
        const company: Schemas['Company'] = {
          ...profile,
          id: uuid(8, companies.length + 1),
          currency,
          timezone,
          fyStartMonth,
          stateCode,
          stateName: states.find((s) => s.code === stateCode)?.name,
          status: initialStatus,
          adminName: null,
          hasAdmin: false,
          deleted: false,
          createdAt: new Date().toISOString(),
          version: 1,
        }
        companies.push(company)
        history.unshift({ id: uuid(9, history.length + 1), companyId: company.id, toStatus: company.status, reason: 'Company created', changedByName: OWNER.fullName, changedAt: new Date().toISOString() })
        return reply(201, company satisfies Schemas['Company'])
      }
      const q = url.searchParams.get('q')?.toLowerCase()
      const status = url.searchParams.get('status')
      const found = companies.filter(
        (c) => (url.searchParams.get('includeDeleted') === 'true' || !c.deleted) && (!status || c.status === status) && (!q || `${c.name} ${c.gstin}`.toLowerCase().includes(q)),
      )
      return reply(200, pageOf(url, found) satisfies Schemas['PageCompanySummary'])
    }

    const company = companies.find((c) => c.id === id)
    if (!company) return problem(404, 'not-found', 'Not found')
    // As the server: 'login as' of a deleted company is "not found", and an open offboarding request refuses changes.
    if (sub === 'impersonation' && company.deleted) return problem(404, 'not-found', 'Not found')
    if (method !== 'GET' && (!sub || ['admin', 'subscription', 'impersonation'].includes(sub)) && offboardingOpen(id)) {
      return problem(422, 'offboarding-open', 'Being offboarded')
    }
    if (!sub) return reply(200, company satisfies Schemas['Company'])
    const admin = admins.find((a) => a.record.companyId === id)

    if (sub === 'admin') {
      if (method === 'POST' && !action) {
        if (admin) return problem(409, 'company-admin-exists', 'This company already has a Company Admin.')
        const body = request.postDataJSON() as Schemas['CompanyAdminCreate']
        const record: Schemas['CompanyAdmin'] = {
          id: uuid(10, admins.length + 1),
          companyId: id,
          fullName: body.fullName,
          email: body.email,
          mobile: body.mobile ?? null,
          status: 'invited',
          adminRoleId: body.adminRoleId,
          adminRoleName: 'Company Admin – full',
          lastLoginAt: null,
          version: 1,
        }
        admins.push({ record })
        Object.assign(company, { adminName: record.fullName, hasAdmin: true })
        return reply(201, record)
      }
      return admin ? reply(200, admin.record satisfies Schemas['CompanyAdmin']) : problem(404, 'not-found', 'Not found')
    }
    if (sub === 'subscription') {
      return subscriptions.handle(route, parts, company, (status, reason) => follow(company, status, reason))
    }
    if (sub === 'status') {
      const body = request.postDataJSON() as Schemas['CompanyStatusChange']
      if (body.action === 'suspend') {
        manuallySuspended.add(id)
        changeStatus(company, 'suspended', body.reason)
        return reply(200, company)
      }
      const follows = offboardingOpen(id) ? { refusal: 'An offboarding request is open.', status: undefined } : subscriptions.reactivation(id)
      if (follows.refusal) {
        return reply(422, { type: 'urn:kalgee:problem:invalid-status-transition', title: 'Not possible', status: 422, code: 'invalid-status-transition', detail: follows.refusal, traceId: 'trace-e2e-3' } satisfies Schemas['Problem'])
      }
      // Without a subscription status the API restores the status the company had before it was suspended (history is newest first).
      const before = history.find((h) => h.companyId === id && h.toStatus === 'suspended')?.fromStatus
      manuallySuspended.delete(id)
      changeStatus(company, follows.status ?? before ?? 'active', body.reason)
      return reply(200, company)
    }
    if (sub === 'status-history') {
      return reply(200, pageOf(url, history.filter((h) => h.companyId === id)) satisfies Schemas['PageCompanyStatusHistory'])
    }
    if (sub === 'usage') {
      return reply(200, { users: admin ? 1 : 0, products: productCount(), ordersThisMonth: 0, storageBytes: 0 } satisfies Schemas['CompanyUsage'])
    }
    if (sub === 'impersonation') {
      const expiresAt = new Date(Date.now() + 30 * 60_000).toISOString()
      impersonation = { companyId: id, companyName: company.name, expiresAt }
      return reply(201, { accessToken: COMPANY_TOKEN, expiresAt, companyId: id, companyName: company.name } satisfies Schemas['ImpersonationToken'])
    }
    return problem(404, 'not-found', 'Not found')
  }

  /** The company of a Me body. */
  const summaryOf = (companyId: string): Schemas['Me']['company'] => {
    const company = companies.find((c) => c.id === companyId)
    return company ? { id: company.id, name: company.name, status: company.status, logoFileId: null } : null
  }

  /** The invite link of an invited Company Admin sets the first password. */
  function acceptInvite(password: string) {
    const admin = admins.findLast((a) => a.record.status === 'invited')
    if (!admin) return false
    admin.password = password // secret-scan:ignore (dummy test value or field name, not a secret)
    admin.record = { ...admin.record, status: 'active' }
    return true
  }

  /** What an invoice needs to know about a company. */
  const billingFacts = (companyId: string) => {
    const company = companies.find((c) => c.id === companyId)
    return company && { name: company.name, stateCode: company.stateCode, subscription: subscriptions.latest(companyId) }
  }

  const nameOf = (companyId: string) => companies.find((c) => c.id === companyId)?.name

  /** Offboarding suspends the company. */
  const suspend = (companyId: string, reason: string) => {
    const company = companies.find((c) => c.id === companyId)
    if (!company) return
    manuallySuspended.add(companyId)
    changeStatus(company, 'suspended', reason)
  }

  /** The staff limit of the company's subscription; null or undefined is unlimited. */
  const staffLimit = (companyId: string) => subscriptions.latest(companyId)?.limits.maxStaff

  const recordOf = (companyId: string) => companies.find((c) => c.id === companyId)

  return { setDaysToEnd, paid, staffLimit, admins, nameOf, recordOf, suspend, handle, summaryOf, billingFacts, acceptInvite, impersonation: () => impersonation }
}
