// UI-075, UI-077: the type and status of an invoice, in words.
import { Badge } from '@/shared/ui/badge'
import type { SalesInvoiceSummary } from './api'

export const TypeBadge = ({ type }: { type: SalesInvoiceSummary['invoiceType'] }) => <Badge variant="outline">{type.toUpperCase()}</Badge>

export const StatusBadge = ({ status }: { status: SalesInvoiceSummary['status'] }) => (
  <Badge variant={status === 'cancelled' ? 'destructive' : 'secondary'}>{status === 'cancelled' ? 'Cancelled' : 'Issued'}</Badge>
)
