// UI-082: a challan is open while some of its stock is neither invoiced nor returned.
import { Badge } from '@/shared/ui/badge'
import type { DeliveryChallan } from './returns-api'

export const ChallanStatusBadge = ({ status }: { status: DeliveryChallan['status'] }) => <Badge variant={status === 'open' ? 'secondary' : 'outline'}>{status === 'open' ? 'Open' : 'Closed'}</Badge>
