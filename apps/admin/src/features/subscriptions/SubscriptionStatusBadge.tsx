// The text carries the meaning, not the colour (DES-041).
import { Badge } from '@/shared/ui/badge'
import type { SubscriptionStatus } from './api'
import { SUBSCRIPTION_STATUSES } from './labels'

export function SubscriptionStatusBadge({ status }: { status: SubscriptionStatus }) {
  return <Badge variant={SUBSCRIPTION_STATUSES[status].variant}>{SUBSCRIPTION_STATUSES[status].label}</Badge>
}
