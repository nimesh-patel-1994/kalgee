// UI-011: staff list with search, status and role filters, server paging and sorting.
import { useId, useState } from 'react'
import type { SortingState } from '@tanstack/react-table'
import { Link } from 'react-router'
import { useRoleOptionsQuery } from '@/features/access/api'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { useDebounced } from '@/shared/use-debounced'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { TextLink } from '@/shared/ui/text-link'
import { useStaffListQuery, type StaffListParams, type StaffSummary } from './api'
import { StatusAction, StatusBadge } from './StaffStatus'
import { useUnmanageableReason } from './use-manageable'

const ALL = 'all'

export default function StaffListPage() {
  const searchId = useId()
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState(ALL)
  const [roleId, setRoleId] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const [sorting, setSorting] = useState<SortingState>([{ id: 'fullName', desc: false }])
  const q = useDebounced(search.trim())
  const canCreate = usePermission('staff', 'create')
  const canEdit = usePermission('staff', 'edit')
  const canViewRoles = usePermission('roles', 'view')
  const roles = useRoleOptionsQuery(canViewRoles)
  const unmanageable = useUnmanageableReason()

  const { sort, ...page } = toPageParams(pagination, sorting)
  const params: StaffListParams = {
    ...page,
    sort: sort as StaffListParams['sort'], // only `fullName` is sortable in the table
    ...(q && { q }),
    ...(status !== ALL && { status: status as StaffListParams['status'] }),
    ...(roleId !== ALL && { roleId }),
  }
  const list = useStaffListQuery(params)
  const total = list.data?.totalCount ?? 0
  const filtered = Boolean(q) || status !== ALL || roleId !== ALL
  const firstPage = () => setPagination((current) => ({ ...current, pageIndex: 0 }))
  /** A new filter starts again on the first page. */
  const filter = (set: (value: string) => void) => (value: string) => {
    set(value)
    firstPage()
  }

  const addButton = canCreate && (
    <Button asChild>
      <Link to="/staff/new">Add staff</Link>
    </Button>
  )

  const columns: Columns<StaffSummary> = [
    { id: 'fullName', header: 'Name', cell: ({ row }) => <TextLink to={`/staff/${row.original.id}`}>{row.original.fullName}</TextLink> },
    { id: 'email', header: 'Email', cell: ({ row }) => row.original.email },
    { id: 'mobile', header: 'Mobile', cell: ({ row }) => row.original.mobile },
    { id: 'roles', header: 'Roles', cell: ({ row }) => row.original.roles.map((role) => role.name).join(', ') },
    { id: 'status', header: 'Status', cell: ({ row }) => <StatusBadge status={row.original.status} /> },
    {
      id: 'actions',
      header: () => <span className="sr-only">Actions</span>,
      cell: ({ row: { original: staff } }) =>
        canEdit &&
        !unmanageable(staff) && (
          <span className="flex justify-end gap-2">
            <Button asChild variant="outline">
              <Link to={`/staff/${staff.id}`} aria-label={`Edit ${staff.fullName}`}>
                Edit
              </Link>
            </Button>
            <StatusAction staff={staff} />
          </span>
        ),
    },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading staff" />
    if (list.isError) {
      return <ErrorWithRetry message={`The staff list could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (total === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No staff match these filters.' : 'No staff yet.'}</p>
          {!filtered && addButton}
        </div>
      )
    }
    return (
      <DataTable
        label="Staff"
        columns={columns}
        rows={list.data.items}
        totalCount={total}
        pagination={pagination}
        onPaginationChange={setPagination}
        sorting={sorting}
        onSortingChange={(next) => {
          setSorting(next)
          firstPage()
        }}
        sortable={['fullName']}
      />
    )
  }

  return (
    <>
      <PageHeader title="Staff" crumbs={[{ label: 'Home', to: '/' }, { label: 'Staff' }]}>
        {list.data && (filtered || total > 0) && addButton}
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-end gap-3">
        <div className="grid w-full gap-1.5 sm:w-64">
          <Label htmlFor={searchId}>Search</Label>
          <Input id={searchId} type="search" value={search} maxLength={100} placeholder="Name, email or mobile" onChange={(event) => filter(setSearch)(event.target.value)} />
        </div>
        <FilterSelect
          label="Status"
          value={status}
          onChange={filter(setStatus)}
          options={[
            [ALL, 'All statuses'],
            ['invited', 'Invited'],
            ['active', 'Active'],
            ['inactive', 'Inactive'],
          ]}
        />
        {canViewRoles && (
          <FilterSelect
            label="Role"
            value={roleId}
            onChange={filter(setRoleId)}
            options={[[ALL, 'All roles'], ...(roles.data?.items ?? []).map((role): [string, string] => [role.id, role.name])]}
          />
        )}
      </div>
      {content()}
    </>
  )
}
