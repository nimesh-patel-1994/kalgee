// UI-083: the output tax of a period with B2B and B2C (and credit notes) totalled apart.
import { useId, useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { companyToday } from '@/features/purchasing/receive-values'
import { addDays, formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { rangeProblem } from './receipt-values'
import { useSalesTaxSummaryQuery, type SalesTaxAmounts } from './returns-api'

const GROUPS = [
  ['invoices', 'Invoices'],
  ['creditNotes', 'Credit notes'],
  ['net', 'Net'],
] as const
const COLUMNS: [keyof SalesTaxAmounts, string][] = [
  ['count', 'Count'],
  ['taxable', 'Taxable'],
  ['cgst', 'CGST'],
  ['sgst', 'SGST'],
  ['igst', 'IGST'],
  ['total', 'Total'],
]
/** Net has no document count: invoices less credit notes is not a count of anything. */
const columnsOf = (group: string) => (group === 'net' ? COLUMNS.filter(([key]) => key !== 'count') : COLUMNS)
const TYPE_NAMES: Record<string, string> = { b2b: 'B2B', b2c: 'B2C' }

/** The first and last day of the month before `today`. */
function lastMonth(today: string) {
  const first = `${today.slice(0, 7)}-01`
  const last = addDays(first, -1)
  return { fromDate: `${last.slice(0, 7)}-01`, toDate: last }
}

export default function TaxSummaryPage() {
  const id = useId()
  const [range, setRange] = useState(() => lastMonth(companyToday()))
  const problem = rangeProblem(range.fromDate, range.toDate)
  const summary = useSalesTaxSummaryQuery(problem ? undefined : range)

  const cell = (group: Partial<SalesTaxAmounts>, key: keyof SalesTaxAmounts) => (key === 'count' ? group.count : formatMoney(group[key] ?? 0))

  function content() {
    if (problem) return null
    if (summary.isPending) return <LoadingRows label="Loading the tax summary" />
    if (!summary.data) return <ErrorWithRetry message={`The tax summary could not be loaded. ${writeMessage(problemOf(summary.error))}`} onRetry={() => void summary.refetch()} />
    const { rows, total, cancelledCount } = summary.data
    return (
      <div className="grid grid-cols-1 gap-3">
        {/* A scroll container without focusable content must itself be reachable (WCAG 2.1.1). */}
        {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex */}
        <div className="relative overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Sales tax by type">
          <table aria-label="Sales tax summary" className="w-full text-right text-sm">
            <thead>
              <tr>
                <th scope="col" rowSpan={2} className="sticky left-0 bg-background p-2 text-left">
                  Type
                </th>
                {GROUPS.map(([group, label]) => (
                  <th key={label} scope="colgroup" colSpan={columnsOf(group).length} className="border-l p-2 text-center">
                    {label}
                  </th>
                ))}
              </tr>
              <tr>
                {GROUPS.flatMap(([group]) =>
                  columnsOf(group).map(([key, label], index) => (
                    <th key={`${group}-${key}`} scope="col" className={index === 0 ? 'border-l p-2' : 'p-2'}>
                      <span className="sr-only">{GROUPS.find(([g]) => g === group)![1]} </span>
                      {label}
                    </th>
                  )),
                )}
              </tr>
            </thead>
            <tbody>
              {rows.map((row) => (
                <tr key={row.invoiceType} className="border-t">
                  <th scope="row" className="sticky left-0 bg-background p-2 text-left font-normal">
                    {TYPE_NAMES[row.invoiceType]}
                  </th>
                  {GROUPS.flatMap(([group]) =>
                    columnsOf(group).map(([key], index) => (
                      <td key={`${group}-${key}`} className={index === 0 ? 'border-l p-2' : 'p-2'}>
                        {cell(row[group], key)}
                      </td>
                    )),
                  )}
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr className="border-t font-semibold">
                <th scope="row" className="sticky left-0 bg-background p-2 text-left">
                  Total
                </th>
                <td colSpan={COLUMNS.length * 2} className="p-2 text-left font-normal text-muted-foreground">
                  Net of credit notes
                </td>
                {columnsOf('net').map(([key], index) => (
                  <td key={key} className={index === 0 ? 'border-l p-2' : 'p-2'}>
                    {cell(total, key)}
                  </td>
                ))}
              </tr>
            </tfoot>
          </table>
        </div>
        <p className="text-sm text-muted-foreground">Invoice taxable includes other charges (such as freight); credit-note taxable covers the returned goods only.</p>
        <p>Cancelled invoices (left out): {cancelledCount}</p>
      </div>
    )
  }

  return (
    <>
      <PageHeader title="Sales tax summary" crumbs={[{ label: 'Home', to: '/' }, { label: 'Sales tax summary' }]} />
      <div className="mb-4 flex flex-wrap items-end gap-3">
        <div className="grid gap-1.5">
          <Label htmlFor={`${id}-from`}>From date</Label>
          <Input
            id={`${id}-from`}
            type="date"
            value={range.fromDate}
            onChange={(event) =>
              setRange((current) => ({
                ...current,
                fromDate: event.target.value,
              }))
            }
          />
        </div>
        <div className="grid gap-1.5">
          <Label htmlFor={`${id}-to`}>To date</Label>
          <Input
            id={`${id}-to`}
            type="date"
            value={range.toDate}
            onChange={(event) =>
              setRange((current) => ({
                ...current,
                toDate: event.target.value,
              }))
            }
          />
        </div>
      </div>
      {problem && (
        <p role="alert" className="mb-4 text-sm text-destructive">
          {problem}
        </p>
      )}
      {content()}
    </>
  )
}
