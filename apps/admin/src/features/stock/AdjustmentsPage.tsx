// UI-047: the adjustments and wastage entries of the company, newest first, with a status filter and the failure reasons.
// The filter lives in `?status=`, so an `approval-decided` notification link opens the list on its outcome (CHG-103).
import { useState } from 'react'
import { useSearchParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatDateTime, formatMoney, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { TextLink } from '@/shared/ui/text-link'
import { useStockAdjustmentsQuery, type AdjustmentStatus, type StockAdjustment } from './api'
import { wastageReasonLabel } from './values'

const ALL = 'all'
const ADJUSTMENT_STATUS: [AdjustmentStatus, string][] = [
  ['pending-approval', 'Pending approval'],
  ['applied', 'Applied'],
  ['rejected', 'Rejected'],
  ['failed', 'Failed'],
]

const isAdjustmentStatus = (value: string | null): value is AdjustmentStatus => ADJUSTMENT_STATUS.some(([code]) => code === value)

const statusBadge = (status: AdjustmentStatus) => (
  <Badge variant={status === 'failed' || status === 'rejected' ? 'destructive' : status === 'applied' ? 'secondary' : 'outline'}>
    {ADJUSTMENT_STATUS.find(([code]) => code === status)?.[1] ?? status}
  </Badge>
)

export default function AdjustmentsPage() {
  const [params, setParams] = useSearchParams()
  const requested = params.get('status')
  const status = isAdjustmentStatus(requested) ? requested : ALL
  // The page belongs to the status it was chosen for, so a link that changes ?status= starts on the first page (UI-047).
  const [paging, setPaging] = useState({ status, pagination: FIRST_PAGE })
  const pagination = paging.status === status ? paging.pagination : FIRST_PAGE
  const setPagination = (next: typeof FIRST_PAGE | ((previous: typeof FIRST_PAGE) => typeof FIRST_PAGE)) =>
    setPaging({ status, pagination: typeof next === 'function' ? next(pagination) : next })
  const list = useStockAdjustmentsQuery({ ...toPageParams(pagination), ...(status !== ALL && { status }) })
  const total = list.data?.totalCount ?? 0

  const columns: Columns<StockAdjustment> = [
    { id: 'when', header: 'Requested', cell: ({ row }) => formatDateTime(row.original.requestedAt) },
    { id: 'type', header: 'Type', cell: ({ row }) => (row.original.kind === 'wastage' ? 'Wastage' : 'Adjustment') },
    { id: 'item', header: 'Item', cell: ({ row }) => <TextLink to={`/stock/${row.original.stockItemId}`}>{row.original.itemName}</TextLink> },
    {
      id: 'quantity',
      header: 'Change',
      cell: ({ row: { original } }) => `${original.direction === 'add' ? '+' : '−'}${formatQuantity(original.quantity)} ${original.unitCode ?? ''}`,
    },
    { id: 'value', header: 'Value', cell: ({ row }) => formatMoney(row.original.value) },
    {
      id: 'reason',
      header: 'Reason',
      cell: ({ row: { original } }) => [original.wastageReason && wastageReasonLabel(original.wastageReason), original.reason].filter(Boolean).join(': '),
    },
    {
      id: 'status',
      header: 'Status',
      cell: ({ row: { original } }) => (
        <div className="grid gap-1">
          <span>{statusBadge(original.status)}</span>
          {original.failureReason && <span className="text-sm text-muted-foreground">{original.failureReason}</span>}
        </div>
      ),
    },
    { id: 'by', header: 'By', cell: ({ row }) => row.original.requestedByName ?? '' },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading adjustments" />
    if (!list.data) return <ErrorWithRetry message={`The adjustments could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (total === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">{status === ALL ? 'No adjustments yet. Adjust stock from an item on Stock on hand.' : 'No adjustments with this status.'}</p>
    return <DataTable label="Adjustments" columns={columns} rows={list.data.items} totalCount={total} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Adjustments" crumbs={[{ label: 'Home', to: '/' }, { label: 'Stock on hand', to: '/stock' }, { label: 'Adjustments' }]} />
      <div className="mb-4">
        <FilterSelect
          label="Status"
          value={status}
          onChange={(value) => {
            setParams(value === ALL ? {} : { status: value })
            setPagination(FIRST_PAGE)
          }}
          options={[[ALL, 'All statuses'], ...ADJUSTMENT_STATUS]}
        />
      </div>
      {content()}
    </>
  )
}
