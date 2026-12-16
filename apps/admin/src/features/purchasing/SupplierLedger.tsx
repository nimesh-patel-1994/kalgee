// UI-072: one supplier's ledger: opening balance, bills, payments and debit notes in the range with the running balance as the server gives it.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { addDays, formatDay, formatMoney } from '@/shared/lib/format'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { TextLink } from '@/shared/ui/text-link'
import { companyToday } from './receive-values'
import { rangeProblem } from './payment-values'
import { useSupplierLedgerQuery, type SupplierLedger as Ledger } from './payables-api'

type Row = Ledger['items'][number]

const KINDS = { bill: 'Bill', payment: 'Payment', 'debit-note': 'Debit note' } as const

export function SupplierLedger({ supplierId }: { supplierId: string }) {
  const today = companyToday()
  const [from, setFrom] = useState(addDays(today, -30))
  const [to, setTo] = useState(today)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const canBills = usePermission('purchase_bills', 'view')
  const canNotes = usePermission('purchase_returns', 'view')
  const problem = rangeProblem(from, to)
  const ledger = useSupplierLedgerQuery(supplierId, { ...toPageParams(pagination), fromDate: from, toDate: to }, !problem)

  const link = (row: Row) => {
    const target = { bill: canBills && `/purchasing/bills/${row.documentId}`, payment: `/purchasing/payments/${row.documentId}`, 'debit-note': canNotes && `/purchasing/returns/${row.documentId}` }[row.documentType]
    return target ? <TextLink to={target}>{row.number}</TextLink> : row.number
  }
  const columns: Columns<Row> = [
    { id: 'date', header: 'Date', cell: ({ row }) => formatDay(row.original.date) },
    { id: 'document', header: 'Document', cell: ({ row }) => KINDS[row.original.documentType] },
    { id: 'number', header: 'Number', cell: ({ row }) => link(row.original) },
    { id: 'reference', header: 'Reference', cell: ({ row }) => row.original.reference },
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
          <p className="rounded-lg border border-dashed p-6 text-center text-muted-foreground">No bills, payments or returns in this range.</p>
        ) : (
          <DataTable label="Supplier ledger" columns={columns} rows={data.items.map((row) => ({ ...row, id: `${row.documentType}-${row.documentId}` }))} totalCount={data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
        )}
        <p className="text-sm text-muted-foreground">An amount owed to the supplier is positive. Bills are credits; payments and debit notes are debits.</p>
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
