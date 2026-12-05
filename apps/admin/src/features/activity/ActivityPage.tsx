// UI-030: the Super Admin activity log, filtered by company, person and dates. Read-only.
import { useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { AuditEntryItem } from '@/features/audit/HistoryButton'
import { words } from '@/features/audit/words'
import { problemOf } from '@/features/auth/messages'
import { useCompaniesQuery } from '@/features/platform-companies/api'
import { FilterSelect } from '@/shared/filter-select'
import { addDays, todayIn } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { MAX_PAGE_SIZE } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useActivityQuery } from './api'

const ALL = 'all'
const DEFAULT_DAYS = 30
const MAX_DAYS = 366

/** The start of a typed day in the browser's time zone, as the server wants it. */
const startOf = (day: string) => new Date(`${day}T00:00:00`).toISOString()

function rangeError(from: string, to: string) {
  if (!from || !to) return 'Enter both dates.'
  if (from > to) return 'The last day cannot be before the first day.'
  if (to >= addDays(from, MAX_DAYS)) return `Choose at most ${MAX_DAYS} days.`
  return undefined
}

export default function ActivityPage() {
  const today = todayIn(Intl.DateTimeFormat().resolvedOptions().timeZone)
  const [from, setFrom] = useState(() => addDays(today, -DEFAULT_DAYS + 1))
  const [to, setTo] = useState(today)
  const [companyId, setCompanyId] = useState(ALL)
  const [actor, setActor] = useState<{ id: string; name: string }>()
  const [fromLeft, setFromLeft] = useState(false)
  const invalid = rangeError(from, to)
  // shortcut(UI-030): the company filter offers the first 100 companies; upgrade to a searchable picker when there are more.
  const companies = useCompaniesQuery({ page: 1, pageSize: MAX_PAGE_SIZE, includeDeleted: true })
  const names = new Map((companies.data?.items ?? []).map((company) => [company.id, company.name]))
  const log = useActivityQuery(
    {
      // The end is exclusive: the start of the day after the last one.
      from: invalid ? '' : startOf(from),
      to: invalid ? '' : startOf(addDays(to, 1)),
      ...(companyId !== ALL && { companyId }),
      ...(actor && { actorUserId: actor.id }),
    },
    !invalid,
  )

  function content() {
    if (invalid) return <p className="text-muted-foreground">Correct the dates to see the activity.</p>
    if (log.isPending) return <LoadingRows label="Loading activity" />
    if (!log.data) {
      return <ErrorWithRetry message={`The activity log could not be loaded. ${writeMessage(problemOf(log.error))}`} onRetry={() => void log.refetch()} />
    }
    const entries = log.data.pages.flatMap((page) => page.items)
    if (entries.length === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No activity matches these filters.</p>
    return (
      <>
        <ol aria-label="Activity, newest first" className="max-w-3xl space-y-3">
          {entries.map((entry) => (
            <AuditEntryItem key={entry.id} entry={entry}>
              <p className="flex flex-wrap items-center gap-x-3 gap-y-1">
                <span>
                  {words(entry.entityType)}
                  {entry.companyId && `, ${entry.labels?.[entry.companyId] ?? 'Unknown'}`}
                </span>
                {entry.actorUserId && !actor && (
                  <Button
                    type="button"
                    variant="link"
                    size="sm"
                    onClick={() => setActor({ id: entry.actorUserId!, name: entry.actorName ?? 'this person' })}
                  >
                    Only actions by {entry.actorName ?? 'this person'}
                  </Button>
                )}
              </p>
            </AuditEntryItem>
          ))}
        </ol>
        {log.isFetchNextPageError && (
          <p role="alert" className="text-destructive">
            Older entries could not be loaded.
          </p>
        )}
        {log.hasNextPage && (
          <Button variant="outline" disabled={log.isFetchingNextPage} onClick={() => void log.fetchNextPage()}>
            {log.isFetchingNextPage ? 'Loading…' : 'Show older entries'}
          </Button>
        )}
      </>
    )
  }

  return (
    <>
      <PageHeader title="Activity log" crumbs={[{ label: 'Home', to: '/' }, { label: 'Activity log' }]} />
      <div className="space-y-4">
        <div className="grid gap-3 sm:flex sm:flex-wrap sm:items-start">
          <FilterSelect
            label="Company"
            value={companyId}
            onChange={setCompanyId}
            options={[[ALL, 'All companies'], ...[...names].map(([id, name]): [string, string] => [id, name])]}
          />
          <FormField label="From" required error={fromLeft && !from ? 'Enter the first day.' : undefined}>
            {(control) => <Input {...control} type="date" value={from} onChange={(event) => setFrom(event.target.value)} onBlur={() => setFromLeft(true)} />}
          </FormField>
          <FormField label="To" required error={invalid}>
            {(control) => <Input {...control} type="date" value={to} onChange={(event) => setTo(event.target.value)} />}
          </FormField>
        </div>
        {companyId !== ALL && <p className="text-sm text-muted-foreground">Actions that belong to no company are hidden while a company is chosen.</p>}
        {actor && (
          <p className="flex flex-wrap items-center gap-3">
            <span>Only actions by {actor.name}.</span>
            <Button type="button" variant="outline" onClick={() => setActor(undefined)}>
              Show everyone
            </Button>
          </p>
        )}
        {companies.isError && !companies.data && (
          <ErrorWithRetry message={`The companies could not be loaded. ${writeMessage(problemOf(companies.error))}`} onRetry={() => void companies.refetch()} />
        )}
        {content()}
      </div>
    </>
  )
}
