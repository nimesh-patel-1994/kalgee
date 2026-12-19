// UI-081: the company's credit notes (sales returns), newest first.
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
import { TypeBadge } from './InvoiceBadges'
import { useCreditNotesQuery, type CreditNote } from './returns-api'

export default function CreditNotesPage() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useCreditNotesQuery(toPageParams(pagination))
  const canInvoices = usePermission('sales_invoices', 'view')

  const columns: Columns<CreditNote> = [
    { id: 'number', header: 'Number', cell: ({ row }) => <TextLink to={`/sales/credit-notes/${row.original.id}`}>{row.original.number}</TextLink> },
    { id: 'invoice', header: 'Invoice', cell: ({ row }) => (canInvoices ? <TextLink to={`/sales/invoices/${row.original.salesInvoiceId}`}>{row.original.salesInvoiceNumber}</TextLink> : row.original.salesInvoiceNumber) },
    { id: 'buyer', header: 'Buyer', cell: ({ row }) => row.original.buyerName },
    { id: 'type', header: 'Type', cell: ({ row }) => <TypeBadge type={row.original.invoiceType} /> },
    { id: 'date', header: 'Date', cell: ({ row }) => formatDay(row.original.noteDate) },
    { id: 'total', header: 'Total', cell: ({ row }) => formatMoney(row.original.grandTotal) },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading credit notes" />
    if (!list.data) return <ErrorWithRetry message={`The credit notes could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) {
      return (
        <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">
          No credit notes yet. {canInvoices ? <>Open a <TextLink to="/sales/invoices">sales invoice</TextLink> and choose Return goods.</> : null}
        </p>
      )
    }
    return <DataTable label="Credit notes" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Credit notes" crumbs={[{ label: 'Home', to: '/' }, { label: 'Credit notes' }]} />
      {content()}
    </>
  )
}
