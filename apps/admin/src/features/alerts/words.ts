// UI-053: the words of an alert, on the list and the dashboard.
import { formatDay, formatQuantity } from '@/shared/lib/format'
import type { AlertKind, StockAlert } from './api'

export const ALERT_KINDS: [AlertKind, string][] = [
  ['low-stock', 'Low stock'],
  ['expiry', 'Expiry'],
]

/** What the alert says about its item; the quantities are those of the time it was raised. */
export function alertText(alert: StockAlert) {
  if (alert.kind === 'low-stock') return `${formatQuantity(alert.onHandQty ?? 0)} on hand, minimum ${formatQuantity(alert.minStockQty ?? 0)}`
  const when = alert.expiryDate ? formatDay(alert.expiryDate) : ''
  const what = alert.thresholdDays === 0 ? `expired ${when}` : `expires ${when} (${alert.thresholdDays}-day alert)`
  return `${alert.holdingNumber ?? 'Stock'} ${what}`
}
