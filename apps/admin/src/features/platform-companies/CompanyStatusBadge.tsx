// The text carries the meaning, not the colour (DES-041).
import { Badge } from '@/shared/ui/badge'
import type { CompanyStatus } from './api'
import { COMPANY_STATUSES } from './statuses'

export function CompanyStatusBadge({ status, deleted = false }: { status: CompanyStatus; deleted?: boolean }) {
  return (
    <span className="flex items-center gap-2">
      <Badge variant={COMPANY_STATUSES[status].variant}>{COMPANY_STATUSES[status].label}</Badge>
      {deleted && <Badge variant="destructive">Deleted</Badge>}
    </span>
  )
}
