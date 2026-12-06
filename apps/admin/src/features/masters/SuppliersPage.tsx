// UI-039: the company's suppliers, with search, an active filter and server paging. Suppliers are never deleted (OQ-30).
import { useId, useState } from 'react'
import { Link } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { ExportButton, ImportButton } from '@/features/imports/FileActions'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { TextLink } from '@/shared/ui/text-link'
import { useDebounced } from '@/shared/use-debounced'
import { useSuppliersQuery, type Supplier } from './api'

const ALL = 'all'

export default function SuppliersPage() {
  const searchId = useId()
  const [search, setSearch] = useState('')
  const [active, setActive] = useState(ALL)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const q = useDebounced(search.trim())
  const list = useSuppliersQuery({ ...toPageParams(pagination), ...(q && { q }), ...(active !== ALL && { active: active === 'active' }) })
  const canCreate = usePermission('suppliers', 'create')
  const canEdit = usePermission('suppliers', 'edit')
  const total = list.data?.totalCount ?? 0
  const filtered = Boolean(q) || active !== ALL
  const firstPage = () => setPagination((current) => ({ ...current, pageIndex: 0 }))

  const addButton = canCreate && (
    <Button asChild>
      <Link to="/masters/suppliers/new">Add supplier</Link>
    </Button>
  )

  const columns: Columns<Supplier> = [
    { id: 'name', header: 'Name', cell: ({ row }) => <TextLink to={`/masters/suppliers/${row.original.id}`}>{row.original.name}</TextLink> },
    { id: 'gstin', header: 'GSTIN', cell: ({ row }) => row.original.gstin ?? 'None' },
    { id: 'state', header: 'State', cell: ({ row }) => row.original.stateName },
    { id: 'contact', header: 'Contact', cell: ({ row }) => [row.original.contactPerson, row.original.phone].filter(Boolean).join(', ') },
    { id: 'terms', header: 'Payment terms', cell: ({ row }) => `${row.original.paymentTermsDays ?? 0} days` },
    {
      id: 'status',
      header: 'Status',
      cell: ({ row }) => <Badge variant={row.original.active ? 'default' : 'secondary'}>{row.original.active ? 'Active' : 'Inactive'}</Badge>,
    },
    ...(canEdit
      ? ([
          {
            id: 'actions',
            header: () => <span className="sr-only">Actions</span>,
            cell: ({ row: { original: supplier } }) => (
              <Button asChild variant="outline">
                <Link to={`/masters/suppliers/${supplier.id}`} aria-label={`Edit ${supplier.name}`}>
                  Edit
                </Link>
              </Button>
            ),
          },
        ] satisfies Columns<Supplier>)
      : []),
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading suppliers" />
    if (!list.data) {
      return <ErrorWithRetry message={`The suppliers could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (total === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No suppliers match these filters.' : 'No suppliers yet.'}</p>
          {!filtered && addButton}
        </div>
      )
    }
    return <DataTable label="Suppliers" columns={columns} rows={list.data.items} totalCount={total} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Suppliers" crumbs={[{ label: 'Home', to: '/' }, { label: 'Suppliers' }]}>
        <div className="flex flex-wrap items-start gap-2">
          <ImportButton entity="suppliers" />
          <ExportButton entity="suppliers" q={q} />
          {list.data && (filtered || total > 0) && addButton}
        </div>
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
          value={active}
          onChange={(value) => {
            setActive(value)
            firstPage()
          }}
          options={[
            [ALL, 'All suppliers'],
            ['active', 'Active'],
            ['inactive', 'Inactive'],
          ]}
        />
      </div>
      {content()}
    </>
  )
}
