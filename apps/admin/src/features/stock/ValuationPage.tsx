// UI-054: what the stock is worth at cost and at selling price, per type, in all and per item. Only finished goods have a
// selling price (OQ-T9); the server computes every value.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatMoney, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/shared/ui/table'
import { TextLink } from '@/shared/ui/text-link'
import { useValuationQuery, type StockItemType, type ValuationItem } from './api'
import { ITEM_TYPES, typeLabel } from './values'

const ALL = 'all'
const selling = (value: number | null | undefined) => (value == null ? '—' : formatMoney(value))

export default function ValuationPage() {
  const [itemType, setItemType] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const valuation = useValuationQuery({ ...toPageParams(pagination), ...(itemType !== ALL && { itemType: itemType as StockItemType }) })

  const columns: Columns<ValuationItem> = [
    { id: 'item', header: 'Item', cell: ({ row }) => <TextLink to={`/stock/${row.original.stockItemId}`}>{row.original.name}</TextLink> },
    { id: 'type', header: 'Type', cell: ({ row }) => typeLabel(row.original.itemType) },
    { id: 'onHand', header: 'On hand', cell: ({ row }) => `${formatQuantity(row.original.onHandQty)} ${row.original.unitCode}` },
    { id: 'cost', header: 'At cost', cell: ({ row }) => formatMoney(row.original.valueAtCost) },
    { id: 'selling', header: 'At selling price', cell: ({ row }) => selling(row.original.valueAtSelling) },
  ]

  function content() {
    if (valuation.isPending) return <LoadingRows label="Loading valuation" />
    const data = valuation.data
    if (!data) return <ErrorWithRetry message={`The valuation could not be loaded. ${writeMessage(problemOf(valuation.error))}`} onRetry={() => void valuation.refetch()} />
    return (
      <div className="space-y-6">
        <div className="space-y-2">
          <Table aria-label="Value by stock type" focusable>
            <TableHeader>
              <TableRow>
                <TableHead className="sticky left-0 z-10 bg-muted">Type</TableHead>
                <TableHead>At cost</TableHead>
                <TableHead>At selling price</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {data.totals.map((total) => (
                <TableRow key={total.itemType}>
                  <TableCell className="sticky left-0 bg-background font-medium">{typeLabel(total.itemType)}</TableCell>
                  <TableCell>{formatMoney(total.valueAtCost)}</TableCell>
                  <TableCell>{selling(total.valueAtSelling)}</TableCell>
                </TableRow>
              ))}
              <TableRow className="font-semibold">
                <TableCell className="sticky left-0 bg-background">All stock</TableCell>
                <TableCell>{formatMoney(data.totalAtCost)}</TableCell>
                <TableCell>{selling(data.totalAtSelling)}</TableCell>
              </TableRow>
            </TableBody>
          </Table>
          <p className="text-sm text-muted-foreground">A dash in place of a selling price means there is none: only finished goods are sold.</p>
        </div>
        <FilterSelect
          label="Type"
          value={itemType}
          onChange={(value) => {
            setItemType(value)
            setPagination((current) => ({ ...current, pageIndex: 0 }))
          }}
          options={[[ALL, 'All types'], ...ITEM_TYPES]}
        />
        {data.totalCount === 0 ? (
          <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No stock items yet.</p>
        ) : (
          <DataTable
            label="Value by item"
            columns={columns}
            rows={data.items.map((entry) => ({ ...entry, id: entry.stockItemId }))}
            totalCount={data.totalCount}
            pagination={pagination}
            onPaginationChange={setPagination}
          />
        )}
      </div>
    )
  }

  return (
    <>
      <PageHeader title="Valuation" crumbs={[{ label: 'Home', to: '/' }, { label: 'Stock on hand', to: '/stock' }, { label: 'Valuation' }]} />
      {content()}
    </>
  )
}
