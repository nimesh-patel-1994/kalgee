// UI-017: status changes, newest first, server paged.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDateTime } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useStatusHistoryQuery, type CompanyStatusHistoryEntry } from './api'
import { CompanyStatusBadge } from './CompanyStatusBadge'

const columns: Columns<CompanyStatusHistoryEntry> = [
  { id: 'changedAt', header: 'When', cell: ({ row }) => formatDateTime(row.original.changedAt) },
  { id: 'fromStatus', header: 'From', cell: ({ row }) => (row.original.fromStatus ? <CompanyStatusBadge status={row.original.fromStatus} /> : 'New company') },
  { id: 'toStatus', header: 'To', cell: ({ row }) => row.original.toStatus && <CompanyStatusBadge status={row.original.toStatus} /> },
  { id: 'reason', header: 'Reason', cell: ({ row }) => row.original.reason },
  { id: 'changedBy', header: 'Changed by', cell: ({ row }) => row.original.changedByName ?? 'System' },
]

export function StatusHistoryTab({ companyId }: { companyId: string }) {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const history = useStatusHistoryQuery(companyId, toPageParams(pagination))

  if (history.isPending) return <LoadingRows label="Loading status history" />
  if (history.isError) {
    return <ErrorWithRetry message={`The status history could not be loaded. ${writeMessage(problemOf(history.error))}`} onRetry={() => void history.refetch()} />
  }
  if (history.data.totalCount === 0) return <p className="text-muted-foreground">No status changes yet.</p>
  return (
    <DataTable
      label="Status history"
      focusable
      columns={columns}
      rows={history.data.items}
      totalCount={history.data.totalCount}
      pagination={pagination}
      onPaginationChange={setPagination}
    />
  )
}
