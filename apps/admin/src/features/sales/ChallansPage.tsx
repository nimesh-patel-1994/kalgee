// UI-082: the company's delivery challans, newest first.
import { useId, useState } from 'react'
import { Link } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { formatDay, formatMoney } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { TextLink } from '@/shared/ui/text-link'
import { useDebounced } from '@/shared/use-debounced'
import { ChallanStatusBadge } from './ChallanStatusBadge'
import { purposeLabel, PURPOSES } from './challan-values'
import { useChallansQuery, type ChallanListParams, type DeliveryChallan } from './returns-api'

const ALL = 'all'
const NO_FILTERS = { q: '', status: ALL, purpose: ALL }

const columns: Columns<DeliveryChallan> = [
  { id: 'number', header: 'Number', cell: ({ row }) => <TextLink to={`/sales/challans/${row.original.id}`}>{row.original.number}</TextLink> },
  { id: 'date', header: 'Date', cell: ({ row }) => formatDay(row.original.challanDate) },
  { id: 'consignee', header: 'Consignee', cell: ({ row }) => row.original.consigneeName },
  { id: 'purpose', header: 'Purpose', cell: ({ row }) => purposeLabel(row.original.purpose) },
  { id: 'status', header: 'Status', cell: ({ row }) => <ChallanStatusBadge status={row.original.status} /> },
  { id: 'value', header: 'Value (information)', cell: ({ row }) => formatMoney(row.original.valueTotal) },
]

export default function ChallansPage() {
  const id = useId()
  const [filters, setFilters] = useState(NO_FILTERS)
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const set = (name: keyof typeof NO_FILTERS) => (value: string) => {
    setFilters((current) => ({ ...current, [name]: value }))
    setPagination((current) => ({ ...current, pageIndex: 0 }))
  }
  const q = useDebounced(filters.q.trim())
  const list = useChallansQuery({
    ...toPageParams(pagination),
    q: q || undefined,
    status: filters.status === ALL ? undefined : (filters.status as ChallanListParams['status']),
    purpose: filters.purpose === ALL ? undefined : (filters.purpose as ChallanListParams['purpose']),
  })
  const canCreate = usePermission('delivery_challans', 'create')
  const filtered = Object.entries(filters).some(([name, value]) => value !== NO_FILTERS[name as keyof typeof NO_FILTERS])
  const newButton = canCreate && (
    <Button asChild>
      <Link to="/sales/challans/new">New challan</Link>
    </Button>
  )

  function content() {
    if (list.isPending) return <LoadingRows label="Loading delivery challans" />
    if (!list.data) return <ErrorWithRetry message={`The delivery challans could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">{filtered ? 'No challans match these filters.' : 'No delivery challans yet.'}</p>
          {!filtered && newButton}
        </div>
      )
    }
    return <DataTable label="Delivery challans" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Delivery challans" crumbs={[{ label: 'Home', to: '/' }, { label: 'Delivery challans' }]}>
        {(filtered || Boolean(list.data?.totalCount)) && newButton}
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-end gap-3">
        <div className="grid gap-1.5">
          <Label htmlFor={`${id}-q`}>Number or consignee</Label>
          <Input id={`${id}-q`} type="search" value={filters.q} maxLength={100} onChange={(event) => set('q')(event.target.value)} />
        </div>
        <FilterSelect
          label="Status"
          value={filters.status}
          onChange={set('status')}
          options={[
            [ALL, 'All statuses'],
            ['open', 'Open'],
            ['closed', 'Closed'],
          ]}
        />
        <FilterSelect label="Purpose" value={filters.purpose} onChange={set('purpose')} options={[[ALL, 'All purposes'], ...PURPOSES]} />
      </div>
      {content()}
    </>
  )
}
