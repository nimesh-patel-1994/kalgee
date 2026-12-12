// UI-050: what a raw material cost: the latest price, the average by quantity (computed by the server) and every entry.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { sourceLabel } from '@/features/stock/values'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDateTime, formatQuantity, formatUnitPrice } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { usePriceHistoryQuery, type PriceHistoryEntry, type RawMaterial } from './api'

const price = (value: number | null | undefined) => (value == null ? '–' : formatUnitPrice(value))

export function PriceHistoryDialog({ material, onClose, onCloseAutoFocus }: { material: RawMaterial; onClose: () => void; onCloseAutoFocus: (event: Event) => void }) {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const history = usePriceHistoryQuery(material.id, toPageParams(pagination))

  const columns: Columns<PriceHistoryEntry> = [
    { id: 'date', header: 'Date', cell: ({ row }) => formatDateTime(row.original.effectiveAt) },
    { id: 'price', header: `Price per ${material.unitCode}`, cell: ({ row }) => formatUnitPrice(row.original.unitPrice) },
    { id: 'quantity', header: `Quantity (${material.unitCode})`, cell: ({ row }) => formatQuantity(row.original.quantity) },
    { id: 'source', header: 'Source', cell: ({ row }) => sourceLabel(row.original.source) },
    { id: 'lot', header: 'Lot', cell: ({ row }) => row.original.lotNumber ?? '' },
    { id: 'supplier', header: 'Supplier', cell: ({ row }) => row.original.supplierName ?? '' },
  ]

  function content() {
    if (history.isPending) return <LoadingRows label="Loading price history" />
    const data = history.data
    if (!data) return <ErrorWithRetry message={`The price history could not be loaded. ${writeMessage(problemOf(history.error))}`} onRetry={() => void history.refetch()} />
    if (data.totalCount === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No prices yet. They are recorded with each stock-in and opening stock.</p>
    return (
      <div className="min-w-0 space-y-4">
        <dl className="grid gap-4 sm:grid-cols-2">
          <div className="rounded-lg border p-4">
            <dt className="text-sm text-muted-foreground">Latest price</dt>
            <dd className="text-lg font-semibold">{price(data.latestPrice)}</dd>
          </div>
          <div className="rounded-lg border p-4">
            <dt className="text-sm text-muted-foreground">Average price (by quantity)</dt>
            <dd className="text-lg font-semibold">{price(data.averagePrice)}</dd>
          </div>
        </dl>
        <DataTable label="Price history, newest first" columns={columns} rows={data.items} totalCount={data.totalCount} pagination={pagination} onPaginationChange={setPagination} focusable />
      </div>
    )
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] grid-cols-[minmax(0,1fr)] overflow-y-auto sm:max-w-3xl" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Price history</DialogTitle>
          <DialogDescription>
            {material.name} ({material.code})
          </DialogDescription>
        </DialogHeader>
        {content()}
      </DialogContent>
    </Dialog>
  )
}
