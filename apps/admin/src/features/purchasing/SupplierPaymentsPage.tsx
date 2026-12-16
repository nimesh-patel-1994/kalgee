// UI-071: the company's supplier payments, newest first, with what is still unallocated (advance); "Record payment" opens the form.
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDay, formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { TextLink } from '@/shared/ui/text-link'
import { PaymentForm } from './PaymentForm'
import { MODES } from './payment-values'
import { useSupplierPaymentsQuery, type SupplierPayment } from './payables-api'

const modeName = (mode: string) => MODES.find(([value]) => value === mode)?.[1] ?? mode

const columns: Columns<SupplierPayment> = [
  { id: 'number', header: 'Number', cell: ({ row }) => <TextLink to={`/purchasing/payments/${row.original.id}`}>{row.original.number}</TextLink> },
  { id: 'supplier', header: 'Supplier', cell: ({ row }) => row.original.supplierName },
  { id: 'date', header: 'Paid on', cell: ({ row }) => formatDay(row.original.paidOn) },
  { id: 'mode', header: 'Mode', cell: ({ row }) => modeName(row.original.mode) },
  { id: 'amount', header: 'Amount', cell: ({ row }) => formatMoney(row.original.amount) },
  { id: 'advance', header: 'Advance', cell: ({ row }) => formatMoney(row.original.unallocatedAmount) },
]

export default function SupplierPaymentsPage() {
  const navigate = useNavigate()
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const [adding, setAdding] = useState(false)
  const list = useSupplierPaymentsQuery(toPageParams(pagination))
  const canCreate = usePermission('supplier_payments', 'create')
  const recordButton = canCreate && !adding && <Button onClick={() => setAdding(true)}>Record payment</Button>

  function content() {
    if (list.isPending) return <LoadingRows label="Loading supplier payments" />
    if (!list.data) return <ErrorWithRetry message={`The supplier payments could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No supplier payments yet.</p>
    return <DataTable label="Supplier payments" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Supplier payments" crumbs={[{ label: 'Home', to: '/' }, { label: 'Supplier payments' }]}>
        {recordButton}
      </PageHeader>
      {adding && <PaymentForm onCancel={() => setAdding(false)} onSaved={(payment) => void navigate(`/purchasing/payments/${payment.id}`)} />}
      {content()}
    </>
  )
}
