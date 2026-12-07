// UI-049: the movement ledger of one item: date range (default 30 days, at most 366), source filter, server paging.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { addDays, formatDateTime, formatQuantity, todayIn } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useStockMovementsQuery, type MovementSource, type StockMovement } from './api'
import { SOURCES, sourceLabel } from './values'

const ALL = 'all'
const DEFAULT_DAYS = 30
const MAX_DAYS = 366

/** The start of a typed day in the browser's time zone, as the server wants it. */
const startOf = (day: string) => new Date(`${day}T00:00:00`).toISOString()

function rangeError(from: string, to: string) {
  if (!from || !to) return 'Enter both dates.'
  if (from > to) return 'The last day cannot be before the first day.'
  if (to >= addDays(from, MAX_DAYS)) return `Choose at most ${MAX_DAYS} days.`
  return undefined
}

const signed = (value: number) => (value > 0 ? `+${formatQuantity(value)}` : `−${formatQuantity(-value)}`)

export function StockLedger({ stockItemId, unitCode }: { stockItemId: string; unitCode: string }) {
  const today = todayIn(Intl.DateTimeFormat().resolvedOptions().timeZone)
  const [from, setFrom] = useState(() => addDays(today, -DEFAULT_DAYS + 1))
  const [to, setTo] = useState(today)
  const [source, setSource] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const invalid = rangeError(from, to)
  const ledger = useStockMovementsQuery(
    stockItemId,
    {
      ...toPageParams(pagination),
      // The end is exclusive: the start of the day after the last one.
      from: invalid ? '' : startOf(from),
      to: invalid ? '' : startOf(addDays(to, 1)),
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
        <FormField label="From" required>
          {(control) => (
            <Input
              {...control}
              type="date"
              value={from}
              onChange={(event) => {
                setFrom(event.target.value)
                firstPage()
              }}
            />
          )}
        </FormField>
        <FormField label="To" required error={invalid}>
          {(control) => (
            <Input
              {...control}
              type="date"
              value={to}
              onChange={(event) => {
                setTo(event.target.value)
                firstPage()
              }}
            />
          )}
        </FormField>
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
