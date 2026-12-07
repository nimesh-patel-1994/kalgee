// UI-049: stock on hand per stock type (tabs), with search and server paging.
import { useId, useState } from 'react'
import { useSearchParams } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatDay, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { TextLink } from '@/shared/ui/text-link'
import { useDebounced } from '@/shared/use-debounced'
import { useStockItemsQuery, type StockItemSummary, type StockItemType } from './api'
import { ITEM_TYPES } from './values'

const isItemType = (value: string | null): value is StockItemType => ITEM_TYPES.some(([type]) => type === value)

export default function StockPage() {
  const searchId = useId()
  const [params, setParams] = useSearchParams()
  const requested = params.get('type')
  const itemType: StockItemType = isItemType(requested) ? requested : 'finished-good'
  const [search, setSearch] = useState('')
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const q = useDebounced(search.trim())
  const list = useStockItemsQuery({ itemType, ...toPageParams(pagination), ...(q && { q }) })
  const total = list.data?.totalCount ?? 0
  const typeName = ITEM_TYPES.find(([type]) => type === itemType)?.[1] ?? ''

  const columns: Columns<StockItemSummary> = [
    { id: 'name', header: 'Item', cell: ({ row }) => <TextLink to={`/stock/${row.original.id}`}>{row.original.name}</TextLink> },
    { id: 'code', header: 'Code', cell: ({ row }) => row.original.code ?? '' },
    {
      id: 'onHand',
      header: 'On hand',
      cell: ({ row: { original } }) => (
        <span className="flex flex-wrap items-center gap-2">
          {formatQuantity(original.onHandQty ?? 0)} {original.unitCode}
          {original.belowMinimum && <Badge variant="destructive">Below minimum</Badge>}
        </span>
      ),
    },
    { id: 'minimum', header: 'Minimum', cell: ({ row }) => `${formatQuantity(row.original.minStockQty ?? 0)} ${row.original.unitCode ?? ''}` },
    { id: 'expiry', header: 'Nearest expiry', cell: ({ row }) => (row.original.nearestExpiry ? formatDay(row.original.nearestExpiry) : '–') },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading stock" />
    if (!list.data) return <ErrorWithRetry message={`The stock could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (total === 0) {
      return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">{q ? 'No items match this search.' : `No ${typeName.toLowerCase()} items yet.`}</p>
    }
    return <DataTable label={`Stock: ${typeName}`} columns={columns} rows={list.data.items} totalCount={total} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title="Stock on hand" crumbs={[{ label: 'Home', to: '/' }, { label: 'Stock on hand' }]} />
      <Tabs
        value={itemType}
        onValueChange={(next) => {
          setParams({ type: next })
          setPagination(FIRST_PAGE)
        }}
        activationMode="manual"
        className="gap-4"
      >
        <div className="overflow-x-auto">
          <TabsList aria-label="Stock type">
            {ITEM_TYPES.map(([type, label]) => (
              <TabsTrigger key={type} value={type}>
                {label}
              </TabsTrigger>
            ))}
          </TabsList>
        </div>
        <TabsContent value={itemType} className="space-y-4">
          <div className="grid w-full gap-1.5 sm:w-64">
            <Label htmlFor={searchId}>Search</Label>
            <Input
              id={searchId}
              type="search"
              value={search}
              maxLength={100}
              placeholder="Name or code"
              onChange={(event) => {
                setSearch(event.target.value)
                setPagination(FIRST_PAGE)
              }}
            />
          </div>
          {content()}
        </TabsContent>
      </Tabs>
    </>
  )
}
