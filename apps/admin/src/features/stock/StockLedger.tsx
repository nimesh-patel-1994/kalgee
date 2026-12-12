// UI-049: the movement ledger of one item: date range (default 30 days, at most 366), source filter, server paging.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { addDays, formatDateTime, formatQuantity } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useStockMovementsQuery, type MovementSource, type StockMovement } from './api'
import { DateRangeFields } from './DateRangeFields'
import { useDateRange } from './use-date-range'
import { rangeError, SOURCES, sourceLabel, startOfDay } from './values'

const ALL = 'all'

const signed = (value: number) => (value > 0 ? `+${formatQuantity(value)}` : `−${formatQuantity(-value)}`)

export function StockLedger({ stockItemId, unitCode }: { stockItemId: string; unitCode: string }) {
  const { from, to, setFrom, setTo } = useDateRange()
  const [source, setSource] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const invalid = rangeError(from, to)
  const ledger = useStockMovementsQuery(
    stockItemId,
    {
      ...toPageParams(pagination),
      // The end is exclusive: the start of the day after the last one.
      from: invalid ? '' : startOfDay(from),
      to: invalid ? '' : startOfDay(addDays(to, 1)),
      ...(source !== ALL && { source: source as MovementSource }),
    },
    !invalid,
  )
  const firstPage = () => setPagination((current) => ({ ...current, pageIndex: 0 }))

  const columns: Columns<StockMovement> = [
    { id: 'date', header: 'Date', cell: ({ row }) => formatDateTime(row.original.occurredAt) },
    { id: 'source', header: 'Source', cell: ({ row }) => sourceLabel(row.original.source) },
    { id: 'quantity', header: `Quantity (${unitCode})`, cell: ({ row }) => signed(row.original.quantity) },
    { id: 'balance', header: 'Balance', cell: ({ row }) => formatQuantity(row.original.balanceAfter) },
    { id: 'holding', header: 'Batch or lot', cell: ({ row }) => row.original.holdingNumber },
    { id: 'reason', header: 'Reason', cell: ({ row }) => row.original.reason ?? '' },
    { id: 'user', header: 'By', cell: ({ row }) => row.original.createdByName ?? '' },
  ]

  function content() {
    if (invalid) return <p className="text-muted-foreground">Correct the dates to see the movements.</p>
    if (ledger.isPending) return <LoadingRows label="Loading movements" />
    if (!ledger.data) return <ErrorWithRetry message={`The movements could not be loaded. ${writeMessage(problemOf(ledger.error))}`} onRetry={() => void ledger.refetch()} />
    if (ledger.data.totalCount === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No movements in these dates.</p>
    return (
      <DataTable
        label="Movements, newest first"
        columns={columns}
        rows={ledger.data.items}
        totalCount={ledger.data.totalCount}
        pagination={pagination}
        onPaginationChange={setPagination}
        focusable
      />
    )
  }

  return (
    <div className="space-y-4">
      <div className="grid gap-3 sm:flex sm:flex-wrap sm:items-start">
        <DateRangeFields
          from={from}
          to={to}
          error={invalid}
          onFrom={(value) => {
            setFrom(value)
            firstPage()
          }}
          onTo={(value) => {
            setTo(value)
            firstPage()
          }}
        />
        <FilterSelect
          label="Source"
          value={source}
          onChange={(value) => {
            setSource(value)
            firstPage()
          }}
          options={[[ALL, 'All sources'], ...SOURCES]}
        />
      </div>
      {content()}
    </div>
  )
}
