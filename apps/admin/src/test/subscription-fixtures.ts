// Dummy data of the WB-1.2.1 operations, typed by the contract so a contract change breaks the fixtures.
import type { components } from '@/api/schema'
import { company } from './company-fixtures'

type Schemas = components['schemas']

export const planId = (n: number) => `0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f11${String(n).padStart(2, '0')}`

const cycle: Schemas['PlanCycle'] = {
  cycle: 'monthly',
  price: 999,
  trialDays: 14,
  graceDays: 3,
  maxStaff: 5,
  maxProducts: 500,
  maxOrdersPerMonth: null,
  apiRequestsPerMinute: null,
  ecommerce: false,
  modules: ['staff', 'products'],
}

export const starterPlan: Schemas['Plan'] = {
  id: planId(1),
  name: 'Starter',
  planType: 'inventory',
  cycles: [cycle],
  archived: false,
  version: 2,
}

export const growthPlan: Schemas['Plan'] = {
  id: planId(2),
  name: 'Growth',
  planType: 'inventory_ecommerce',
  cycles: [
    { ...cycle, price: 2499, maxStaff: 25, maxProducts: null, ecommerce: true },
    { ...cycle, cycle: 'yearly', price: 24990, maxStaff: 25, maxProducts: null, ecommerce: true },
  ],
  archived: false,
  version: 1,
}

export const subscription: Schemas['Subscription'] = {
  id: planId(20),
  planId: starterPlan.id,
  planName: starterPlan.name,
  planType: 'inventory',
  cycle: 'monthly',
  status: 'active',
  startDate: '2026-11-01',
  endDate: '2026-11-30',
  graceDays: 3,
  price: 999,
  limits: { maxStaff: 5, maxProducts: 500, maxOrdersPerMonth: null, apiRequestsPerMinute: null, ecommerce: false, modules: ['staff', 'products'] },
  cancelAtEnd: false,
  pausedOn: null,
  version: 4,
}

export const assignedEvent: Schemas['SubscriptionEvent'] = {
  id: planId(30),
  action: 'assign',
  fromStatus: null,
  toStatus: 'active',
  reason: 'First plan',
  actorName: 'Platform Owner',
  planName: starterPlan.name,
  endDate: subscription.endDate,
  occurredAt: '2026-11-01T05:00:00Z',
}

export const subscriptionCompanyId = company.id

// CHG-035: the two server rules the MSW handlers mirror (docs/tech-spec.md TS-008).
/** The field errors of a start date after `today`; undefined when it is allowed. */
export const futureStartErrors = (startDate: string | null | undefined, today: string) =>
  startDate && startDate > today ? { startDate: ['The start date cannot be in the future.'] } : undefined

/** The company status after a manual reactivation: a paused subscription makes it active. */
export const reactivatedStatus = (status: Schemas['SubscriptionStatus'], before: Schemas['CompanyStatus']): Schemas['CompanyStatus'] =>
  status === 'paused' ? 'active' : before
