// UI-065: the company's purchase orders with status, supplier and number filters and server paging.
import { useId, useState } from 'react'
import { Link } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatDay, formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { TextLink } from '@/shared/ui/text-link'
import { useDebounced } from '@/shared/use-debounced'
import { useEverySupplierQuery, useOrdersQuery, type PurchaseOrderStatus, type PurchaseOrderSummary } from './api'
import { OrderStatusBadge } from './OrderStatusBadge'
import { STATUSES } from './values'

const ALL = 'all'

export default function PurchaseOrdersPage() {
  const searchId = useId()
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState(ALL)
  const [supplierId, setSupplierId] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const q = useDebounced(search.trim())
  const canSeeSuppliers = usePermission('suppliers', 'view')
  const suppliers = useEverySupplierQuery(canSeeSuppliers)
  const list = useOrdersQuery({
    ...toPageParams(pagination),
    ...(q && { q }),
    ...(status !== ALL && { status: status as PurchaseOrderStatus }),
    ...(supplierId !== ALL && { supplierId }),
  })
  const canCreate = usePermission('purchase_orders', 'create')
  const total = list.data?.totalCount ?? 0
  const filtered = Boolean(q) || status !== ALL || supplierId !== ALL
  const filter = (set: (value: string) => void) => (value: string) => {
    set(value)
    setPagination((current) => ({ ...current, pageIndex: 0 }))
  }

  const newButton = canCreate && (
    <Button asChild>
      <Link to="/purchasing/orders/new">New purchase order</Link>
    </Button>
  )

  const columns: Columns<PurchaseOrderSummary> = [
    { id: 'number', header: 'Number', cell: ({ row }) => <TextLink to={`/purchasing/orders/${row.original.id}`}>{row.original.number}</TextLink> },
    { id: 'supplier', header: 'Supplier', cell: ({ row }) => row.original.supplierName },
    { id: 'ordered', header: 'Order date', cell: ({ row }) => formatDay(row.original.orderDate) },
    { id: 'expected', header: 'Expected', cell: ({ row }) => (row.original.expectedDate ? formatDay(row.original.expectedDate) : '') },
    { id: 'status', header: 'Status', cell: ({ row }) => <OrderStatusBadge order={row.original} /> },
    { id: 'total', header: 'Total', cell: ({ row }) => formatMoney(row.original.grandTotal) },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading purchase orders" />
    if (!list.data) return <ErrorWithRetry message={`The purchase orders could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (total === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No purchase orders match these filters.' : 'No purchase orders yet.'}</p>
          {!filtered && newButton}
        </div>
      )
    }
    return <DataTable label="Purchase orders" columns={columns} rows={list.data.items} totalCount={total} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Purchase orders" crumbs={[{ label: 'Home', to: '/' }, { label: 'Purchase orders' }]}>
        {(filtered || total > 0) && newButton}
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-end gap-3">
        <div className="grid w-full gap-1.5 sm:w-64">
          <Label htmlFor={searchId}>Search</Label>
          <Input id={searchId} type="search" value={search} maxLength={100} placeholder="Order number" onChange={(event) => filter(setSearch)(event.target.value)} />
        </div>
        <FilterSelect label="Status" value={status} onChange={filter(setStatus)} options={[[ALL, 'All statuses'], ...STATUSES]} />
        {canSeeSuppliers && (
          <FilterSelect
            label="Supplier"
            value={supplierId}
            onChange={filter(setSupplierId)}
            options={[[ALL, 'All suppliers'], ...(suppliers.data ?? []).map((supplier): [string, string] => [supplier.id, supplier.name])]}
          />
        )}
      </div>
      {content()}
    </>
  )
}
