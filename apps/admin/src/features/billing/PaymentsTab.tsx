// UI-024 / REQ-011: the payment history of one company, newest first, server paged.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDateTime, formatMoney } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useCompanyPaymentsQuery, type Payment } from './api'
import { CHANNELS, methodText, PAYMENT_STATUSES } from './labels'

const columns: Columns<Payment> = [
  { id: 'invoiceNumber', header: 'Invoice', cell: ({ row }) => row.original.invoiceNumber },
  { id: 'paidAt', header: 'Paid on', cell: ({ row }) => (row.original.paidAt ? formatDateTime(row.original.paidAt) : 'Not paid') },
  { id: 'amount', header: 'Amount', cell: ({ row }) => formatMoney(row.original.amount) },
  { id: 'status', header: 'Status', cell: ({ row }) => PAYMENT_STATUSES[row.original.status] },
  { id: 'channel', header: 'Channel', cell: ({ row }) => CHANNELS[row.original.channel] },
  { id: 'method', header: 'Method', cell: ({ row }) => methodText(row.original.method) },
  { id: 'reference', header: 'Reference', cell: ({ row }) => row.original.reference },
]

export function PaymentsTab({ companyId }: { companyId: string }) {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const payments = useCompanyPaymentsQuery(companyId, toPageParams(pagination))

  if (payments.isPending) return <LoadingRows label="Loading payments" />
  if (payments.isError) {
    return <ErrorWithRetry message={`The payments could not be loaded. ${writeMessage(problemOf(payments.error))}`} onRetry={() => void payments.refetch()} />
  }
  if (payments.data.totalCount === 0) return <p className="text-muted-foreground">No payments yet.</p>
  return (
    <DataTable
      label="Payment history"
      focusable
      columns={columns}
      rows={payments.data.items}
      totalCount={payments.data.totalCount}
      pagination={pagination}
      onPaginationChange={setPagination}
    />
  )
}
