// UI-080: the turnover of the financial year so far, without GST, as B2B, B2C and total; the months open on request.
import { useId, useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { formatMonth, formatMoney } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { useTurnoverQuery } from './receipts-api'

/** '2627' reads "2026-27". */
const yearLabel = (financialYear: string) => `20${financialYear.slice(0, 2)}-${financialYear.slice(2)}`

export function TurnoverCard() {
  const turnover = useTurnoverQuery()
  const [open, setOpen] = useState(false)
  const monthsId = useId()

  if (turnover.isPending) return <LoadingRows label="Loading turnover" />
  if (!turnover.data) return <ErrorWithRetry message={`The turnover could not be loaded. ${writeMessage(problemOf(turnover.error))}`} onRetry={() => void turnover.refetch()} />
  const { net, months, financialYear } = turnover.data
  const figures: [string, number][] = [
    ['B2B', net.b2b],
    ['B2C', net.b2c],
    ['Total', net.total],
  ]
  return (
    <section aria-label="Turnover" className="mb-4 grid gap-3 rounded-lg border p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="font-semibold">Turnover this financial year (without GST)</h2>
        <span className="text-sm text-muted-foreground">{yearLabel(financialYear)}, after credit notes</span>
      </div>
      <dl className="grid grid-cols-1 gap-3 sm:grid-cols-3">
        {figures.map(([term, value]) => (
          <div key={term}>
            <dt className="text-muted-foreground">{term}</dt>
            <dd className={term === 'Total' ? 'text-xl font-semibold' : 'text-xl'}>{formatMoney(value)}</dd>
          </div>
        ))}
      </dl>
      <Button type="button" variant="outline" className="justify-self-start" aria-expanded={open} aria-controls={monthsId} onClick={() => setOpen(!open)}>
        {open ? 'Hide months' : 'Show months'}
      </Button>
      {open && (
        // A scroll container without focusable content must itself be reachable (WCAG 2.1.1).
        // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex
        <div id={monthsId} className="overflow-x-auto rounded-lg border" tabIndex={0} role="region" aria-label="Months of the year, scrollable">
          {months.length === 0 ? (
            <p className="p-3 text-muted-foreground">No sales yet this year.</p>
          ) : (
            <table aria-label="Turnover by month" className="w-full text-right text-sm">
              <thead>
                <tr>
                  {['Month', 'B2B', 'B2C', 'Total'].map((heading) => (
                    <th key={heading} scope="col" className="p-2 first:text-left">
                      {heading}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {months.map((row) => (
                  <tr key={row.month} className="border-t">
                    <th scope="row" className="p-2 text-left font-normal">
                      {formatMonth(row.month)}
                    </th>
                    <td className="p-2">{formatMoney(row.net.b2b)}</td>
                    <td className="p-2">{formatMoney(row.net.b2c)}</td>
                    <td className="p-2">{formatMoney(row.net.total)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
    </section>
  )
}
