// UI-026: company counts, subscriptions ending soon, revenue by plan, signups and the reports.
import { useId, useState, type ReactNode } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { FilterSelect } from '@/shared/filter-select'
import { formatDay, formatMoney, formatMonth, formatNumber } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { TextLink } from '@/shared/ui/text-link'
import { useDashboardQuery } from './api'
import { Reports } from './Reports'
import { SimpleTable } from './SimpleTable'

const DAYS: [string, string][] = [7, 14, 30, 60, 90].map((days) => [String(days), `${days} days`])
const TILES = [
  ['totalCompanies', 'Companies'],
  ['activeCompanies', 'Active'],
  ['trialCompanies', 'Trial'],
  ['expiredCompanies', 'Expired'],
  ['suspendedCompanies', 'Suspended'],
] as const

function Panel({ title, children }: { title: string; children: ReactNode }) {
  const id = useId()
  return (
    <section aria-labelledby={id} className="min-w-0 space-y-2">
      <h2 id={id} className="text-xl font-semibold">
        {title}
      </h2>
      {children}
    </section>
  )
}

function Overview() {
  const [days, setDays] = useState('7')
  const dashboard = useDashboardQuery(Number(days))

  if (dashboard.isPending) return <LoadingRows label="Loading dashboard" />
  if (!dashboard.data) {
    return <ErrorWithRetry message={`The dashboard could not be loaded. ${writeMessage(problemOf(dashboard.error))}`} onRetry={() => void dashboard.refetch()} />
  }
  const data = dashboard.data
  return (
    <div className="space-y-6">
      <dl className="grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-5">
        {TILES.map(([key, label]) => (
          <div key={key} className="rounded-lg border bg-card p-4">
            <dt className="text-sm text-muted-foreground">{label}</dt>
            <dd className="text-3xl font-semibold">{formatNumber(data[key])}</dd>
          </div>
        ))}
      </dl>
      <Panel title="Subscriptions ending soon">
        <FilterSelect label="Ending within" value={days} onChange={setDays} options={DAYS} />
        <SimpleTable
          label="Subscriptions ending soon"
          headings={['Company', 'Plan', 'Ends on']}
          empty={`No subscription ends in the next ${days} days.`}
          rows={data.expiringSoon.map((item) => ({
            key: item.companyId,
            cells: [
              <TextLink key="company" to={`/platform/companies/${item.companyId}`}>
                {item.companyName}
              </TextLink>,
              item.planName,
              formatDay(item.endDate),
            ],
          }))}
        />
      </Panel>
      <div className="grid gap-6 lg:grid-cols-2">
        <Panel title="Revenue by plan, last 30 days">
          <SimpleTable
            label="Revenue by plan"
            headings={['Plan', 'Taxable value']}
            empty="No paid invoice in the last 30 days."
            rows={data.revenueByPlan.map((item) => ({ key: item.planName, cells: [item.planName, formatMoney(item.taxableValue)] }))}
          />
        </Panel>
        <Panel title="New signups by month">
          <SimpleTable
            label="New signups by month"
            headings={['Month', 'Companies']}
            empty="No signups yet."
            rows={data.newSignups.map((item) => ({ key: item.month, cells: [formatMonth(item.month), formatNumber(item.count)] }))}
          />
        </Panel>
      </div>
    </div>
  )
}

export default function PlatformDashboardPage() {
  return (
    <>
      <PageHeader title="Platform dashboard" crumbs={[{ label: 'Home', to: '/' }, { label: 'Platform dashboard' }]} />
      <div className="space-y-8">
        <Overview />
        <Reports />
      </div>
    </>
  )
}
