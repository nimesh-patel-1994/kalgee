// UI-050 to UI-052: what the three stock master screens share: search, server paging, the states, the form dialog's opener and
// the row actions Stock, Stock in and Edit.
import type { UseQueryResult } from '@tanstack/react-query'
import { useId, useRef, useState, type ComponentType, type ReactNode } from 'react'
import { Link } from 'react-router'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { StockInDialog } from '@/features/stock/StockInDialog'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatMoney, formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { useDebounced } from '@/shared/use-debounced'
import type { MasterListParams } from './api'

export interface MasterRow {
  id: string
  name: string
  unitCode: string
  stockItemId: string
  onHandQty: number
  active?: boolean
}

export interface DialogProps<T> {
  /** Absent for a new one. */
  record?: T
  onClose: () => void
  onCloseAutoFocus: (event: Event) => void
}

export function MasterList<T extends MasterRow>({
  title,
  noun,
  module,
  searchHint,
  useList,
  leading,
  details = [],
  price,
  priceHeader,
  rowActions,
  FormDialog,
}: {
  title: string
  /** One record, in lower case ("raw material"). */
  noun: string
  module: string
  searchHint: string
  useList: (params: MasterListParams) => UseQueryResult<{ items: T[]; totalCount: number }>
  /** The columns before the unit, the first one naming the row. */
  leading: Columns<T>
  /** The columns between the unit and the quantity on hand. */
  details?: Columns<T>
  /** The master's price: shown, and pre-filled as the unit cost of a stock-in. */
  price: (row: T) => number | null | undefined
  priceHeader: string
  rowActions?: (row: T) => ReactNode
  FormDialog: ComponentType<DialogProps<T>>
}) {
  const searchId = useId()
  const [search, setSearch] = useState('')
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const q = useDebounced(search.trim())
  const list = useList({ ...toPageParams(pagination), ...(q && { q }) })
  const canCreate = usePermission(module, 'create')
  const canEdit = usePermission(module, 'edit')
  const canViewStock = usePermission('stock', 'view')
  const canCreateStock = usePermission('stock', 'create')
  const canStockIn = canCreateStock && canViewStock
  const [open, setOpen] = useState<{ kind: 'form'; record?: T } | { kind: 'stock-in'; record: T }>()
  const opener = useRef<HTMLButtonElement>(null)
  const show = (next: typeof open, button: HTMLButtonElement) => {
    opener.current = button
    setOpen(next)
  }
  const close = () => setOpen(undefined)
  const onCloseAutoFocus = (event: Event) => {
    event.preventDefault()
    if (opener.current?.isConnected) opener.current.focus()
  }

  const columns: Columns<T> = [
    ...leading,
    { id: 'unit', header: 'Unit', cell: ({ row }) => row.original.unitCode },
    ...details,
    { id: 'onHand', header: 'On hand', cell: ({ row }) => formatQuantity(row.original.onHandQty) },
    {
      id: 'price',
      header: priceHeader,
      cell: ({ row }) => {
        const value = price(row.original)
        return value == null ? '–' : formatMoney(value)
      },
    },
    {
      id: 'active',
      header: 'Status',
      cell: ({ row }) => (row.original.active === false ? <Badge variant="outline">Inactive</Badge> : <Badge variant="secondary">Active</Badge>),
    },
    {
      id: 'actions',
      header: 'Actions',
      cell: ({ row: { original: record } }) => (
        <span className="flex gap-2">
          {canViewStock && (
            <Button asChild variant="outline">
              <Link to={`/stock/${record.stockItemId}`} aria-label={`Stock of ${record.name}`}>
                Stock
              </Link>
            </Button>
          )}
          {canStockIn && (
            <Button type="button" variant="outline" aria-label={`Stock in ${record.name}`} onClick={(event) => show({ kind: 'stock-in', record }, event.currentTarget)}>
              Stock in
            </Button>
          )}
          {rowActions?.(record)}
          {canEdit && (
            <Button type="button" variant="outline" aria-label={`Edit ${record.name}`} onClick={(event) => show({ kind: 'form', record }, event.currentTarget)}>
              Edit
            </Button>
          )}
        </span>
      ),
    },
  ]

  function content() {
    if (list.isPending) return <LoadingRows label={`Loading ${title.toLowerCase()}`} />
    if (!list.data) return <ErrorWithRetry message={`The list could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    if (list.data.totalCount === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center text-muted-foreground">
          <p>{q ? 'Nothing matches this search.' : `No ${noun}s yet.`}</p>
          {!q && canCreate && (
            <Button type="button" onClick={(event) => show({ kind: 'form' }, event.currentTarget)}>
              Add the first {noun}
            </Button>
          )}
        </div>
      )
    }
    return <DataTable label={title} columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
  }

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: title }]}>
        {canCreate && (
          <Button type="button" onClick={(event) => show({ kind: 'form' }, event.currentTarget)}>
            New {noun}
          </Button>
        )}
      </PageHeader>
      <div className="space-y-4">
        <div className="grid w-full gap-1.5 sm:w-64">
          <Label htmlFor={searchId}>Search</Label>
          <Input
            id={searchId}
            type="search"
            value={search}
            maxLength={100}
            placeholder={searchHint}
            onChange={(event) => {
              setSearch(event.target.value)
              setPagination(FIRST_PAGE)
            }}
          />
        </div>
        {content()}
      </div>
      {open?.kind === 'form' && <FormDialog record={open.record} onClose={close} onCloseAutoFocus={onCloseAutoFocus} />}
      {open?.kind === 'stock-in' && (
        <StockInDialog stockItemId={open.record.stockItemId} name={open.record.name} price={price(open.record)} onClose={close} onCloseAutoFocus={onCloseAutoFocus} />
      )}
    </>
  )
}
