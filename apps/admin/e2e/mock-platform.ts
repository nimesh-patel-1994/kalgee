// The WB-1.2.3 part of the mock API (dashboard, reports, announcements, global categories, activity log and
// offboarding): in-memory, dummy data, with bodies typed by the contract so `npm run typecheck` fails when it drifts.
// Settings and the company's invoices live in mock-billing.ts.
import type { Route } from '@playwright/test'
import type { components } from '../src/api/schema.ts'

type Schemas = components['schemas']

const uuid = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${String(kind).padStart(2, '0')}${String(n).padStart(2, '0')}`
const addDays = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString()
const day = (days: number) => addDays(days).slice(0, 10)

interface Companies {
  /** The company's name; undefined when it does not exist. */
  nameOf: (companyId: string) => string | undefined
  suspend: (companyId: string, reason: string) => void
}

const profiles: Schemas['ComplianceProfile'][] = [
  {
    code: 'food',
    name: 'Food',
    fields: [
      { code: 'fssai', label: 'FSSAI licence number', type: 'text', required: true },
      { code: 'ingredients', label: 'Ingredients', type: 'long-text', required: false },
      { code: 'diet', label: 'Diet mark', type: 'choice', required: true, choices: ['Vegetarian', 'Non-vegetarian'] },
    ],
  },
  { code: 'packaged', name: 'Packaged goods', fields: [{ code: 'netQuantity', label: 'Net quantity', type: 'text', required: true }] },
  { code: 'other', name: 'Other', fields: [] },
]

export function platformMock() {
  const announcements: Schemas['Announcement'][] = [
    { id: uuid(20, 1), kind: 'announcement', title: 'New reports', body: 'Monthly reports are ready for every company.', startsAt: addDays(-3), endsAt: null, version: 1 },
    {
      id: uuid(20, 2),
      kind: 'maintenance',
      title: 'Planned maintenance on Sunday night for the whole platform, including billing',
      body: 'The service pauses for about an hour.\nSave your work before 11 pm. <b>Shown as text.</b>',
      startsAt: addDays(-1),
      endsAt: addDays(5),
      version: 1,
    },
  ]
  const dismissed = new Set<string>()
  let categories: Schemas['GlobalCategory'][] = [
    { id: uuid(21, 1), name: 'Groceries and everyday household staples with a long name', profileCode: 'food', version: 1 },
    { id: uuid(21, 2), name: 'Spices', parentId: uuid(21, 1), profileCode: 'food', version: 1 },
  ]
  const audit: Schemas['AuditEntry'][] = []
  const record = (entityType: string, action: string, companyId: string | null = null, viaImpersonation = false) =>
    audit.unshift({ id: uuid(23, audit.length + 1), occurredAt: new Date().toISOString(), actorUserId: uuid(24, 1), actorName: 'Platform Owner', actorRoleKind: 'super_admin', viaImpersonation, companyId, entityType, action, changes: null, labels: {} })
  record('platformSetting', 'update')
  record('company', 'status-change', uuid(8, 2))
  const offboarding: Schemas['OffboardingRequest'][] = []

  const openFor = (companyId: string) => offboarding.some((o) => o.companyId === companyId && o.status !== 'deleted' && o.status !== 'cancelled')
  /** The server's export job. */
  const runJobs = () => {
    for (const request of offboarding) if (request.status === 'requested') Object.assign(request, { status: 'exported', exportedAt: new Date().toISOString() })
  }

  /** Answers a signed-in request of this part of the API; false when the path is not one of it. */
  async function handle(route: Route, caller: { superAdmin: boolean; asCompany: boolean }, companies: Companies): Promise<boolean> {
    const request = route.request()
    const url = new URL(request.url())
    const method = request.method()
    const parts = url.pathname.split('/').slice(2) // after /v1
    const path = parts.join('/')
    const reply = async (status: number, body?: unknown) => {
      await route.fulfill({ status, contentType: status >= 400 ? 'application/problem+json' : 'application/json', body: body === undefined ? '' : JSON.stringify(body) })
      return true
    }
    const problem = (status: number, code: string, title: string, detail?: string) =>
      reply(status, { type: `urn:kalgee:problem:${code}`, title, status, code, detail, traceId: 'trace-e2e-6' } satisfies Schemas['Problem'])
    const pageOf = <T>(items: T[]) => {
      const page = Number(url.searchParams.get('page') ?? 1)
      const pageSize = Number(url.searchParams.get('pageSize') ?? 25)
      return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: items.slice((page - 1) * pageSize, page * pageSize) }
    }

    if (parts[0] === 'announcements') {
      if (method === 'POST') {
        if (caller.superAdmin || caller.asCompany) return problem(403, 'forbidden', 'Forbidden')
        dismissed.add(parts[1])
        return reply(204)
      }
      // The Super Admin has no company and sees none; maintenance comes first.
      const now = Date.now()
      const running = caller.superAdmin
        ? []
        : announcements
            .filter((a) => Date.parse(a.startsAt) <= now && (!a.endsAt || Date.parse(a.endsAt) > now) && !dismissed.has(a.id))
            .sort((a, b) => Number(b.kind === 'maintenance') - Number(a.kind === 'maintenance'))
      return reply(200, pageOf(running) satisfies Schemas['PageAnnouncement'])
    }

    const [root, area, id, verb] = parts
    const isOffboardingStart = area === 'companies' && verb === 'offboarding'
    const areas = ['dashboard', 'reports', 'announcements', 'global-categories', 'compliance-profiles', 'audit-log', 'offboarding-requests']
    if (root !== 'platform' || !(areas.includes(area) || isOffboardingStart)) return false
    if (!caller.superAdmin || caller.asCompany) return problem(403, 'forbidden', 'Forbidden')
    if (method !== 'GET' && ['announcements', 'global-categories'].includes(area) && !id && !request.headers()['idempotency-key']) {
      return problem(400, 'validation-failed', 'Idempotency-Key is required.')
    }

    if (area === 'dashboard') {
      return reply(200, {
        totalCompanies: 10,
        activeCompanies: 7,
        trialCompanies: 3,
        expiredCompanies: 0,
        suspendedCompanies: 0,
        revenueByPlan: [],
        newSignups: Array.from({ length: 12 }, (_, i) => ({ month: `2026-${String(i + 1).padStart(2, '0')}`, count: i % 3 })),
        expiringSoon: [{ companyId: uuid(8, 1), companyName: companies.nameOf(uuid(8, 1)) ?? 'Company', planName: 'Starter', endDate: day(3) }],
      } satisfies Schemas['PlatformDashboard'])
    }
    if (area === 'reports') {
      const report = id as Schemas['PlatformReport']['report']
      const from = url.searchParams.get('from') ?? ''
      const to = url.searchParams.get('to') ?? ''
      const rows =
        report === 'plan-distribution' ? [{ label: 'Starter', value: 0.75, count: 3 }, { label: 'Growth', value: 0.25, count: 1 }]
        : [{ label: to.slice(0, 7), value: report === 'churn' ? 0.1 : 123456.5, count: 2 }]
      return reply(200, { report, from, to, rows } satisfies Schemas['PlatformReport'])
    }
    if (area === 'announcements') {
      if (method === 'GET') return reply(200, pageOf([...announcements].sort((a, b) => b.startsAt.localeCompare(a.startsAt))) satisfies Schemas['PageAnnouncement'])
      const body = request.postDataJSON() as Schemas['AnnouncementUpdate']
      if (body.endsAt && Date.parse(body.endsAt) <= Date.parse(body.startsAt)) return problem(400, 'validation-failed', 'The end must be after the start.')
      if (method === 'POST') {
        const saved = { ...body, id: uuid(20, announcements.length + 1), version: 1 }
        announcements.push(saved)
        record('announcement', 'create')
        return reply(201, saved)
      }
      const found = announcements.find((a) => a.id === id)
      if (!found) return problem(404, 'not-found', 'Not found')
      if (body.version !== found.version) return problem(409, 'conflict-version', 'This record was changed by someone else.')
      Object.assign(found, body, { version: found.version + 1 })
      return reply(200, found)
    }
    if (area === 'compliance-profiles') return reply(200, pageOf(profiles) satisfies Schemas['PageComplianceProfile'])
    if (area === 'global-categories') {
      const found = categories.find((c) => c.id === id)
      if (method === 'GET') return reply(200, pageOf([...categories].sort((a, b) => a.name.localeCompare(b.name))) satisfies Schemas['PageGlobalCategory'])
      if (id && !found) return problem(404, 'not-found', 'Not found')
      if (method === 'DELETE') {
        if (categories.some((c) => c.parentId === id)) return problem(422, 'category-in-use', 'In use', 'Delete or move its sub-categories first.')
        categories = categories.filter((c) => c.id !== id)
        return reply(204)
      }
      const body = request.postDataJSON() as Schemas['GlobalCategoryUpdate']
      if (found && body.version !== found.version) return problem(409, 'conflict-version', 'This record was changed by someone else.')
      const parentId = body.parentId ?? null
      if (parentId && (!categories.some((c) => c.id === parentId && !c.parentId) || categories.some((c) => c.parentId === id))) {
        return problem(422, 'invalid-parent', 'Invalid parent', 'Categories have two levels: choose another top-level category as the parent.')
      }
      if (categories.some((c) => c.id !== id && (c.parentId ?? null) === parentId && c.name.toLowerCase() === body.name.toLowerCase())) {
        return problem(409, 'category-name-taken', 'Taken', 'Another category here already has this name.')
      }
      const saved = { name: body.name, profileCode: body.profileCode, parentId, id: found?.id ?? uuid(21, categories.length + 10), version: (found?.version ?? 0) + 1 }
      categories = [...categories.filter((c) => c.id !== saved.id), saved]
      return reply(found ? 200 : 201, saved)
    }
    if (area === 'audit-log') {
      const q = url.searchParams
      const entries = audit.filter(
        (e) =>
          (!q.get('companyId') || e.companyId === q.get('companyId')) &&
          (!q.get('actorUserId') || e.actorUserId === q.get('actorUserId')) &&
          e.occurredAt >= (q.get('from') ?? '') && (!q.get('to') || e.occurredAt < (q.get('to') ?? '')),
      )
      const named = entries.map((e) => ({ ...e, labels: e.companyId ? { [e.companyId]: companies.nameOf(e.companyId) ?? 'Unknown' } : {} }))
      return reply(200, pageOf(named) satisfies Schemas['PageAuditEntry'])
    }
    if (isOffboardingStart) {
      const name = companies.nameOf(id)
      if (!name) return problem(404, 'not-found', 'Not found')
      if (!request.headers()['idempotency-key']) return problem(400, 'validation-failed', 'Idempotency-Key is required.')
      const body = request.postDataJSON() as Schemas['OffboardingStart']
      if (body.confirmName !== name) return problem(422, 'name-mismatch', 'Mismatch', 'Type the company name exactly as it is shown.')
      if (openFor(id)) return problem(409, 'offboarding-open', 'Open', 'This company already has an open offboarding request.')
      const saved: Schemas['OffboardingRequest'] = { id: uuid(22, offboarding.length + 1), companyId: id, companyName: name, status: 'requested', reason: body.reason, retentionUntil: day(body.retentionDays ?? 90), requestedAt: new Date().toISOString(), exportedAt: null, deletedAt: null }
      offboarding.unshift(saved)
      companies.suspend(id, body.reason)
      record('offboardingRequest', 'create', id)
      return reply(201, saved)
    }
    if (!id) return reply(200, pageOf(offboarding) satisfies Schemas['PageOffboardingRequest'])
    const found = offboarding.find((o) => o.id === id)
    if (!found) return problem(404, 'not-found', 'Not found')
    if (path.endsWith('/export')) {
      if (found.status !== 'exported') return problem(422, 'export-not-ready', 'Not ready', 'There is no export to download for this request.')
      await route.fulfill({ status: 200, contentType: 'application/zip', body: Buffer.from([80, 75, 5, 6, ...Array<number>(18).fill(0)]) })
      return true
    }
    if (found.status === 'deleted' || found.status === 'cancelled') return problem(422, 'offboarding-not-open', 'Not open', 'The request is already cancelled or deleted.')
    found.status = 'cancelled'
    return reply(200, found satisfies Schemas['OffboardingRequest'])
  }

  return { handle, openFor, runJobs }
}
