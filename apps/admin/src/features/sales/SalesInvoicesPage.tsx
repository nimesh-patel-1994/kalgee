// UI-075, UI-080: the company's sales invoices, newest first.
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
import { useEveryCustomerQuery, useInvoicesQuery, type InvoiceListParams, type SalesInvoiceSummary } from './api'
import { StatusBadge, TypeBadge } from './InvoiceBadges'
import { TurnoverCard } from './TurnoverCard'
import { BILL_TYPES, billTypeLabel } from './invoice-values'

const ALL = 'all'
const NO_FILTERS = { q: '', customerId: ALL, billType: ALL, invoiceType: ALL, status: ALL, fromDate: '', toDate: '' }

const columns: Columns<SalesInvoiceSummary> = [
  { id: 'number', header: 'Number', cell: ({ row }) => <TextLink to={`/sales/invoices/${row.original.id}`}>{row.original.number}</TextLink> },
  { id: 'date', header: 'Date', cell: ({ row }) => formatDay(row.original.invoiceDate) },
  { id: 'buyer', header: 'Buyer', cell: ({ row }) => row.original.buyerName },
  { id: 'billType', header: 'Bill type', cell: ({ row }) => billTypeLabel(row.original.billType) },
  { id: 'type', header: 'Type', cell: ({ row }) => <TypeBadge type={row.original.invoiceType} /> },
  { id: 'status', header: 'Status', cell: ({ row }) => <StatusBadge status={row.original.status} /> },
  { id: 'total', header: 'Total', cell: ({ row }) => formatMoney(row.original.grandTotal) },
  { id: 'outstanding', header: 'Outstanding', cell: ({ row }) => (row.original.outstanding == null ? '' : formatMoney(row.original.outstanding)) },
  { id: 'due', header: 'Due date', cell: ({ row }) => row.original.dueDate && formatDay(row.original.dueDate) },
]

export default function SalesInvoicesPage() {
  const id = useId()
  const [filters, setFilters] = useState(NO_FILTERS)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const set = (name: keyof typeof NO_FILTERS) => (value: string) => {
    setFilters((current) => ({ ...current, [name]: value }))
    setPagination((current) => ({ ...current, pageIndex: 0 }))
  }
  const q = useDebounced(filters.q.trim())
  const chosen = (value: string) => (value === ALL || !value ? undefined : value)
  const list = useInvoicesQuery({
    ...toPageParams(pagination),
    q: q || undefined,
    customerId: chosen(filters.customerId),
    billType: chosen(filters.billType) as InvoiceListParams['billType'],
    invoiceType: chosen(filters.invoiceType) as InvoiceListParams['invoiceType'],
    status: chosen(filters.status) as InvoiceListParams['status'],
    fromDate: filters.fromDate || undefined,
    toDate: filters.toDate || undefined,
  })
  const canCreate = usePermission('sales_invoices', 'create')
  // shortcut(UI-075): every active customer is loaded for the filter; upgrade to a search box when a company has hundreds.
  const customers = useEveryCustomerQuery(usePermission('customers', 'view'))
  const filtered = Object.entries(filters).some(([name, value]) => value !== NO_FILTERS[name as keyof typeof NO_FILTERS])
  const newButton = canCreate && (
    <Button asChild>
      <Link to="/sales/invoices/new">New invoice</Link>
    </Button>
  )

  const input = (name: 'q' | 'fromDate' | 'toDate', label: string, type: string) => (
    <div className="grid gap-1.5">
      <Label htmlFor={`${id}-${name}`}>{label}</Label>
      <Input id={`${id}-${name}`} type={type} value={filters[name]} maxLength={100} onChange={(event) => set(name)(event.target.value)} />
    </div>
  )

  function content() {
    if (list.isPending) return <LoadingRows label="Loading sales invoices" />
    if (!list.data) return <ErrorWithRetry message={`The sales invoices could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No invoices match these filters.' : 'No invoices yet.'}</p>
          {!filtered && newButton}
        </div>
      )
    }
    return <DataTable label="Sales invoices" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Sales invoices" crumbs={[{ label: 'Home', to: '/' }, { label: 'Sales invoices' }]}>
        {(filtered || Boolean(list.data?.totalCount)) && newButton}
      </PageHeader>
      <TurnoverCard />
      <div className="mb-4 flex flex-wrap items-end gap-3">
        {input('q', 'Number or buyer', 'search')}
        {input('fromDate', 'From date', 'date')}
        {input('toDate', 'To date', 'date')}
        {customers.data && (
          <FilterSelect
            label="Customer"
            value={filters.customerId}
            onChange={set('customerId')}
            options={[[ALL, 'All customers'], ...customers.data.map((c): [string, string] => [c.id, c.name])]}
          />
        )}
        <FilterSelect label="Bill type" value={filters.billType} onChange={set('billType')} options={[[ALL, 'All bill types'], ...BILL_TYPES]} />
        <FilterSelect
          label="Invoice type"
          value={filters.invoiceType}
          onChange={set('invoiceType')}
          options={[
            [ALL, 'B2B and B2C'],
            ['b2b', 'B2B'],
            ['b2c', 'B2C'],
          ]}
        />
        <FilterSelect
          label="Status"
          value={filters.status}
          onChange={set('status')}
          options={[
            [ALL, 'All statuses'],
            ['issued', 'Issued'],
            ['cancelled', 'Cancelled'],
            ['open', 'Open'],
            ['paid', 'Paid'],
          ]}
        />
      </div>
      {content()}
    </>
  )
}
