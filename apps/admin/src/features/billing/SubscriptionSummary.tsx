// UI-035 / REQ-059: the company's plan, how much of its limits is used and when it renews.
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { Details } from '@/features/platform-companies/Details'
import { SubscriptionStatusBadge } from '@/features/subscriptions/SubscriptionStatusBadge'
import { cn } from '@/lib/utils'
import { formatBytes, formatDay, formatNumber } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { useMySubscriptionQuery } from './company-api'

/** From this share of a limit on, the meter warns. */
const WARN_AT = 0.8

function Meter({ label, used, max }: { label: string; used: number; max?: number | null }) {
  if (max === null || max === undefined) {
    return (
      <li className="space-y-1">
        <p className="font-medium">
          {label} {formatNumber(used)}
        </p>
        <p className="text-muted-foreground">Unlimited</p>
      </li>
    )
  }
  const share = max === 0 ? 1 : used / max
  const near = share >= WARN_AT
  const words = `${label} ${formatNumber(used)} of ${formatNumber(max)}`
  return (
    <li className="space-y-1">
      <p className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-medium">{words}</span>
        {/* Not by colour alone. */}
        {near && <Badge variant="outline" className="border-warning bg-warning-muted text-warning">{used >= max ? 'Limit reached' : 'Near the limit'}</Badge>}
      </p>
      <div role="meter" aria-label={label} aria-valuemin={0} aria-valuemax={max} aria-valuenow={Math.min(used, max)} aria-valuetext={words} className="h-2 overflow-hidden rounded-sm bg-muted">
        <div className={cn('h-full', near ? 'bg-warning' : 'bg-primary')} style={{ width: `${Math.min(1, share) * 100}%` }} />
      </div>
    </li>
  )
}

export function SubscriptionSummary() {
  const query = useMySubscriptionQuery()

  function content() {
    if (query.isPending) return <LoadingRows label="Loading your plan" />
    if (!query.data) {
      return <ErrorWithRetry message={`Your plan could not be loaded. ${writeMessage(problemOf(query.error))}`} onRetry={() => void query.refetch()} />
    }
    const { subscription, renewalDate, usage } = query.data
    if (!subscription) {
      return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No plan is assigned to your company yet. Ask Kalagee support to assign one.</p>
    }
    return (
      <div className="max-w-3xl space-y-4 rounded-lg border bg-card p-4">
        <Details
          items={[
            ['Plan', subscription.planName],
            ['Status', <SubscriptionStatusBadge key="status" status={subscription.status} />],
            ['Current period', `${formatDay(subscription.startDate)} to ${formatDay(subscription.endDate)}`],
            ['Renewal date', renewalDate ? formatDay(renewalDate) : 'No renewal planned'],
            ['Storage used', formatBytes(usage.storageBytes)],
          ]}
        />
        <ul aria-label="Usage against your plan" className="space-y-3">
          <Meter label="Staff" {...usage.staff} />
          <Meter label="Products" {...usage.products} />
          <Meter label="Orders this month" {...usage.ordersThisMonth} />
        </ul>
      </div>
    )
  }

  return (
    <section aria-label="Your plan" className="space-y-3">
      <h2 className="text-lg font-semibold">Your plan</h2>
      {content()}
    </section>
  )
}
