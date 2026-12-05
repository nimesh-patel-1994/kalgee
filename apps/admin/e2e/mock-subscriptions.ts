// The WB-1.2.1 part of the mock API (plans, subscriptions and their history): in-memory, dummy data, with bodies typed by
// the contract so `npm run typecheck` fails when the mock drifts. It mirrors the server rules of TS-008. Time passes
// only through `setDaysToEnd`, which runs the daily jobs.
import type { Route } from '@playwright/test'
import type { components } from '../src/api/schema.ts'

type Schemas = components['schemas']
type Company = Schemas['Company']
type Status = Schemas['SubscriptionStatus']
type Action = Schemas['SubscriptionActionRequest']['action']
type Cycle = Schemas['BillingCycle']

const uuid = (kind: number, n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f${String(kind).padStart(2, '0')}${String(n).padStart(2, '0')}`

const MODULE_CODES = ['staff', 'roles', 'audit', 'products', 'dashboard', 'settings']
const CURRENT: Status[] = ['trial', 'active', 'grace', 'paused']
/** TS-008 step 5; pausing leaves the company as it is. */
const COMPANY_STATUS: Record<Status, Company['status'] | undefined> = {
  trial: 'trial',
  active: 'active',
  grace: 'expired',
  expired: 'suspended',
  cancelled: 'suspended',
  paused: undefined,
}

// Calendar dates in the company time zone, as `yyyy-mm-dd`; all arithmetic is in UTC, so a day is always a day.
const today = (timeZone = 'Asia/Kolkata') => new Intl.DateTimeFormat('en-CA', { timeZone }).format(new Date())
const iso = (date: Date) => date.toISOString().slice(0, 10)
const addDays = (date: string, days: number) => iso(new Date(Date.parse(date) + days * 86_400_000))

/** Start plus 7 days, 1 month or 1 year, minus one day; a month-end start stays at a month end. */
export function periodEnd(start: string, cycle: Cycle) {
  if (cycle === 'weekly') return addDays(start, 6)
  const [year, month, day] = start.split('-').map(Number)
  const lastOf = (m: number) => new Date(Date.UTC(year, m, 0)).getUTCDate()
  const target = month + (cycle === 'monthly' ? 1 : 12)
  const nextDay = day === lastOf(month) ? lastOf(target) : Math.min(day, lastOf(target))
  return addDays(iso(new Date(Date.UTC(year, target - 1, nextDay))), -1)
}

const cycleOf = (cycle: Cycle, price: number, extra: Partial<Schemas['PlanCycle']> = {}): Schemas['PlanCycle'] => ({
  cycle,
  price,
  trialDays: 0,
  graceDays: 3,
  maxStaff: 5,
  maxProducts: 500,
  maxOrdersPerMonth: null,
  apiRequestsPerMinute: null,
  ecommerce: false,
  modules: ['staff', 'roles', 'products'],
  ...extra,
})

export function subscriptionMock({ ownerName }: { ownerName: string }) {
  const plans: Schemas['Plan'][] = [
    { id: uuid(11, 1), name: 'Starter', planType: 'inventory', cycles: [cycleOf('monthly', 999, { trialDays: 14 })], archived: false, version: 1 },
    {
      id: uuid(11, 2),
      name: 'Growth with online store, multi-counter billing and a long plan name',
      planType: 'inventory_ecommerce',
      cycles: [
        cycleOf('monthly', 249999.5, { maxStaff: 25, maxProducts: null, ecommerce: true, apiRequestsPerMinute: 600 }),
        cycleOf('yearly', 2499990, { maxStaff: null, maxProducts: null, ecommerce: true, graceDays: 15 }),
      ],
      archived: false,
      version: 1,
    },
    { id: uuid(11, 3), name: 'Old weekly', planType: 'inventory', cycles: [cycleOf('weekly', 0, { maxStaff: 0 })], archived: true, version: 2 },
  ]
  const subscriptions: (Schemas['Subscription'] & { companyId: string })[] = []
  const events: (Schemas['SubscriptionEvent'] & { companyId: string })[] = []
  let sequence = 0

  const termsOf = (cycle: Schemas['PlanCycle']) => ({
    price: cycle.price,
    graceDays: cycle.graceDays,
    limits: {
      maxStaff: cycle.maxStaff,
      maxProducts: cycle.maxProducts,
      maxOrdersPerMonth: cycle.maxOrdersPerMonth,
      apiRequestsPerMinute: cycle.apiRequestsPerMinute,
      ecommerce: cycle.ecommerce,
      modules: [...cycle.modules],
    },
  })

  const latest = (companyId: string) => subscriptions.findLast((s) => s.companyId === companyId)

  /** A company whose subscription the daily job has ended (edge data: system rows without an actor). */
  function seedEnded(companyId: string) {
    const plan = plans[0]
    const id = uuid(12, ++sequence)
    // Ended five days ago (past its 3 grace days), so one renewal reaches beyond today.
    const endDate = addDays(today(), -5)
    const startDate = addDays(endDate, -30)
    subscriptions.push({ id, companyId, planId: plan.id, planName: plan.name, planType: plan.planType, cycle: 'monthly', status: 'expired', startDate, endDate, ...termsOf(plan.cycles[0]), cancelAtEnd: false, pausedOn: null, version: 3 })
    const row = (action: string, fromStatus: Status | null, toStatus: Status, occurredAt: string, actorName: string | null, reason: string) =>
      events.unshift({ id: uuid(13, events.length + 1), companyId, action, fromStatus, toStatus, reason, actorName, planName: plan.name, endDate, occurredAt })
    row('assign', null, 'active', `${startDate}T04:30:00Z`, ownerName, 'First month')
    row('grace', 'active', 'grace', `${endDate}T19:00:00Z`, null, 'The subscription period ended.')
    row('expire', 'grace', 'expired', `${addDays(endDate, 3)}T19:00:00Z`, null, 'The grace period ended.')
  }

  /** A company whose running subscription is paused. */
  function seedPaused(companyId: string) {
    const plan = plans[0]
    const startDate = addDays(today(), -10)
    subscriptions.push({ id: uuid(12, ++sequence), companyId, planId: plan.id, planName: plan.name, planType: plan.planType, cycle: 'monthly', status: 'paused', startDate, endDate: periodEnd(startDate, 'monthly'), ...termsOf(plan.cycles[0]), cancelAtEnd: false, pausedOn: today(), version: 2 })
  }

  const systemEvent = (s: (typeof subscriptions)[number], action: string, fromStatus: Status, reason: string) =>
    events.unshift({ id: uuid(13, events.length + 1), companyId: s.companyId, action, fromStatus, toStatus: s.status, reason, actorName: null, planName: s.planName, endDate: s.endDate, occurredAt: new Date().toISOString() })

  /**
   * The clock, seen from one subscription: its dates move so that it ends in `days` days (negative: it has ended), then
   * the daily jobs run (grace, then expired; a reminder 7, 3 and 1 days before the end).
   */
  function setDaysToEnd(companyId: string, days: number) {
    const s = latest(companyId)
    if (!s) throw new Error('The company has no subscription.')
    const endDate = addDays(today(), days)
    const shift = (Date.parse(endDate) - Date.parse(s.endDate)) / 86_400_000
    Object.assign(s, { startDate: addDays(s.startDate, shift), endDate })
    const from = s.status
    if (days < 0) s.status = days >= -s.graceDays ? 'grace' : 'expired'
    if (s.status === 'grace' && from !== 'grace') systemEvent(s, 'grace', from, 'The subscription period ended.')
    if (s.status === 'expired' && from !== 'expired') systemEvent(s, 'expire', from, 'The grace period ended.')
    return { endDate, status: COMPANY_STATUS[s.status], remind: [7, 3, 1].includes(days) }
  }

  /** A paid invoice runs the subscription to the end of the invoiced period (TS-010 step 6). */
  function paidThrough(companyId: string, periodEnd: string) {
    const s = latest(companyId)
    if (!s || periodEnd <= s.endDate) return undefined
    const from = s.status
    Object.assign(s, { endDate: periodEnd, cancelAtEnd: false, status: from === 'paused' ? from : 'active', version: s.version + 1 })
    systemEvent(s, 'payment', from, 'Payment received.')
    return COMPANY_STATUS[s.status]
  }

  /**
   * A manual reactivation follows the latest subscription: refused when it has ended; `active` when it is paused
   * (CHG-035); no status of its own when there is none.
   */
  function reactivation(companyId: string): { refusal?: string; status?: Company['status'] } {
    const status = latest(companyId)?.status
    if (status === 'expired' || status === 'cancelled') return { refusal: 'The subscription has ended; renew or assign first.' }
    return { status: status === 'paused' ? 'active' : status && COMPANY_STATUS[status] }
  }

  async function handle(route: Route, parts: string[], company: Company | undefined, follow: (status: Company['status'], reason: string) => void): Promise<boolean> {
    const request = route.request()
    const url = new URL(request.url())
    const method = request.method()
    const reply = async (status: number, body: unknown) => {
      await route.fulfill({ status, contentType: status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(body) })
      return true
    }
    const problem = (status: number, code: string, title: string, extra: Partial<Schemas['Problem']> = {}) =>
      reply(status, { type: `urn:kalgee:problem:${code}`, title, status, code, traceId: 'trace-e2e-4', ...extra } satisfies Schemas['Problem'])
    const invalid = (field: string, message: string) => problem(400, 'validation', 'The request is not valid.', { errors: { [field]: [message] } })
    const stale = () => problem(409, 'conflict-version', 'This record was changed by someone else.')
    const pageOf = <T>(items: T[]) => {
      const page = Number(url.searchParams.get('page') ?? 1)
      const pageSize = Number(url.searchParams.get('pageSize') ?? 25)
      return { page, pageSize, totalCount: items.length, hasNextPage: page * pageSize < items.length, items: items.slice((page - 1) * pageSize, page * pageSize) }
    }

    if (parts[1] === 'plans') {
      const [, , planId, verb] = parts
      const plan = plans.find((p) => p.id === planId)
      if (planId && !plan) return problem(404, 'not-found', 'Not found')
      if (method === 'GET') {
        if (plan) return reply(200, plan satisfies Schemas['Plan'])
        const type = url.searchParams.get('planType')
        const q = url.searchParams.get('q')?.toLowerCase()
        const found = plans.filter(
          (p) => (url.searchParams.get('includeArchived') === 'true' || !p.archived) && (!type || p.planType === type) && (!q || p.name.toLowerCase().includes(q)),
        )
        return reply(200, pageOf(found.sort((a, b) => a.name.localeCompare(b.name))) satisfies Schemas['PagePlan'])
      }
      if (plan && verb === 'archive') {
        if ((request.postDataJSON() as Schemas['VersionOnly']).version !== plan.version) return stale()
        Object.assign(plan, { archived: true, version: plan.version + 1 })
        return reply(200, plan satisfies Schemas['Plan'])
      }
      const body = request.postDataJSON() as Schemas['PlanUpdate']
      if (plan && body.version !== plan.version) return stale()
      for (const [index, cycle] of body.cycles.entries()) {
        if (cycle.modules.some((code) => !MODULE_CODES.includes(code))) return invalid(`cycles[${index}].modules`, 'Choose module codes from the module list.')
        if (new Set(cycle.modules).size !== cycle.modules.length) return invalid(`cycles[${index}].modules`, 'List every module once.')
      }
      if (new Set(body.cycles.map((c) => c.cycle)).size !== body.cycles.length) return invalid('cycles', 'Define each of the weekly, monthly and yearly cycles at most once.')
      if (body.planType === 'inventory' && body.cycles.some((c) => c.ecommerce)) return problem(422, 'ecommerce-not-in-plan-type', 'An Inventory Panel only plan cannot include eCommerce.')
      const name = body.name.trim()
      if (plans.some((p) => p !== plan && p.name.toLowerCase() === name.toLowerCase())) return problem(409, 'plan-name-taken', 'Another plan already has this name.')
      const written = { name, planType: body.planType, cycles: body.cycles }
      if (plan) {
        Object.assign(plan, written, { version: plan.version + 1 })
        return reply(200, plan satisfies Schemas['Plan'])
      }
      const created: Schemas['Plan'] = { id: uuid(11, plans.length + 1), ...written, archived: false, version: 1 }
      plans.push(created)
      return reply(201, created)
    }

    // platform/companies/{companyId}/subscription[/actions|/events]
    if (!company) return problem(404, 'not-found', 'Not found')
    const sub = parts[4]
    if (sub === 'events') return reply(200, pageOf(events.filter((e) => e.companyId === company.id)) satisfies Schemas['PageSubscriptionEvent'])
    const answer = () => reply(200, { subscription: latest(company.id) ?? null } satisfies Schemas['CompanySubscription'])
    if (sub !== 'actions') return answer()
    if (company.deleted) return problem(404, 'not-found', 'Not found')

    const body = request.postDataJSON() as Schemas['SubscriptionActionRequest']
    const action: Action = body.action
    if (!body.reason?.trim()) return invalid('reason', 'Enter a reason.')
    const needsPlan = action === 'assign' || action === 'upgrade' || action === 'downgrade'
    if (needsPlan && !body.planId) return invalid('planId', 'Choose a plan.')
    if (action === 'assign' && !body.cycle) return invalid('cycle', 'Choose a billing cycle.')
    const current = latest(company.id)
    const now = today(company.timezone)
    const refused = () => problem(422, 'invalid-subscription-action', 'This action is not possible for the subscription as it is now.')

    if (action === 'assign') {
      if (current && CURRENT.includes(current.status)) return problem(409, 'subscription-exists', 'The company already has a current subscription.')
    } else {
      if (!current) return refused()
      const live = CURRENT.includes(current.status)
      const ranOut = live && current.status !== 'paused' && now > current.endDate && (current.cancelAtEnd || now > addDays(current.endDate, current.graceDays))
      const allowed = {
        upgrade: live && !ranOut,
        downgrade: live && !ranOut,
        renew: current.status !== 'paused',
        pause: current.status === 'active' && now <= current.endDate,
        resume: current.status === 'paused',
        cancel: !current.cancelAtEnd && live && current.status !== 'paused' && !ranOut,
      }[action]
      if (!allowed) return refused()
      if (body.version !== undefined && body.version !== null && body.version !== current.version) return stale()
    }

    const from = current?.status
    let plan = plans.find((p) => p.id === (needsPlan ? body.planId : current?.planId))
    if (!plan) return problem(404, 'not-found', 'Not found')
    if (needsPlan && plan.archived) return problem(422, 'plan-archived', 'An archived plan cannot be assigned.')
    const cycleName = body.cycle ?? current?.cycle
    const offered = plan.cycles.find((c) => c.cycle === (needsPlan ? cycleName : current?.cycle))
    if (needsPlan && !offered) return invalid('cycle', 'The plan does not offer this billing cycle.')

    let subscription = current
    if (action === 'assign' && offered) {
      const start = body.startDate ?? now
      if (start > now) return invalid('startDate', 'The start date cannot be in the future.')
      const status: Status = offered.trialDays > 0 ? 'trial' : 'active'
      const endDate = offered.trialDays > 0 ? addDays(start, offered.trialDays - 1) : periodEnd(start, offered.cycle)
      if (endDate < now) return invalid('startDate', 'A subscription starting then would already be over.')
      subscription = { id: uuid(12, ++sequence), companyId: company.id, planId: plan.id, planName: plan.name, planType: plan.planType, cycle: offered.cycle, status, startDate: start, endDate, ...termsOf(offered), cancelAtEnd: false, pausedOn: null, version: 1 }
      subscriptions.push(subscription)
    } else if (subscription) {
      if ((action === 'upgrade' || action === 'downgrade') && offered) {
        Object.assign(subscription, termsOf(offered), { planId: plan.id, planName: plan.name, planType: plan.planType, cycle: offered.cycle })
      } else if (action === 'renew') {
        const endDate = periodEnd(addDays(subscription.endDate, 1), subscription.cycle)
        const graceDays = offered?.graceDays ?? subscription.graceDays
        const status: Status = now <= endDate ? 'active' : now <= addDays(endDate, graceDays) ? 'grace' : 'expired'
        Object.assign(subscription, offered ? termsOf(offered) : {}, { endDate, status, cancelAtEnd: false })
      } else if (action === 'pause') {
        Object.assign(subscription, { status: 'paused', pausedOn: now })
      } else if (action === 'resume') {
        const paused = Math.max(0, (Date.parse(now) - Date.parse(subscription.pausedOn ?? now)) / 86_400_000)
        Object.assign(subscription, { status: 'active', pausedOn: null, endDate: addDays(subscription.endDate, paused) })
      } else if (action === 'cancel') {
        subscription.cancelAtEnd = true
        // After the end date it ends at once.
        if (now > subscription.endDate) subscription.status = 'cancelled'
      }
      subscription.version += 1
    }
    if (!subscription) return refused()
    plan = plans.find((p) => p.id === subscription.planId) ?? plan
    events.unshift({ id: uuid(13, events.length + 1), companyId: company.id, action, fromStatus: action === 'assign' ? null : from, toStatus: subscription.status, reason: body.reason.trim(), actorName: ownerName, planName: plan.name, endDate: subscription.endDate, occurredAt: new Date().toISOString() })
    const companyStatus = COMPANY_STATUS[subscription.status]
    if (companyStatus) follow(companyStatus, body.reason.trim())
    return answer()
  }

  return { handle, latest, seedEnded, seedPaused, reactivation, setDaysToEnd, paidThrough }
}
