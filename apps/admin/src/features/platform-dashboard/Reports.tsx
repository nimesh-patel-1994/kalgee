// UI-026: revenue, churn and plan distribution for a date range (both days included, at most 366 days).
import { useId, useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { addDays, formatMoney, formatMonth, formatNumber, todayIn } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useReportQuery, type ReportKind } from './api'
import { SimpleTable } from './SimpleTable'

const MAX_DAYS = 366
// `value` of churn and plan distribution is a share from 0 to 1.
const percent = (share: number) => `${formatNumber(share * 100)}%`

const REPORTS: Record<ReportKind, { title: string; headings: [string, string, string]; label: (text: string) => string; value: (value: number) => string }> = {
  revenue: { title: 'Revenue', headings: ['Month', 'Taxable value', 'Paid invoices'], label: formatMonth, value: formatMoney },
  churn: { title: 'Churn', headings: ['Month', 'Churn rate', 'Subscriptions ended'], label: formatMonth, value: percent },
  'plan-distribution': { title: 'Plan distribution', headings: ['Plan', 'Share', 'Companies'], label: (text) => text, value: percent },
}

function rangeError(from: string, to: string) {
  if (!from || !to) return 'Enter both dates.'
  if (from > to) return 'The last day cannot be before the first day.'
  if (to >= addDays(from, MAX_DAYS)) return `Choose at most ${MAX_DAYS} days.`
  return undefined
}

function Report({ kind, from, to, valid }: { kind: ReportKind; from: string; to: string; valid: boolean }) {
  const headingId = useId()
  const report = useReportQuery(kind, { from, to }, valid)
  const { title, headings, label, value } = REPORTS[kind]

  function content() {
    if (!valid) return <p className="text-muted-foreground">Correct the dates to see this report.</p>
    if (report.isPending) return <LoadingRows label={`Loading ${title.toLowerCase()} report`} />
    if (report.isError) {
      return <ErrorWithRetry message={`The ${title.toLowerCase()} report could not be loaded. ${writeMessage(problemOf(report.error))}`} onRetry={() => void report.refetch()} />
    }
    return (
      <SimpleTable
        label={`${title} report`}
        headings={headings}
        empty="Nothing to report in these dates."
        rows={report.data.rows.map((row) => ({ key: row.label, cells: [label(row.label), value(row.value), row.count ?? ''] }))}
      />
    )
  }

  return (
    <section aria-labelledby={headingId} className="min-w-0 space-y-2">
      <h3 id={headingId} className="text-base font-semibold">
        {title}
      </h3>
      {content()}
    </section>
  )
}

export function Reports() {
  const headingId = useId()
  // The platform's dates are Indian dates.
  const today = todayIn('Asia/Kolkata')
  const [from, setFrom] = useState(() => addDays(today, -89))
  const [to, setTo] = useState(today)
  const [fromLeft, setFromLeft] = useState(false)
  const error = rangeError(from, to)

  return (
    <section aria-labelledby={headingId} className="space-y-4">
      <h2 id={headingId} className="text-xl font-semibold">
        Reports
      </h2>
      <div className="grid gap-3 sm:flex sm:items-start">
        <FormField label="From" required error={fromLeft && !from ? 'Enter the first day.' : undefined}>
          {(control) => <Input {...control} type="date" value={from} onChange={(event) => setFrom(event.target.value)} onBlur={() => setFromLeft(true)} />}
        </FormField>
        <FormField label="To" required error={error}>
          {(control) => <Input {...control} type="date" value={to} onChange={(event) => setTo(event.target.value)} />}
        </FormField>
      </div>
      {(Object.keys(REPORTS) as ReportKind[]).map((kind) => (
        <Report key={kind} kind={kind} from={from} to={to} valid={!error} />
      ))}
    </section>
  )
}
