// UI-013: "History" button and its side sheet. Read-only: the audit trail has no edit control (REQ-NFR-005).
// Values are server text and are rendered as text only (SEC-UI-002).
import { History } from 'lucide-react'
import { useRoleOptionsQuery } from '@/features/access/api'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { formatDateTime } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle, SheetTrigger } from '@/shared/ui/sheet'
import { useRecordHistoryQuery, type AuditEntry } from './api'

const MASK = '***'
// BUG-004: internal identifiers tell the reader nothing, and server timestamps are shown like every other time.
const HIDDEN_FIELDS = new Set(['sessionId'])
const TIMESTAMP = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})$/
const ACTOR_KINDS: Record<AuditEntry['actorRoleKind'], string> = {
  super_admin: 'Super Admin',
  company_admin: 'Company Admin',
  staff: 'Staff member',
  system: 'System',
  anonymous: 'Not signed in',
}

/** `fullName` becomes "Full name", `status-change` "Status change". */
function words(text: string) {
  const spaced = text.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/[-_]/g, ' ').toLowerCase()
  return spaced.charAt(0).toUpperCase() + spaced.slice(1)
}

function show(value: unknown, names: Map<string, string>): string {
  if (value === null || value === undefined || value === '') return 'empty'
  if (value === MASK) return 'hidden'
  if (typeof value === 'boolean') return value ? 'yes' : 'no'
  if (Array.isArray(value)) return value.map((item) => show(item, names)).join(', ') || 'empty'
  if (typeof value === 'object') return JSON.stringify(value)
  return names.get(String(value)) ?? String(value)
}

/** Only the server's own time fields (`passwordChangedAt`) are formatted: typed text stays exactly as it was typed. */
function showField(field: string, value: unknown, names: Map<string, string>) {
  const isTime = field.endsWith('At') && typeof value === 'string' && TIMESTAMP.test(value) && !Number.isNaN(Date.parse(value))
  return isTime ? formatDateTime(value) : show(value, names)
}

function Entry({ entry, names }: { entry: AuditEntry; names: Map<string, string> }) {
  return (
    <li className="space-y-1 border-b pb-3 last:border-0">
      <p className="flex flex-wrap items-center gap-2">
        <span className="font-medium">{words(entry.action)}</span>
        <span>by {entry.actorName ?? ACTOR_KINDS[entry.actorRoleKind]}</span>
        {entry.viaImpersonation && <Badge variant="outline">via login-as</Badge>}
      </p>
      <p className="text-muted-foreground">
        <time dateTime={entry.occurredAt}>{formatDateTime(entry.occurredAt)}</time>
      </p>
      {entry.changes && (
        <dl className="space-y-1">
          {Object.entries(entry.changes).filter(([field]) => !HIDDEN_FIELDS.has(field)).map(([field, change]) => (
            <div key={field} className="flex flex-wrap gap-x-2">
              <dt className="font-medium">{field === 'roleIds' ? 'Roles' : words(field)}:</dt>
              <dd className="break-all">
                {showField(field, change.old, names)} <span aria-hidden="true">→</span>
                <span className="sr-only">changed to</span> {showField(field, change.new, names)}
              </dd>
            </div>
          ))}
        </dl>
      )}
    </li>
  )
}

function HistoryList({ entityType, entityId }: { entityType: string; entityId: string }) {
  const history = useRecordHistoryQuery(entityType, entityId)
  // Role ids in the changes are shown by name when the caller may read the roles.
  const roles = useRoleOptionsQuery(usePermission('roles', 'view'))
  const names = new Map((roles.data?.items ?? []).map((role) => [role.id, role.name]))

  if (history.isPending) return <LoadingRows label="Loading history" />
  if (!history.data) {
    return <ErrorWithRetry message={`The history could not be loaded. ${writeMessage(problemOf(history.error))}`} onRetry={() => void history.refetch()} />
  }
  const entries = history.data.pages.flatMap((page) => page.items)
  if (entries.length === 0) return <p className="text-muted-foreground">No changes recorded yet.</p>
  return (
    <>
      <ol aria-label="Changes, newest first" className="space-y-3">
        {entries.map((entry) => (
          <Entry key={entry.id} entry={entry} names={names} />
        ))}
      </ol>
      {history.isFetchNextPageError && (
        <p role="alert" className="text-destructive">
          Older changes could not be loaded.
        </p>
      )}
      {history.hasNextPage && (
        <Button variant="outline" disabled={history.isFetchingNextPage} onClick={() => void history.fetchNextPage()}>
          {history.isFetchingNextPage ? 'Loading…' : 'Show older changes'}
        </Button>
      )}
    </>
  )
}

/** Hidden without `audit:view`. */
export function HistoryButton({ entityType, entityId }: { entityType: 'user' | 'role'; entityId: string }) {
  const canView = usePermission('audit', 'view')
  if (!canView) return null
  return (
    <Sheet>
      <SheetTrigger asChild>
        <Button type="button" variant="outline">
          <History aria-hidden="true" />
          History
        </Button>
      </SheetTrigger>
      <SheetContent className="overflow-y-auto data-[side=right]:w-full data-[side=right]:sm:max-w-lg">
        <SheetHeader>
          <SheetTitle>History</SheetTitle>
          <SheetDescription>Changes of the last 12 months, newest first.</SheetDescription>
        </SheetHeader>
        <div className="flex flex-col gap-3 px-4 pb-4">
          <HistoryList entityType={entityType} entityId={entityId} />
        </div>
      </SheetContent>
    </Sheet>
  )
}
