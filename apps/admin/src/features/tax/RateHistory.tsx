// UI-058: who changed which tax rate, when, from what to what. Read only, newest first (the server's order).
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDateTime, formatNumber } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useRateChangesQuery, type RateChange } from './api'
import { ratesText } from './tax-values'

const columns: Columns<RateChange> = [
  { id: 'date', header: 'Date', cell: ({ row }) => formatDateTime(row.original.changedAt) },
  {
    id: 'who',
    header: 'Changed by',
    cell: ({ row: { original } }) => `${original.changedByName ?? 'Unknown'}${original.viaImpersonation ? ' (login as)' : ''}`,
  },
  { id: 'old', header: 'Old rate', cell: ({ row }) => (row.original.oldRates ? ratesText(row.original.oldRates) : 'Not set') },
  { id: 'new', header: 'New rate', cell: ({ row }) => ratesText(row.original.newRates) },
  {
    id: 'scope',
    header: 'Scope',
    cell: ({ row: { original } }) => (original.scope === 'default' ? 'Company default' : `Product: ${original.productName ?? 'Unknown'}`),
  },
  { id: 'products', header: 'Products affected', cell: ({ row }) => formatNumber(row.original.productsAffected) },
]

export function RateHistory() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useRateChangesQuery(toPageParams(pagination))

  if (list.isPending) return <LoadingRows label="Loading rate history" />
  if (!list.data) {
    return <ErrorWithRetry message={`The rate history could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
  }
  if (list.data.totalCount === 0) {
    return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No rate changes in the last 12 months.</p>
  }
  return (
    <DataTable
      label="Tax rate changes"
      columns={columns}
      rows={list.data.items}
      totalCount={list.data.totalCount}
      pagination={pagination}
      onPaginationChange={setPagination}
      focusable
    />
  )
}
