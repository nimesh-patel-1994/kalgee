// UI-069: the company's purchase bills with what is still owed, newest first.
import { useState } from 'react'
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
import { TextLink } from '@/shared/ui/text-link'
import { useBillsQuery, type PurchaseBillSummary } from './bill-api'

const columns: Columns<PurchaseBillSummary> = [
  { id: 'number', header: 'Number', cell: ({ row }) => <TextLink to={`/purchasing/bills/${row.original.id}`}>{row.original.number}</TextLink> },
  { id: 'supplierNumber', header: 'Supplier bill', cell: ({ row }) => row.original.supplierBillNumber },
  { id: 'supplier', header: 'Supplier', cell: ({ row }) => row.original.supplierName },
  { id: 'date', header: 'Bill date', cell: ({ row }) => formatDay(row.original.billDate) },
  { id: 'due', header: 'Due date', cell: ({ row }) => formatDay(row.original.dueDate) },
  { id: 'total', header: 'Total', cell: ({ row }) => formatMoney(row.original.grandTotal) },
  { id: 'outstanding', header: 'Outstanding', cell: ({ row }) => formatMoney(row.original.outstanding) },
]

export default function PurchaseBillsPage() {
  const [status, setStatus] = useState<'all' | 'open' | 'paid'>('all')
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useBillsQuery({ ...toPageParams(pagination), ...(status !== 'all' && { status }) })
  const canCreate = usePermission('purchase_bills', 'create')
  const newButton = canCreate && (
    <Button asChild>
      <Link to="/purchasing/bills/new">New bill</Link>
    </Button>
  )

  function content() {
    if (list.isPending) return <LoadingRows label="Loading purchase bills" />
    if (!list.data) return <ErrorWithRetry message={`The purchase bills could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{status === 'all' ? 'No purchase bills yet.' : 'No purchase bills match this filter.'}</p>
          {status === 'all' && newButton}
        </div>
      )
    }
    return <DataTable label="Purchase bills" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Purchase bills" crumbs={[{ label: 'Home', to: '/' }, { label: 'Purchase bills' }]}>
        {(status !== 'all' || Boolean(list.data?.totalCount)) && newButton}
      </PageHeader>
      <div className="mb-4 flex flex-wrap gap-3">
        <FilterSelect
          label="Payment"
          value={status}
          onChange={(value) => {
            setStatus(value as typeof status)
            setPagination((current) => ({ ...current, pageIndex: 0 }))
          }}
          options={[
            ['all', 'All bills'],
            ['open', 'Open'],
            ['paid', 'Paid'],
          ]}
        />
      </div>
      {content()}
    </>
  )
}
