// UI-017 / REQ-007: the usage counters of a company.
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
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
  const { users, products, ordersThisMonth, storageBytes } = usage.data
  return (
    <Details
      items={[
        ['Users', formatNumber(users)],
        ['Products', formatNumber(products)],
        ['Orders this month', formatNumber(ordersThisMonth)],
        ['Storage', formatBytes(storageBytes)],
      ]}
    />
  )
}
