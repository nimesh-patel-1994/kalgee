// UI-080: what each customer owes by days past due, with the unallocated credit and a totals row.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { companyToday } from '@/features/purchasing/receive-values'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { TextLink } from '@/shared/ui/text-link'
import { useReceivableAgeingQuery, type ReceivableAgeing } from './receipts-api'

type Row = ReceivableAgeing['items'][number]

type Bucket = 'notDue' | 'days1To30' | 'days31To60' | 'days61To90' | 'over90' | 'unallocatedCredit' | 'net'
const BUCKETS: [Bucket, string][] = [
  ['notDue', 'Not due'],
  ['days1To30', '1 to 30 days'],
  ['days31To60', '31 to 60 days'],
  ['days61To90', '61 to 90 days'],
  ['over90', 'Over 90 days'],
  ['unallocatedCredit', 'Unallocated credit'],
  ['net', 'Net owed'],
]

export default function ReceivableAgeingPage() {
  const [asOf, setAsOf] = useState(companyToday())
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const canCustomers = usePermission('customers', 'view')
  const list = useReceivableAgeingQuery({ ...toPageParams(pagination), asOf }, Boolean(asOf))

  const columns: Columns<Row> = [
    {
      id: 'customer',
      header: 'Customer',
      cell: ({ row }) => (canCustomers && row.original.customerId ? <TextLink to={`/sales/customers/${row.original.customerId}?tab=ledger`}>{row.original.customerName}</TextLink> : row.original.customerName),
    },
    ...BUCKETS.map(([key, header]) => ({ id: key, header, cell: ({ row }: { row: { original: Row } }) => formatMoney(row.original[key]) })),
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading receivable ageing" />
    if (!list.data) return <ErrorWithRetry message={`The receivable ageing could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    const { totals } = list.data
    if (list.data.totalCount === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No customer owes anything on this date.</p>
    return (
      <div className="grid grid-cols-1 gap-4">
        <DataTable label="Receivable ageing" columns={columns} rows={list.data.items.map((row) => ({ ...row, id: row.customerId ?? '' }))} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
        {/* The totals cover every customer, not only this page. */}
        {/* A scroll container without focusable content must itself be reachable (WCAG 2.1.1). */}
        {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex */}
        <div className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Totals of all customers, scrollable">
          <table aria-label="Totals of all customers" className="w-full text-right text-sm">
            <thead>
              <tr>
                <th scope="col" className="p-2 text-left">
                  All customers
                </th>
                {BUCKETS.map(([, header]) => (
                  <th key={header} scope="col" className="p-2">
                    {header}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              <tr className="border-t font-semibold">
                <th scope="row" className="p-2 text-left">
                  Totals
                </th>
                {BUCKETS.map(([key]) => (
                  <td key={key} className="p-2">
                    {formatMoney(totals[key])}
                  </td>
                ))}
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    )
  }

  return (
    <>
      <PageHeader title="Receivable ageing" crumbs={[{ label: 'Home', to: '/' }, { label: 'Receivable ageing' }]} />
      <div className="mb-4 max-w-xs">
        <FormField label="As of" error={asOf ? undefined : 'Enter a date.'}>
          {(control) => (
            <Input
              {...control}
              type="date"
              value={asOf}
              onChange={(event) => {
                setAsOf(event.target.value)
                setPagination((current) => ({ ...current, pageIndex: 0 }))
              }}
            />
          )}
        </FormField>
      </div>
      {asOf ? content() : null}
    </>
  )
}
