// UI-024: subscription invoices with company and status filters, server paging, issue, details, payment and PDF.
import { useMemo, useRef, useState } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { useCompaniesQuery } from '@/features/platform-companies/api'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatDay, formatMoney } from '@/shared/lib/format'
import { FIRST_PAGE, MAX_PAGE_SIZE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { useDownloadInvoiceMutation, useInvoicesQuery, type Invoice, type InvoiceListParams } from './api'
import { InvoiceDetailDialog, IssueInvoiceDialog, PaymentDialog } from './InvoiceDialogs'
import { INVOICE_STATUSES } from './labels'

const ALL = 'all'
type Choice = { kind: 'issue' } | { kind: 'view' | 'pay'; invoice: Invoice }
/** The open pop-up and the button that opened it. */
type Open = Choice & { opener: HTMLButtonElement }

function invoiceColumns(show: (next: Choice, button: HTMLButtonElement) => void, download: (invoice: Invoice) => void): Columns<Invoice> {
  return [
    { id: 'number', header: 'Number', cell: ({ row }) => row.original.number },
    { id: 'company', header: 'Company', cell: ({ row }) => <div className="min-w-40 whitespace-normal">{row.original.companyName}</div> },
    { id: 'issueDate', header: 'Issued', cell: ({ row }) => formatDay(row.original.issueDate) },
    { id: 'period', header: 'Period', cell: ({ row }) => `${formatDay(row.original.periodStart)} to ${formatDay(row.original.periodEnd)}` },
    { id: 'total', header: 'Total', cell: ({ row }) => formatMoney(row.original.total) },
    {
      id: 'status',
      header: 'Status',
      cell: ({ row }) => <Badge variant={INVOICE_STATUSES[row.original.status].variant}>{INVOICE_STATUSES[row.original.status].label}</Badge>,
    },
    {
      id: 'actions',
      header: 'Actions',
      cell: ({ row: { original: invoice } }) => (
        <span className="flex gap-2">
          <Button type="button" variant="outline" aria-label={`View ${invoice.number}`} onClick={(event) => show({ kind: 'view', invoice }, event.currentTarget)}>
            View
          </Button>
          <Button type="button" variant="outline" aria-label={`Download PDF of ${invoice.number}`} onClick={() => download(invoice)}>
            PDF
          </Button>
          {invoice.status === 'issued' && (
            <Button type="button" aria-label={`Record payment for ${invoice.number}`} onClick={(event) => show({ kind: 'pay', invoice }, event.currentTarget)}>
              Record payment
            </Button>
          )}
        </span>
      ),
    },
  ]
}

export function InvoiceList({ onOpenSettings }: { onOpenSettings: () => void }) {
  const [companyId, setCompanyId] = useState(ALL)
  const [status, setStatus] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const [open, setOpen] = useState<Open>()
  const results = useRef<HTMLElement>(null)
  const done = useRef(false)
  // shortcut(UI-024): the company pickers offer the first 100 companies (one page); upgrade to a searchable picker when there are more.
  const companies = useCompaniesQuery({ page: 1, pageSize: MAX_PAGE_SIZE })
  const options = (companies.data?.items ?? []).map((company): [string, string] => [company.id, company.name])
  const params: InvoiceListParams = {
    ...toPageParams(pagination),
    ...(companyId !== ALL && { companyId }),
    ...(status !== ALL && { status: status as InvoiceListParams['status'] }),
  }
  const list = useInvoicesQuery(params)
  const { mutate: download } = useDownloadInvoiceMutation()
  const filtered = companyId !== ALL || status !== ALL
  // Stable, so a re-render does not replace the row buttons: the focus can return to the one that opened a pop-up.
  const columns = useMemo(
    () =>
      invoiceColumns(
        (next, opener) => setOpen({ ...next, opener }),
        (invoice) =>
          download(invoice, { onError: (error) => toast.error(`The PDF could not be downloaded. ${writeMessage(problemOf(error))}`) }),
      ),
    [download],
  )

  const filter = (set: (value: string) => void) => (value: string) => {
    set(value)
    setPagination((current) => ({ ...current, pageIndex: 0 }))
  }
  const dialog = {
    onClose: (succeeded: boolean) => {
      done.current = succeeded
      setOpen(undefined)
    },
    // After a payment the row's button is gone, so the focus goes to the list; otherwise back to the opener.
    onCloseAutoFocus: (event: Event) => {
      event.preventDefault()
      const button = open?.opener
      if (button?.isConnected && !(done.current && open?.kind === 'pay')) button.focus()
      else results.current?.focus()
    },
  }

  function content() {
    if (list.isPending) return <LoadingRows label="Loading invoices" />
    if (list.isError) {
      return <ErrorWithRetry message={`The invoice list could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.totalCount === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No invoice matches these filters.' : 'No invoices yet.'}</p>
          {filtered && (
            <Button
              variant="outline"
              onClick={() => {
                setCompanyId(ALL)
                filter(setStatus)(ALL)
              }}
            >
              Clear filters
            </Button>
          )}
        </div>
      )
    }
    return (
      <DataTable
        label="Invoices"
        columns={columns}
        rows={list.data.items}
        totalCount={list.data.totalCount}
        pagination={pagination}
        onPaginationChange={setPagination}
      />
    )
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div className="flex flex-wrap items-end gap-3">
          <FilterSelect label="Company" value={companyId} onChange={filter(setCompanyId)} options={[[ALL, 'All companies'], ...options]} />
          <FilterSelect
            label="Status"
            value={status}
            onChange={filter(setStatus)}
            options={[[ALL, 'All statuses'], ...Object.entries(INVOICE_STATUSES).map(([key, { label }]): [string, string] => [key, label])]}
          />
        </div>
        <Button
          type="button"
          onClick={(event) => setOpen({ kind: 'issue', opener: event.currentTarget })}
        >
          Issue invoice
        </Button>
      </div>
      {companies.isError && !companies.data && (
        <ErrorWithRetry message={`The companies could not be loaded. ${writeMessage(problemOf(companies.error))}`} onRetry={() => void companies.refetch()} />
      )}
      <section ref={results} tabIndex={-1} aria-label="Invoice results" className="rounded-lg focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none">
        {content()}
      </section>
      {open?.kind === 'issue' && (
        <IssueInvoiceDialog
          {...dialog}
          companies={options}
          defaultCompanyId={companyId === ALL ? '' : companyId}
          onOpenSettings={() => {
            setOpen(undefined)
            onOpenSettings()
          }}
        />
      )}
      {open?.kind === 'view' && <InvoiceDetailDialog {...dialog} invoice={open.invoice} />}
      {open?.kind === 'pay' && <PaymentDialog {...dialog} invoice={open.invoice} />}
    </div>
  )
}
