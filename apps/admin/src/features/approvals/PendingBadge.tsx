// UI-048: the pending count on the Approvals menu entry (shown only to whom the entry is shown).
import { useOrdersQuery } from '@/features/purchasing/api'
import { usePendingCount } from './api'

export function PendingBadge() {
  // Stock requests and purchase orders that wait (UI-067).
  const stock = usePendingCount()
  const orders = useOrdersQuery({ page: 1, pageSize: 1, approval: 'pending' }).data?.totalCount
  const count = (stock ?? 0) + (orders ?? 0)
  if (!count) return null
  return (
    <span className="ml-auto rounded-full bg-primary px-2 text-xs leading-5 font-semibold text-primary-foreground">
      <span aria-hidden="true">{count}</span>
      <span className="sr-only">, {count} pending</span>
    </span>
  )
}
