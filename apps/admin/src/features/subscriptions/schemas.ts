// UI-020, UI-021: one Zod schema per form. The rules mirror the API validators (the server decides).
// The numbers are kept as text, so an empty limit stays empty ("Unlimited") instead of becoming zero.
import { z } from 'zod'
import type { BillingCycle, Plan, PlanCycle, PlanType, PlanWrite, SubscriptionAction } from './api'
import { CYCLE_ORDER } from './labels'

const WHOLE = /^\d{1,9}$/
const PRICE = /^\d{1,12}(\.\d{1,2})?$/
const LIMITS = ['maxStaff', 'maxProducts', 'maxOrdersPerMonth'] as const

const cycleSchema = z
  .object({
    offered: z.boolean(),
    price: z.string().trim(),
    trialDays: z.string().trim(),
    graceDays: z.string().trim(),
    maxStaff: z.string().trim(),
    maxProducts: z.string().trim(),
    maxOrdersPerMonth: z.string().trim(),
    apiRequestsPerMinute: z.string().trim(),
    ecommerce: z.boolean(),
    modules: z.array(z.string()),
  })
  .superRefine((cycle, context) => {
    if (!cycle.offered) return
    const refuse = (field: keyof typeof cycle, message: string) => context.addIssue({ code: 'custom', path: [field], message })
    const within = (text: string, min: number, max: number) => WHOLE.test(text) && Number(text) >= min && Number(text) <= max

    if (cycle.price === '') refuse('price', 'Enter a price.')
    else if (!PRICE.test(cycle.price)) refuse('price', 'Enter an amount of 0 or more, with at most two decimal places.')
    if (!within(cycle.trialDays, 0, 366)) refuse('trialDays', 'Enter a whole number from 0 to 366.')
    if (!within(cycle.graceDays, 0, 90)) refuse('graceDays', 'Enter a whole number from 0 to 90.')
    for (const limit of LIMITS) {
      if (cycle[limit] !== '' && !WHOLE.test(cycle[limit])) refuse(limit, 'Enter a whole number, or leave empty for unlimited.')
    }
    if (cycle.apiRequestsPerMinute !== '' && !within(cycle.apiRequestsPerMinute, 60, 100_000)) {
      refuse('apiRequestsPerMinute', 'Enter a number from 60 to 100000, or leave empty for unlimited.')
    }
  })
export type CycleValues = z.infer<typeof cycleSchema>

export const planSchema = z
  .object({
    name: z.string().trim().min(1, 'Enter the plan name.').max(80, 'Use at most 80 characters.'),
    planType: z.enum(['inventory', 'inventory_ecommerce']),
    cycles: z.object({ weekly: cycleSchema, monthly: cycleSchema, yearly: cycleSchema }),
  })
  .refine((plan) => CYCLE_ORDER.some((cycle) => plan.cycles[cycle].offered), {
    path: ['cycles', 'monthly', 'offered'],
    message: 'Offer at least one billing cycle.',
    // Checked also while other fields are still wrong.
    when: () => true,
  })
export type PlanValues = z.infer<typeof planSchema>

const EMPTY_CYCLE: CycleValues = {
  offered: false,
  price: '',
  trialDays: '0',
  graceDays: '0',
  maxStaff: '',
  maxProducts: '',
  maxOrdersPerMonth: '',
  apiRequestsPerMinute: '',
  ecommerce: false,
  modules: [],
}

const text = (value: number | null | undefined) => (value === null || value === undefined ? '' : String(value))

export function toPlanValues(plan?: Plan): PlanValues {
  const cycle = (name: BillingCycle): CycleValues => {
    const stored = plan?.cycles.find((entry) => entry.cycle === name)
    if (!stored) return { ...EMPTY_CYCLE, offered: !plan && name === 'monthly' }
    return {
      offered: true,
      price: String(stored.price),
      trialDays: String(stored.trialDays),
      graceDays: String(stored.graceDays),
      maxStaff: text(stored.maxStaff),
      maxProducts: text(stored.maxProducts),
      maxOrdersPerMonth: text(stored.maxOrdersPerMonth),
      apiRequestsPerMinute: text(stored.apiRequestsPerMinute),
      ecommerce: stored.ecommerce,
      modules: stored.modules,
    }
  }
  return {
    name: plan?.name ?? '',
    planType: plan?.planType ?? 'inventory',
    cycles: { weekly: cycle('weekly'), monthly: cycle('monthly'), yearly: cycle('yearly') },
  }
}

const limit = (value: string) => (value === '' ? null : Number(value))

const toCycle = (cycle: BillingCycle, values: CycleValues, planType: PlanType): PlanCycle => ({
  cycle,
  price: Number(values.price),
  trialDays: Number(values.trialDays),
  graceDays: Number(values.graceDays),
  maxStaff: limit(values.maxStaff),
  maxProducts: limit(values.maxProducts),
  maxOrdersPerMonth: limit(values.maxOrdersPerMonth),
  apiRequestsPerMinute: limit(values.apiRequestsPerMinute),
  ecommerce: planType === 'inventory_ecommerce' && values.ecommerce,
  modules: values.modules,
})

/** The request body: only the offered cycles, in the order weekly, monthly, yearly. */
export const toPlanBody = (values: PlanValues): PlanWrite => ({
  name: values.name,
  planType: values.planType,
  cycles: CYCLE_ORDER.filter((cycle) => values.cycles[cycle].offered).map((cycle) => toCycle(cycle, values.cycles[cycle], values.planType)),
})

const needsPlan = (action: SubscriptionAction) => action === 'assign' || action === 'upgrade' || action === 'downgrade'

export const actionSchema = (action: SubscriptionAction) =>
  z.object({
    planId: needsPlan(action) ? z.string().min(1, 'Choose a plan.') : z.string(),
    cycle: needsPlan(action) ? z.string().min(1, 'Choose a billing cycle.') : z.string(),
    startDate: z.string(),
    reason: z.string().trim().min(1, 'Enter a reason.').max(500, 'Use at most 500 characters.'),
  })
export type ActionValues = z.infer<ReturnType<typeof actionSchema>>
