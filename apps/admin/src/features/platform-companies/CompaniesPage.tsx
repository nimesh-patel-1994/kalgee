// UI-015: the company list with search, status filter, "Show deleted", server paging and sorting.
import { useId, useState } from 'react'
import type { SortingState } from '@tanstack/react-table'
import { Link } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatDate } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useDebounced } from '@/shared/use-debounced'
import { Button } from '@/shared/ui/button'
import { Checkbox } from '@/shared/ui/checkbox'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { TextLink } from '@/shared/ui/text-link'
import { useCompaniesQuery, useGstStatesQuery, type CompanyListParams, type CompanySummary } from './api'
import { CompanyStatusBadge } from './CompanyStatusBadge'
import { COMPANY_STATUSES } from './statuses'

const ALL = 'all'

export default function CompaniesPage() {
  const searchId = useId()
  const deletedId = useId()
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState(ALL)
  const [includeDeleted, setIncludeDeleted] = useState(false)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const [sorting, setSorting] = useState<SortingState>([{ id: 'name', desc: false }])
  const q = useDebounced(search.trim())
  const states = useGstStatesQuery()

  const { sort, ...page } = toPageParams(pagination, sorting)
  const params: CompanyListParams = {
    ...page,
    sort: sort as CompanyListParams['sort'], // only the sortable columns below; `status` ascending only
    ...(q && { q }),
    ...(status !== ALL && { status: status as CompanyListParams['status'] }),
    ...(includeDeleted && { includeDeleted }),
  }
  const list = useCompaniesQuery(params)
  const total = list.data?.totalCount ?? 0
  const filtered = Boolean(q) || status !== ALL
  const firstPage = () => setPagination((current) => ({ ...current, pageIndex: 0 }))

  const newButton = (
    <Button asChild>
      <Link to="/platform/companies/new">New company</Link>
    </Button>
  )

  const columns: Columns<CompanySummary> = [
    { id: 'name', header: 'Name', cell: ({ row }) => <TextLink to={`/platform/companies/${row.original.id}`}>{row.original.name}</TextLink> },
    { id: 'gstin', header: 'GSTIN', cell: ({ row }) => row.original.gstin },
    { id: 'state', header: 'State', cell: ({ row }) => states.data?.get(row.original.stateCode) ?? row.original.stateCode },
    { id: 'status', header: 'Status', cell: ({ row }) => <CompanyStatusBadge status={row.original.status} deleted={row.original.deleted} /> },
    { id: 'admin', header: 'Company Admin', cell: ({ row }) => row.original.adminName ?? <span className="text-muted-foreground">Not created</span> },
    { id: 'createdAt', header: 'Created', cell: ({ row }) => row.original.createdAt && formatDate(row.original.createdAt) },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading companies" />
    if (list.isError) {
      return <ErrorWithRetry message={`The company list could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (total === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No company matches these filters.' : 'No companies yet. Create the first company.'}</p>
          {filtered ? (
            <Button
              variant="outline"
              onClick={() => {
                setSearch('')
                setStatus(ALL)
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
      <DataTable
        label="Companies"
        columns={columns}
        rows={list.data.items}
        totalCount={total}
        pagination={pagination}
        onPaginationChange={setPagination}
        sorting={sorting}
        onSortingChange={(next) => {
          // The operation has no `-status`.
          setSorting(next.map((entry) => (entry.id === 'status' ? { ...entry, desc: false } : entry)))
          firstPage()
        }}
        sortable={['name', 'status', 'createdAt']}
      />
    )
  }

  return (
    <>
      <PageHeader title="Companies" crumbs={[{ label: 'Home', to: '/' }, { label: 'Companies' }]}>
        {list.data && (filtered || total > 0) && newButton}
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-end gap-3">
        <div className="grid w-full gap-1.5 sm:w-64">
          <Label htmlFor={searchId}>Search</Label>
          <Input
            id={searchId}
            type="search"
            value={search}
            maxLength={100}
            placeholder="Name or GSTIN"
            onChange={(event) => {
              setSearch(event.target.value)
              firstPage()
            }}
          />
        </div>
        <FilterSelect
          label="Status"
          value={status}
          onChange={(value) => {
            setStatus(value)
            firstPage()
          }}
          options={[[ALL, 'All statuses'], ...Object.entries(COMPANY_STATUSES).map(([key, { label }]): [string, string] => [key, label])]}
        />
        <div className="flex min-h-9 items-center gap-2">
          <Checkbox
            id={deletedId}
            checked={includeDeleted}
            onCheckedChange={(checked) => {
              setIncludeDeleted(checked === true)
              firstPage()
            }}
          />
          <Label htmlFor={deletedId}>Show deleted</Label>
        </div>
      </div>
      {content()}
    </>
  )
}
