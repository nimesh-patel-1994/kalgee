// UI-070: the company's debit notes (supplier returns), newest first.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDay, formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { TextLink } from '@/shared/ui/text-link'
import { useDebitNotesQuery, type DebitNote } from './payables-api'

const columns: Columns<DebitNote> = [
  { id: 'number', header: 'Number', cell: ({ row }) => <TextLink to={`/purchasing/returns/${row.original.id}`}>{row.original.number}</TextLink> },
  { id: 'bill', header: 'Purchase bill', cell: ({ row }) => row.original.purchaseBillNumber },
  { id: 'supplier', header: 'Supplier', cell: ({ row }) => row.original.supplierName },
  { id: 'date', header: 'Date', cell: ({ row }) => formatDay(row.original.noteDate) },
  { id: 'total', header: 'Total', cell: ({ row }) => formatMoney(row.original.grandTotal) },
]

export default function DebitNotesPage() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useDebitNotesQuery(toPageParams(pagination))
  const canBill = usePermission('purchase_bills', 'view')

  function content() {
    if (list.isPending) return <LoadingRows label="Loading purchase returns" />
    if (!list.data) return <ErrorWithRetry message={`The purchase returns could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) {
      return (
        <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">
          No purchase returns yet. {canBill ? <>Open a <TextLink to="/purchasing/bills">purchase bill</TextLink> and choose Return goods.</> : null}
        </p>
      )
    }
    return <DataTable label="Purchase returns" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Purchase returns" crumbs={[{ label: 'Home', to: '/' }, { label: 'Purchase returns' }]} />
      {content()}
    </>
  )
}
