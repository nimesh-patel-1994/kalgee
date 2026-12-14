// UI-068: the company's goods receipts, newest first.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDay } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { TextLink } from '@/shared/ui/text-link'
import { useReceiptsQuery, type GoodsReceiptSummary } from './api'

const columns: Columns<GoodsReceiptSummary> = [
  { id: 'number', header: 'Number', cell: ({ row }) => <TextLink to={`/purchasing/receipts/${row.original.id}`}>{row.original.number}</TextLink> },
  { id: 'order', header: 'Purchase order', cell: ({ row }) => row.original.purchaseOrderNumber },
  { id: 'supplier', header: 'Supplier', cell: ({ row }) => row.original.supplierName },
  { id: 'date', header: 'Received on', cell: ({ row }) => formatDay(row.original.receivedOn) },
  { id: 'billed', header: 'Bill', cell: ({ row }) => <Badge variant={row.original.fullyBilled ? 'secondary' : 'outline'}>{row.original.fullyBilled ? 'Billed' : 'Not billed'}</Badge> },
]

export default function GoodsReceiptsPage() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useReceiptsQuery(toPageParams(pagination))

  function content() {
    if (list.isPending) return <LoadingRows label="Loading goods receipts" />
    if (!list.data) return <ErrorWithRetry message={`The goods receipts could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) {
      return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No goods receipts yet. Receive goods from an approved purchase order.</p>
    }
    return <DataTable label="Goods receipts" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Goods receipts" crumbs={[{ label: 'Home', to: '/' }, { label: 'Goods receipts' }]} />
      {content()}
    </>
  )
}
