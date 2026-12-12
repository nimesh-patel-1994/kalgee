// UI-052: what was written off in a range of days (default 30), by stock type and reason, with its value.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { addDays, formatDateTime, formatMoney, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useWastageQuery, type StockItemType, type WastageEntry, type WastageReason } from './api'
import { DateRangeFields } from './DateRangeFields'
import { useDateRange } from './use-date-range'
import { ITEM_TYPES, rangeError, startOfDay, typeLabel, WASTAGE_REASONS, wastageReasonLabel } from './values'

const ALL = 'all'

export default function WastagePage() {
  const { from, to, setFrom, setTo } = useDateRange()
  const [itemType, setItemType] = useState(ALL)
  const [reason, setReason] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const invalid = rangeError(from, to)
  const list = useWastageQuery(
    {
      ...toPageParams(pagination),
      // The end is exclusive: the start of the day after the last one.
      from: invalid ? '' : startOfDay(from),
      to: invalid ? '' : startOfDay(addDays(to, 1)),
      ...(itemType !== ALL && { itemType: itemType as StockItemType }),
      ...(reason !== ALL && { reason: reason as WastageReason }),
    },
    !invalid,
  )
  const filter = (set: (value: string) => void) => (value: string) => {
    set(value)
    setPagination((current) => ({ ...current, pageIndex: 0 }))
  }

  const columns: Columns<WastageEntry> = [
    { id: 'item', header: 'Item', cell: ({ row }) => row.original.itemName },
    { id: 'date', header: 'Date', cell: ({ row }) => formatDateTime(row.original.occurredAt) },
    { id: 'type', header: 'Type', cell: ({ row }) => typeLabel(row.original.itemType) },
    { id: 'reason', header: 'Reason', cell: ({ row }) => wastageReasonLabel(row.original.reason) },
    { id: 'quantity', header: 'Quantity', cell: ({ row }) => `${formatQuantity(row.original.quantity)} ${row.original.unitCode}` },
    { id: 'value', header: 'Value', cell: ({ row }) => formatMoney(row.original.value) },
    { id: 'holding', header: 'Batch or lot', cell: ({ row }) => row.original.holdingNumber ?? '' },
    { id: 'note', header: 'Note', cell: ({ row }) => row.original.note ?? '' },
    { id: 'user', header: 'By', cell: ({ row }) => row.original.recordedByName ?? '' },
  ]

  function content() {
    if (invalid) return <p className="text-muted-foreground">Correct the dates to see the wastage.</p>
    if (list.isPending) return <LoadingRows label="Loading wastage" />
    if (!list.data) return <ErrorWithRetry message={`The wastage could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No wastage in this selection.</p>
    return (
      <DataTable
        label="Wastage, newest first"
        columns={columns}
        // One entry per movement: a wastage taken from two lots has two.
        rows={list.data.items.map((entry) => ({ ...entry, id: entry.movementId }))}
        totalCount={list.data.totalCount}
        pagination={pagination}
        onPaginationChange={setPagination}
        focusable
      />
    )
  }

  return (
    <>
      <PageHeader title="Wastage" crumbs={[{ label: 'Home', to: '/' }, { label: 'Stock on hand', to: '/stock' }, { label: 'Wastage' }]} />
      <div className="space-y-4">
        <div className="grid gap-3 sm:flex sm:flex-wrap sm:items-start">
          <DateRangeFields from={from} to={to} error={invalid} onFrom={filter(setFrom)} onTo={filter(setTo)} />
          <FilterSelect label="Type" value={itemType} onChange={filter(setItemType)} options={[[ALL, 'All types'], ...ITEM_TYPES]} />
          <FilterSelect label="Reason" value={reason} onChange={filter(setReason)} options={[[ALL, 'All reasons'], ...WASTAGE_REASONS]} />
        </div>
        {content()}
      </div>
    </>
  )
}
