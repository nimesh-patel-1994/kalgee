// UI-017, UI-023 / REQ-007, REQ-010: the usage counters of a company and the maximums of its plan.
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { limitText } from '@/features/subscriptions/labels'
import { formatBytes, formatNumber } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useCompanyUsageQuery } from './api'
import { Details } from './Details'

export function UsageTab({ companyId }: { companyId: string }) {
  const usage = useCompanyUsageQuery(companyId)
  if (usage.isPending) return <LoadingRows label="Loading usage" />
  if (usage.isError) {
    return <ErrorWithRetry message={`The usage could not be loaded. ${writeMessage(problemOf(usage.error))}`} onRetry={() => void usage.refetch()} />
  }
  // `users` counts every user, the staff limit only invited and active staff: the two are never shown as a ratio.
  const { users, products, ordersThisMonth, storageBytes, maxStaff, maxProducts, maxOrdersPerMonth } = usage.data
  return (
    <Details
      items={[
        ['Users', formatNumber(users)],
        ['Products', formatNumber(products)],
        ['Orders this month', formatNumber(ordersThisMonth)],
        ['Storage', formatBytes(storageBytes)],
        ['Staff limit (invited and active staff)', limitText(maxStaff)],
        ['Product limit', limitText(maxProducts)],
        ['Orders per month limit', limitText(maxOrdersPerMonth)],
      ]}
    />
  )
}
