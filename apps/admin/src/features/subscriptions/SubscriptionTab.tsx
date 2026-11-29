// UI-021: the subscription of one company: current plan, the actions its status allows, and the history.
import { useRef, useState } from 'react'
import { useModulesQuery } from '@/features/access/api'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { Details } from '@/features/platform-companies/Details'
import { formatDay, formatMoney, formatNumber, todayIn } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormNotice } from '@/shared/ui/form'
import { ActionDialog } from './ActionDialog'
import { useSubscriptionQuery, type Subscription, type SubscriptionAction } from './api'
import { ACTIONS, allowedActions, CYCLES, EXTRA_MODULES, limitText, PLAN_TYPES } from './labels'
import { SubscriptionHistory } from './SubscriptionHistory'
import { SubscriptionStatusBadge } from './SubscriptionStatusBadge'

function Current({ subscription }: { subscription: Subscription }) {
  const catalogue = useModulesQuery()
  const names = new Map([...EXTRA_MODULES, ...(catalogue.data?.items ?? [])].map((module) => [module.code, module.name]))
  const { limits, pausedOn, cancelAtEnd, endDate, status } = subscription
  return (
    <div className="space-y-4">
      {cancelAtEnd && status !== 'cancelled' && (
        <FormNotice>Cancelled: the subscription ends on {formatDay(endDate)} without a grace period.</FormNotice>
      )}
      <Details
        items={[
          ['Plan', subscription.planName],
          ['Status', <SubscriptionStatusBadge key="status" status={status} />],
          ['Plan type', PLAN_TYPES[subscription.planType]],
          ['Billing cycle', CYCLES[subscription.cycle]],
          ['Price', formatMoney(subscription.price)],
          ['Start date', formatDay(subscription.startDate)],
          ['End date', formatDay(endDate)],
          ['Grace days', formatNumber(subscription.graceDays)],
          ...(pausedOn ? [['Paused on', formatDay(pausedOn)] satisfies [string, string]] : []),
          ['Staff limit', limitText(limits.maxStaff)],
          ['Product limit', limitText(limits.maxProducts)],
          ['Orders per month limit', limitText(limits.maxOrdersPerMonth)],
          ['API requests per minute', limitText(limits.apiRequestsPerMinute)],
          ['eCommerce website', limits.ecommerce ? 'Included' : 'Not included'],
          ['Modules', limits.modules.map((code) => names.get(code) ?? code).join(', ') || 'None'],
        ]}
      />
    </div>
  )
}

export function SubscriptionTab({ companyId, timeZone, readOnly = false }: { companyId: string; timeZone: string; readOnly?: boolean }) {
  const query = useSubscriptionQuery(companyId)
  const [action, setAction] = useState<SubscriptionAction>()
  const opener = useRef<HTMLButtonElement>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  const done = useRef(false)

  if (query.isPending) return <LoadingRows label="Loading subscription" />
  if (query.isError && !query.data) {
    return <ErrorWithRetry message={`The subscription could not be loaded. ${writeMessage(problemOf(query.error))}`} onRetry={() => void query.refetch()} />
  }
  const subscription = query.data.subscription ?? undefined
  const today = todayIn(timeZone)

  return (
    <div className="space-y-8">
      <section className="space-y-4">
        <h2 ref={heading} tabIndex={-1} className="rounded-sm text-lg font-semibold focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none">
          Current plan
        </h2>
        {subscription ? <Current subscription={subscription} /> : <p className="text-muted-foreground">No plan. Assign one to start a subscription.</p>}
        {!readOnly && (
          <div className="flex flex-wrap gap-2">
            {allowedActions(subscription, today).map((name) => (
              <Button
                key={name}
                type="button"
                variant={name === 'assign' ? 'default' : 'outline'}
                onClick={(event) => {
                  opener.current = event.currentTarget
                  setAction(name)
                }}
              >
                {ACTIONS[name].label}
              </Button>
            ))}
          </div>
        )}
      </section>
      <section className="space-y-4">
        <h2 className="text-lg font-semibold">Subscription history</h2>
        <SubscriptionHistory companyId={companyId} />
      </section>
      {action && (
        <ActionDialog
          companyId={companyId}
          action={action}
          subscription={subscription}
          today={today}
          reload={async () => (await query.refetch()).data?.subscription ?? undefined}
          onClose={(succeeded) => {
            done.current = succeeded
            setAction(undefined)
          }}
          // After an action the buttons change with the new status, so the focus goes to the heading; otherwise back.
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            const button = opener.current
            if (!done.current && button?.isConnected) button.focus()
            else heading.current?.focus()
          }}
        />
      )}
    </div>
  )
}
