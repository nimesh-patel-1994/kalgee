// UI-041: the rows of a checked file, in file order, with their errors. Cell text and errors are rendered as text (UI-REV-020).
import { useRef, useState } from 'react'
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FilterSelect } from '@/shared/filter-select'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { useImportRowsQuery, type ImportJob, type ImportRow } from './api'
import { RowFixDialog } from './RowFixDialog'

const ACTIONS = { create: 'new', update: 'update', unchanged: 'no change' }

/** UI-059: the fixed columns of a product file; any other column holds a compliance field and is shown when a row fills it. */
const PRODUCT_COLUMNS = new Set([
  'sku', 'name', 'category', 'brand', 'unit', 'barcode', 'description', 'mrp', 'sellingPrice', 'costPrice', 'wholesalePrice',
  'hsnCode', 'taxType', 'taxRate', 'visibleOnWebsite', 'active',
])

export function ImportPreview({
  job,
  revalidating,
  onRevalidate,
  onRefused,
}: {
  job: ImportJob
  revalidating: boolean
  onRevalidate: () => void
  onRefused: (problem: AppProblem | undefined) => void
}) {
  const [filter, setFilter] = useState('all')
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useImportRowsQuery(job.id, { ...toPageParams(pagination), ...(filter === 'invalid' && { status: 'invalid' as const }) })
  const [fixing, setFixing] = useState<ImportRow>()
  const opener = useRef<HTMLButtonElement>(null)
  const revalidateButton = useRef<HTMLButtonElement>(null)
  // The last invalid row of a later page was fixed.
  if (list.data && list.data.items.length === 0 && pagination.pageIndex > 0 && !list.isPlaceholderData) {
    setPagination({ ...pagination, pageIndex: pagination.pageIndex - 1 })
  }
  const header = (key: string) => job.columns.find((column) => column.key === key)?.header ?? key
  const anyInvalid = list.data?.items.some((row) => row.status === 'invalid') ?? false
  const filled = (key: string) => list.data?.items.some((row) => (row.values[key] ?? '') !== '') ?? false
  const shownColumns = job.entity === 'products' ? job.columns.filter((column) => PRODUCT_COLUMNS.has(column.key) || filled(column.key)) : job.columns

  const columns: Columns<ImportRow> = [
    { id: 'row', header: 'Row', cell: ({ row }) => row.original.rowNumber },
    {
      id: 'status',
      header: 'Status',
      cell: ({ row: { original } }) =>
        original.status === 'invalid' ? (
          <Badge variant="destructive">Invalid</Badge>
        ) : (
          <Badge variant="secondary">{original.action ? `Valid, ${ACTIONS[original.action]}` : 'Valid'}</Badge>
        ),
    },
    {
      id: 'errors',
      header: 'Errors',
      cell: ({ row: { original } }) =>
        original.errors.length === 0 ? (
          'None'
        ) : (
          <ul className="w-56 whitespace-normal text-destructive">
            {original.errors.map((error, index) => (
              <li key={`${error.column}-${error.code}-${index}`} className="break-words">
                {error.column && `${header(error.column)}: `}
                {error.message}
              </li>
            ))}
          </ul>
        ),
    },
    ...(anyInvalid
      ? ([
          {
            id: 'actions',
            header: 'Actions',
            cell: ({ row: { original } }) =>
              original.status === 'invalid' && (
                <Button
                  type="button"
                  variant="outline"
                  aria-label={`Fix row ${original.rowNumber}`}
                  onClick={(event) => {
                    opener.current = event.currentTarget
                    onRefused(undefined)
                    setFixing(original)
                  }}
                >
                  Fix
                </Button>
              ),
          },
        ] satisfies Columns<ImportRow>)
      : []),
    ...shownColumns.map((column): Columns<ImportRow>[number] => ({
      id: `value:${column.key}`,
      header: column.header,
      cell: ({ row }) => (
        <div className="w-max max-w-64 break-words whitespace-pre-wrap">
          {row.original.values[column.key]}
          {/* Products: the error stands in the cell it belongs to, also when the cell is empty. */}
          {job.entity === 'products' &&
            row.original.errors
              .filter((error) => error.column === column.key)
              .map((error) => (
                <span key={error.code} className="block text-xs text-destructive">
                  {error.message}
                </span>
              ))}
        </div>
      ),
    })),
  ]

  function content() {
    if (list.isPending) return <LoadingRows label="Loading rows" />
    if (!list.data) {
      return <ErrorWithRetry message={`The rows could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.totalCount === 0) {
      return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">{filter === 'invalid' ? 'No invalid rows.' : 'No rows.'}</p>
    }
    return (
      <DataTable
        label="Rows of the file"
        columns={columns}
        rows={list.data.items}
        totalCount={list.data.totalCount}
        pagination={pagination}
        onPaginationChange={setPagination}
        focusable={!anyInvalid}
      />
    )
  }

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <FilterSelect
          label="Show"
          value={filter}
          onChange={(value) => {
            setFilter(value)
            setPagination((current) => ({ ...current, pageIndex: 0 }))
          }}
          options={[
            ['all', 'All rows'],
            ['invalid', 'Invalid rows'],
          ]}
        />
        <Button ref={revalidateButton} type="button" variant="outline" disabled={revalidating} onClick={onRevalidate}>
          Re-validate
        </Button>
      </div>
      {content()}
      {fixing && (
        <RowFixDialog
          jobId={job.id}
          columns={job.columns}
          row={fixing}
          onClose={() => setFixing(undefined)}
          onRefused={onRefused}
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            // A row that became valid has no Fix button any more.
            ;(opener.current?.isConnected ? opener.current : revalidateButton.current)?.focus()
          }}
        />
      )}
    </div>
  )
}
