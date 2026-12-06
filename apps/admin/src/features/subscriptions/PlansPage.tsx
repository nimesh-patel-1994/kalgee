// UI-020: the plan list with type filter, "Show archived", server paging and archive with confirmation.
import { useId, useRef, useState } from 'react'
import { Link } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { ConfirmButton } from '@/shared/confirm-button'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Checkbox } from '@/shared/ui/checkbox'
import { Label } from '@/shared/ui/label'
import { TextLink } from '@/shared/ui/text-link'
import { useArchivePlanMutation, usePlansQuery, type Plan, type PlanListParams, type PlanType } from './api'
import { CYCLES, limitText, PLAN_TYPES } from './labels'

const ALL = 'all'

function Cycles({ plan }: { plan: Plan }) {
  return (
    <ul className="min-w-64 space-y-2 whitespace-normal">
      {plan.cycles.map((cycle) => (
        <li key={cycle.cycle}>
          <p className="font-medium">
            {CYCLES[cycle.cycle]}: {formatMoney(cycle.price)}
          </p>
          <p className="flex flex-wrap gap-x-4 text-muted-foreground">
            <span>Trial days: {cycle.trialDays}</span> <span>Grace days: {cycle.graceDays}</span>
          </p>
          <p className="flex flex-wrap gap-x-4 text-muted-foreground">
            <span>Staff: {limitText(cycle.maxStaff)}</span> <span>Products: {limitText(cycle.maxProducts)}</span>{' '}
            <span>Orders per month: {limitText(cycle.maxOrdersPerMonth)}</span>
          </p>
        </li>
      ))}
    </ul>
  )
}

export default function PlansPage() {
  const archivedId = useId()
  const results = useRef<HTMLElement>(null)
  const [planType, setPlanType] = useState(ALL)
  const [includeArchived, setIncludeArchived] = useState(false)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const params: PlanListParams = {
    ...toPageParams(pagination),
    ...(planType !== ALL && { planType: planType as PlanType }),
    ...(includeArchived && { includeArchived }),
  }
  const list = usePlansQuery(params)
  const archive = useArchivePlanMutation()
  const total = list.data?.totalCount ?? 0
  const filtered = planType !== ALL
  const firstPage = () => setPagination((current) => ({ ...current, pageIndex: 0 }))

  const newButton = (
    <Button asChild>
      <Link to="/platform/plans/new">New plan</Link>
    </Button>
  )

  const columns: Columns<Plan> = [
    {
      id: 'name',
      header: 'Name',
      cell: ({ row }) => (
        <div className="whitespace-normal md:min-w-40">
          <TextLink to={`/platform/plans/${row.original.id}`}>{row.original.name}</TextLink>
        </div>
      ),
    },
    { id: 'planType', header: 'Type', cell: ({ row }) => <div className="min-w-32 whitespace-normal">{PLAN_TYPES[row.original.planType]}</div> },
    { id: 'cycles', header: 'Billing cycles', cell: ({ row }) => <Cycles plan={row.original} /> },
    {
      id: 'status',
      header: 'Status',
      cell: ({ row }) => <Badge variant={row.original.archived ? 'secondary' : 'default'}>{row.original.archived ? 'Archived' : 'Available'}</Badge>,
    },
    {
      id: 'actions',
      header: 'Actions',
      cell: ({ row: { original: plan } }) =>
        !plan.archived && (
          <ConfirmButton
            label="Archive"
            accessibleLabel={`Archive ${plan.name}`}
            title={`Archive ${plan.name}?`}
            description="It can no longer be assigned. Companies that have it keep their terms."
            confirmLabel="Archive plan"
            destructive
            disabled={archive.isPending}
            focusAfterClose={results}
            onConfirm={() =>
              archive.mutate(plan, {
                onSuccess: () => toast.success(`${plan.name} was archived.`),
                onError: (error) => {
                  const failure = problemOf(error)
                  toast.error(
                    failure.code === 'conflict-version'
                      ? `${plan.name} was not archived: someone else changed it. Check the latest version and archive again.`
                      : writeMessage(failure),
                  )
                },
                // The row's button is gone or was replaced, so the focus goes to the list.
                onSettled: () => results.current?.focus(),
              })
            }
          />
        ),
    },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading plans" />
    if (list.isError) {
      return <ErrorWithRetry message={`The plan list could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (total === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No plan matches this filter.' : 'No plans yet. Create the first plan.'}</p>
          {filtered ? (
            <Button
              variant="outline"
              onClick={() => {
                setPlanType(ALL)
                firstPage()
              }}
            >
              Clear filters
            </Button>
          ) : (
            newButton
          )}
        </div>
      )
    }
    return (
      <DataTable label="Plans" columns={columns} rows={list.data.items} totalCount={total} pagination={pagination} onPaginationChange={setPagination} />
    )
  }

  return (
    <>
      <PageHeader title="Plans" crumbs={[{ label: 'Home', to: '/' }, { label: 'Plans' }]}>
        {list.data && (filtered || total > 0) && newButton}
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-end gap-3">
        <FilterSelect
          label="Plan type"
          value={planType}
          onChange={(value) => {
            setPlanType(value)
            firstPage()
          }}
          options={[[ALL, 'All types'], ...Object.entries(PLAN_TYPES)]}
        />
        <div className="flex min-h-9 items-center gap-2">
          <Checkbox
            id={archivedId}
            checked={includeArchived}
            onCheckedChange={(checked) => {
              setIncludeArchived(checked === true)
              firstPage()
            }}
          />
          <Label htmlFor={archivedId}>Show archived</Label>
        </div>
      </div>
      <section
        ref={results}
        tabIndex={-1}
        aria-label="Plan results"
        className="rounded-lg focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
      >
        {content()}
      </section>
    </>
  )
}
