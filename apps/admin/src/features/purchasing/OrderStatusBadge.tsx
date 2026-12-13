import { Badge } from '@/shared/ui/badge'
import type { PurchaseOrderSummary } from './api'
import { orderStatus } from './values'

export function OrderStatusBadge({ order }: { order: Pick<PurchaseOrderSummary, 'status' | 'approval'> }) {
  const { label, variant } = orderStatus(order)
  return <Badge variant={variant}>{label}</Badge>
}
