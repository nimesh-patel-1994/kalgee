// UI-021: the subscription history, newest first, server paged.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDateTime, formatDay } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useSubscriptionEventsQuery, type SubscriptionEvent } from './api'
import { eventActionText } from './labels'
import { SubscriptionStatusBadge } from './SubscriptionStatusBadge'

const columns: Columns<SubscriptionEvent> = [
  { id: 'occurredAt', header: 'When', cell: ({ row }) => formatDateTime(row.original.occurredAt) },
  { id: 'action', header: 'Action', cell: ({ row }) => eventActionText(row.original.action) },
  { id: 'plan', header: 'Plan', cell: ({ row }) => row.original.planName },
  { id: 'status', header: 'Status after', cell: ({ row }) => <SubscriptionStatusBadge status={row.original.toStatus} /> },
  { id: 'endDate', header: 'End date', cell: ({ row }) => row.original.endDate && formatDay(row.original.endDate) },
  { id: 'reason', header: 'Reason', cell: ({ row }) => row.original.reason },
  { id: 'actor', header: 'By', cell: ({ row }) => row.original.actorName ?? 'System' },
]

export function SubscriptionHistory({ companyId }: { companyId: string }) {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const history = useSubscriptionEventsQuery(companyId, toPageParams(pagination))

  if (history.isPending) return <LoadingRows label="Loading subscription history" />
  if (history.isError) {
    return (
      <ErrorWithRetry message={`The subscription history could not be loaded. ${writeMessage(problemOf(history.error))}`} onRetry={() => void history.refetch()} />
    )
  }
  if (history.data.totalCount === 0) return <p className="text-muted-foreground">No subscription changes yet.</p>
  return (
    <DataTable
      label="Subscription history"
      focusable
      columns={columns}
      rows={history.data.items}
      totalCount={history.data.totalCount}
      pagination={pagination}
      onPaginationChange={setPagination}
    />
  )
}
