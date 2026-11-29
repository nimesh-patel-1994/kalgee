// UI-020, UI-021: the words for plans and subscriptions, and the actions each status allows (TS-008).
import { formatNumber } from '@/shared/lib/format'
import type { BillingCycle, PlanType, Subscription, SubscriptionAction, SubscriptionStatus } from './api'

export const PLAN_TYPES: Record<PlanType, string> = {
  inventory: 'Inventory Panel',
  inventory_ecommerce: 'Inventory Panel and eCommerce Website',
}

export const CYCLES: Record<BillingCycle, string> = { weekly: 'Weekly', monthly: 'Monthly', yearly: 'Yearly' }
export const CYCLE_ORDER: BillingCycle[] = ['weekly', 'monthly', 'yearly']

export const SUBSCRIPTION_STATUSES = {
  trial: { label: 'Trial', variant: 'outline' },
  active: { label: 'Active', variant: 'default' },
  grace: { label: 'Grace period', variant: 'secondary' },
  expired: { label: 'Expired', variant: 'destructive' },
  paused: { label: 'Paused', variant: 'secondary' },
  cancelled: { label: 'Cancelled', variant: 'destructive' },
} as const satisfies Record<SubscriptionStatus, unknown>

/** Modules the API accepts on a plan besides those of `listModules`. */
export const EXTRA_MODULES = [
  { code: 'dashboard', name: 'Dashboard' },
  { code: 'settings', name: 'Settings' },
]

export const limitText = (value: number | null | undefined) => (value === null || value === undefined ? 'Unlimited' : formatNumber(value))

/** The words of a history row: the seven actions, the three the daily job writes and a recorded payment. */
const EVENT_ACTIONS: Record<string, string> = {
  assign: 'Assigned',
  upgrade: 'Upgraded',
  downgrade: 'Downgraded',
  renew: 'Renewed',
  pause: 'Paused',
  resume: 'Resumed',
  cancel: 'Cancelled',
  grace: 'Grace period started',
  expire: 'Expired',
  end: 'Ended',
  payment: 'Payment received',
}

export const eventActionText = (action: string) => EVENT_ACTIONS[action] ?? action

const ACTIONS_BY_STATUS: Record<SubscriptionStatus, SubscriptionAction[]> = {
  trial: ['upgrade', 'downgrade', 'renew', 'cancel'],
  active: ['upgrade', 'downgrade', 'renew', 'pause', 'cancel'],
  grace: ['upgrade', 'downgrade', 'renew', 'cancel'],
  paused: ['upgrade', 'downgrade', 'resume'],
  expired: ['assign', 'renew'],
  cancelled: ['assign', 'renew'],
}

/** Time alone has ended it, even before the daily job records that (`HasRunOut` in Subscription.cs). */
function hasRunOut({ status, endDate, graceDays, cancelAtEnd }: Subscription, today: string) {
  if (status !== 'trial' && status !== 'active' && status !== 'grace') return false
  const graceEnd = new Date(Date.parse(endDate) + graceDays * 86_400_000).toISOString().slice(0, 10)
  return today > endDate && (cancelAtEnd || today > graceEnd)
}

/** The actions offered as of `today` in the company time zone (`Allows(action, today)`); the server still decides. */
export function allowedActions(subscription: Subscription | null | undefined, today: string): SubscriptionAction[] {
  if (!subscription) return ['assign']
  const ranOut = hasRunOut(subscription, today)
  return ACTIONS_BY_STATUS[subscription.status].filter((action) => {
    if (action === 'pause') return today <= subscription.endDate
    if (action === 'cancel') return !subscription.cancelAtEnd && !ranOut
    return !ranOut || (action !== 'upgrade' && action !== 'downgrade')
  })
}

export const ACTIONS: Record<SubscriptionAction, { label: string; title: string; description: string; confirm: string; done: string }> = {
  assign: {
    label: 'Assign plan',
    title: 'Assign a plan',
    description: 'A plan with trial days starts as a trial. The company status follows the subscription.',
    confirm: 'Assign plan',
    done: 'Plan assigned.',
  },
  upgrade: {
    label: 'Upgrade',
    title: 'Upgrade the plan',
    description: 'The new limits apply at once. The dates stay as they are.',
    confirm: 'Upgrade plan',
    done: 'Plan upgraded.',
  },
  downgrade: {
    label: 'Downgrade',
    title: 'Downgrade the plan',
    description: 'The new limits apply at once. The dates stay as they are.',
    confirm: 'Downgrade plan',
    done: 'Plan downgraded.',
  },
  renew: {
    label: 'Renew',
    title: 'Renew the subscription',
    description: 'One more billing cycle is added after the current end date.',
    confirm: 'Renew subscription',
    done: 'Subscription renewed.',
  },
  pause: {
    label: 'Pause',
    title: 'Pause the subscription',
    description: 'The subscription does not run out while paused. The company keeps its status.',
    confirm: 'Pause subscription',
    done: 'Subscription paused.',
  },
  resume: {
    label: 'Resume',
    title: 'Resume the subscription',
    description: 'The end date moves forward by the paused days.',
    confirm: 'Resume subscription',
    done: 'Subscription resumed.',
  },
  cancel: {
    label: 'Cancel subscription',
    title: 'Cancel the subscription?',
    description: 'It ends on its end date without a grace period, and the company is then suspended. Renew undoes this.',
    confirm: 'Cancel at the end date',
    done: 'Subscription cancelled at its end date.',
  },
}

/** After the end date (a grace period included) a cancellation takes effect at once (TS-008). */
const CANCEL_NOW = {
  ...ACTIONS.cancel,
  description:
    'The end date has passed, so the subscription ends now: the company is suspended and its users are signed out. A renewal can bring it back.',
  confirm: 'Cancel and suspend now',
  done: 'Subscription ended. The company is suspended and its users are signed out.',
}

/** The words of an action's pop-up for the subscription as of `today`. */
export function actionText(action: SubscriptionAction, subscription: Subscription | undefined, today: string) {
  const endsNow = action === 'cancel' && subscription && (subscription.status === 'grace' || today > subscription.endDate)
  return endsNow ? CANCEL_NOW : ACTIONS[action]
}

const RENEWED: Partial<Record<SubscriptionStatus, string>> = {
  grace: 'Subscription renewed. The new end date has passed, so it is in its grace period.',
  expired: 'Subscription renewed, but the new period is already over: it is still expired.',
}

/** The success message, worded from the status the server answered with. */
export function doneText(action: SubscriptionAction, status: SubscriptionStatus | undefined) {
  if (action === 'cancel' && status === 'cancelled') return CANCEL_NOW.done
  return (action === 'renew' && status && RENEWED[status]) || ACTIONS[action].done
}
