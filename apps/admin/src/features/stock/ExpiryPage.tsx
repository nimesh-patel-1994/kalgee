// UI-053: batches and lots that expire within a number of days, the expired ones included, in the server's order (by date).
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatDay, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { TextLink } from '@/shared/ui/text-link'
import { useBatchExpiryQuery, type ExpiryEntry, type StockItemType } from './api'
import { ITEM_TYPES, typeLabel } from './values'

const ALL = 'all'
const WITHIN = ['7', '15', '30', '90']

export default function ExpiryPage() {
  const [within, setWithin] = useState('30')
  const [itemType, setItemType] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useBatchExpiryQuery({ ...toPageParams(pagination), withinDays: Number(within), ...(itemType !== ALL && { itemType: itemType as StockItemType }) })
  const filter = (set: (value: string) => void) => (value: string) => {
    set(value)
    setPagination((current) => ({ ...current, pageIndex: 0 }))
  }

  const columns: Columns<ExpiryEntry> = [
    { id: 'item', header: 'Item', cell: ({ row }) => <TextLink to={`/stock/${row.original.stockItemId}`}>{row.original.itemName}</TextLink> },
    { id: 'type', header: 'Type', cell: ({ row }) => typeLabel(row.original.itemType) },
    { id: 'number', header: 'Batch or lot', cell: ({ row }) => row.original.number },
    { id: 'quantity', header: 'Quantity', cell: ({ row }) => `${formatQuantity(row.original.quantity)} ${row.original.unitCode}` },
    { id: 'expiry', header: 'Expiry', cell: ({ row }) => formatDay(row.original.expiryDate) },
    {
      id: 'left',
      header: 'Time left',
      cell: ({ row: { original } }) => {
        if (original.daysToExpiry < 0) return <Badge variant="destructive">Expired</Badge>
        return original.daysToExpiry === 0 ? 'Expires today' : `${original.daysToExpiry} days left`
      },
    },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading expiry" />
    if (!list.data) return <ErrorWithRetry message={`The batches could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">Nothing expires within {within} days.</p>
    return (
      <DataTable
        label="Batches and lots, first to expire first"
        columns={columns}
        rows={list.data.items.map((entry) => ({ ...entry, id: entry.holdingId }))}
        totalCount={list.data.totalCount}
        pagination={pagination}
        onPaginationChange={setPagination}
      />
    )
  }

  return (
    <>
      <PageHeader title="Expiry" crumbs={[{ label: 'Home', to: '/' }, { label: 'Stock on hand', to: '/stock' }, { label: 'Expiry' }]} />
      <div className="space-y-4">
        <div className="flex flex-wrap gap-3">
          <FilterSelect label="Expiring within" value={within} onChange={filter(setWithin)} options={WITHIN.map((days) => [days, `${days} days`])} />
          <FilterSelect label="Type" value={itemType} onChange={filter(setItemType)} options={[[ALL, 'All types'], ...ITEM_TYPES]} />
        </div>
        {content()}
      </div>
    </>
  )
}
