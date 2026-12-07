// UI-048: the pending count on the Approvals menu entry (shown only to whom the entry is shown).
import { usePendingCount } from './api'

export function PendingBadge() {
  const count = usePendingCount()
  if (!count) return null
  return (
    <span className="ml-auto rounded-full bg-primary px-2 text-xs leading-5 font-semibold text-primary-foreground">
      <span aria-hidden="true">{count}</span>
      <span className="sr-only">, {count} pending</span>
    </span>
  )
}
