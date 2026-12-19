// UI-079: the company's customer payments, newest first, with what is still unallocated (advance); "Record payment" opens the form.
import { useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDay, formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Badge } from '@/shared/ui/badge'
import { TextLink } from '@/shared/ui/text-link'
import { modeName } from './receipt-values'
import { ReceiptForm } from './ReceiptForm'
import { useReceiptsQuery, type CustomerReceipt } from './receipts-api'

const columns: Columns<CustomerReceipt> = [
  {
    id: 'number',
    header: 'Number',
    cell: ({ row }) => (
      <span className="inline-flex flex-wrap items-center gap-2">
        <TextLink to={`/sales/receipts/${row.original.id}`}>{row.original.number}</TextLink>
        {row.original.status === 'void' && <Badge variant="destructive">Void</Badge>}
      </span>
    ),
  },
  { id: 'customer', header: 'Customer', cell: ({ row }) => row.original.customerName ?? 'Cash customer' },
  { id: 'date', header: 'Received on', cell: ({ row }) => formatDay(row.original.receivedOn) },
  { id: 'mode', header: 'Mode', cell: ({ row }) => modeName(row.original.mode) },
  { id: 'amount', header: 'Amount', cell: ({ row }) => formatMoney(row.original.amount) },
  { id: 'advance', header: 'Advance', cell: ({ row }) => formatMoney(row.original.unallocatedAmount) },
]

export default function ReceiptsPage() {
  const navigate = useNavigate()
  const [params, setParams] = useSearchParams()
  const [pagination, setPagination] = useState(FIRST_PAGE)
  // The invoice view and the customer page open the form with the customer filled: `?record=1&customerId=...`.
  const adding = params.has('record')
  const list = useReceiptsQuery(toPageParams(pagination))
  const canCreate = usePermission('customer_receipts', 'create')
  const recordButton = canCreate && !adding && <Button onClick={() => setParams({ record: '1' }, { replace: true })}>Record payment</Button>

  function content() {
    if (list.isPending) return <LoadingRows label="Loading payments" />
    if (!list.data) return <ErrorWithRetry message={`The payments could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No payments yet.</p>
    return <DataTable label="Customer payments" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Customer payments" crumbs={[{ label: 'Home', to: '/' }, { label: 'Customer payments' }]}>
        {recordButton}
      </PageHeader>
      {adding && canCreate && (
        <ReceiptForm
          customerId={params.get('customerId') ?? ''}
          onCancel={() => setParams({}, { replace: true })}
          onSaved={(receipt) => void navigate(`/sales/receipts/${receipt.id}`)}
        />
      )}
      {content()}
    </>
  )
}
