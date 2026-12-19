// UI-080: one customer's ledger: opening balance, invoices, receipts and credit notes in the range with the running balance as the server gives it.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { companyToday } from '@/features/purchasing/receive-values'
import { DataTable, type Columns } from '@/shared/data-table'
import { addDays, formatDay, formatMoney } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { TextLink } from '@/shared/ui/text-link'
import { modeName, rangeProblem } from './receipt-values'
import { useCustomerLedgerQuery, type CustomerLedger as Ledger } from './receipts-api'

type Row = Ledger['items'][number]

const KINDS = { invoice: 'Invoice', receipt: 'Receipt', 'credit-note': 'Credit note' } as const

export function CustomerLedger({ customerId }: { customerId: string }) {
  const today = companyToday()
  const [from, setFrom] = useState(addDays(today, -30))
  const [to, setTo] = useState(today)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const canInvoices = usePermission('sales_invoices', 'view')
  const canNotes = usePermission('sales_returns', 'view')
  const problem = rangeProblem(from, to)
  const ledger = useCustomerLedgerQuery(customerId, { ...toPageParams(pagination), fromDate: from, toDate: to }, !problem)

  const link = (row: Row) => {
    const target = { invoice: canInvoices ? `/sales/invoices/${row.documentId}` : undefined, receipt: `/sales/receipts/${row.documentId}`, 'credit-note': canNotes ? `/sales/credit-notes/${row.documentId}` : undefined }[row.documentType]
    return target ? <TextLink to={target}>{row.number}</TextLink> : row.number
  }
  const columns: Columns<Row> = [
    { id: 'date', header: 'Date', cell: ({ row }) => formatDay(row.original.date) },
    { id: 'document', header: 'Document', cell: ({ row }) => KINDS[row.original.documentType] },
    {
      id: 'number',
      header: 'Number',
      cell: ({ row }) => (
        <span className="inline-flex flex-wrap items-center gap-2">
          {link(row.original)}
          {row.original.status === 'cancelled' && <Badge variant="destructive">Cancelled</Badge>}
        </span>
      ),
    },
    { id: 'mode', header: 'Mode', cell: ({ row }) => (row.original.mode ? modeName(row.original.mode) : '') },
    { id: 'debit', header: 'Debit', cell: ({ row }) => (row.original.debit ? formatMoney(row.original.debit) : '') },
    { id: 'credit', header: 'Credit', cell: ({ row }) => (row.original.credit ? formatMoney(row.original.credit) : '') },
    { id: 'balance', header: 'Balance', cell: ({ row }) => formatMoney(row.original.balance) },
  ]

  function content() {
    if (problem) return null
    if (ledger.isPending) return <LoadingRows label="Loading the ledger" />
    if (!ledger.data) return <ErrorWithRetry message={`The ledger could not be loaded. ${writeMessage(problemOf(ledger.error))}`} onRetry={() => void ledger.refetch()} />
    const { data } = ledger
    return (
      <div className="grid grid-cols-1 gap-3">
        <dl className="grid gap-x-6 gap-y-1 sm:grid-cols-[auto_1fr]">
          <dt className="text-muted-foreground">Opening balance</dt>
          <dd>{formatMoney(data.openingBalance)}</dd>
          <dt className="text-muted-foreground">Closing balance</dt>
          <dd className="font-semibold">{formatMoney(data.closingBalance)}</dd>
        </dl>
        {data.totalCount === 0 ? (
          <p className="rounded-lg border border-dashed p-6 text-center text-muted-foreground">No invoices, payments or credit notes in this range.</p>
        ) : (
          <DataTable label="Customer ledger" columns={columns} rows={data.items.map((row) => ({ ...row, id: `${row.documentType}-${row.documentId}` }))} totalCount={data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
        )}
        <p className="text-sm text-muted-foreground">An amount the customer owes is positive. Invoices are debits; payments and credit notes are credits.</p>
      </div>
    )
  }

  const change = (set: (value: string) => void) => (event: React.ChangeEvent<HTMLInputElement>) => {
    set(event.target.value)
    setPagination((current) => ({ ...current, pageIndex: 0 }))
  }

  return (
    <div className="grid grid-cols-1 gap-4">
      <div className="grid max-w-xl items-start gap-4 sm:grid-cols-2">
        <FormField label="From" error={problem}>
          {(control) => <Input {...control} type="date" value={from} onChange={change(setFrom)} max={to || undefined} />}
        </FormField>
        <FormField label="To">{(control) => <Input {...control} type="date" value={to} onChange={change(setTo)} max={today} />}</FormField>
      </div>
      {content()}
    </div>
  )
}
