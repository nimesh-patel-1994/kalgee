// UI-074: the company's customers by name.
import { useId, useState } from 'react'
import { Link } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { useGstStatesQuery } from '@/features/platform-companies/api'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { TextLink } from '@/shared/ui/text-link'
import { useDebounced } from '@/shared/use-debounced'
import { useCustomersQuery, type Customer } from './api'
import { CUSTOMER_TYPES } from './customer-values'

export default function CustomersPage() {
  const searchId = useId()
  const [search, setSearch] = useState('')
  const q = useDebounced(search.trim())
  const [type, setType] = useState('all')
  const [state, setState] = useState<'active' | 'inactive'>('active')
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const firstPage = () => setPagination((current) => ({ ...current, pageIndex: 0 }))
  const list = useCustomersQuery({
    ...toPageParams(pagination),
    active: state === 'active',
    ...(q && { q }),
    ...(type !== 'all' && { customerType: type as Customer['customerType'] }),
  })
  const states = useGstStatesQuery()
  const canCreate = usePermission('customers', 'create')
  const filtered = Boolean(q) || type !== 'all' || state !== 'active'
  const newButton = canCreate && (
    <Button asChild>
      <Link to="/sales/customers/new">New customer</Link>
    </Button>
  )
  const columns: Columns<Customer> = [
    { id: 'name', header: 'Name', cell: ({ row }) => <TextLink to={`/sales/customers/${row.original.id}`}>{row.original.name}</TextLink> },
    { id: 'mobile', header: 'Mobile', cell: ({ row }) => row.original.mobile },
    { id: 'gstin', header: 'GSTIN', cell: ({ row }) => row.original.gstin },
    { id: 'state', header: 'State', cell: ({ row }) => states.data?.get(row.original.stateCode ?? '') ?? row.original.stateCode },
    { id: 'type', header: 'Type', cell: ({ row }) => CUSTOMER_TYPES.find(([code]) => code === row.original.customerType)?.[1] },
    // Positive is owed by the customer; null until the server knows.
    { id: 'balance', header: 'Balance', cell: ({ row }) => (row.original.balance == null ? '' : formatMoney(row.original.balance)) },
    { id: 'active', header: 'Status', cell: ({ row }) => <Badge variant={row.original.active ? 'secondary' : 'outline'}>{row.original.active ? 'Active' : 'Inactive'}</Badge> },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading customers" />
    if (!list.data) return <ErrorWithRetry message={`The customers could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No customers match these filters.' : 'No customers yet.'}</p>
          {!filtered && newButton}
        </div>
      )
    }
    return <DataTable label="Customers" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Customers" crumbs={[{ label: 'Home', to: '/' }, { label: 'Customers' }]}>
        {(filtered || Boolean(list.data?.totalCount)) && newButton}
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-end gap-3">
        <div className="grid gap-1.5">
          <Label htmlFor={searchId}>Search</Label>
          <Input
            id={searchId}
            type="search"
            value={search}
            maxLength={100}
            onChange={(event) => {
              setSearch(event.target.value)
              firstPage()
            }}
          />
        </div>
        <FilterSelect
          label="Type"
          value={type}
          onChange={(value) => {
            setType(value)
            firstPage()
          }}
          options={[['all', 'All types'], ...CUSTOMER_TYPES]}
        />
        <FilterSelect
          label="Status"
          value={state}
          onChange={(value) => {
            setState(value as typeof state)
            firstPage()
          }}
          options={[
            ['active', 'Active'],
            ['inactive', 'Inactive'],
          ]}
        />
      </div>
      {content()}
    </>
  )
}
