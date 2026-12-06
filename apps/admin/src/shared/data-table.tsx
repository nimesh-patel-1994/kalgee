// Data grid of the list screens: TanStack Table in manual (server) paging and sorting mode (SD-109, DES-040).
import { tableFeatures, useTable, type CellContext, type ColumnDef, type PaginationState, type SortingState } from '@tanstack/react-table'
import { ArrowDown, ArrowUp, ArrowUpDown } from 'lucide-react'
import { Button } from '@/shared/ui/button'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/shared/ui/table'
import { PAGE_SIZES } from './paging'
import { PINNED_CELL } from './pinned-cell'

const features = tableFeatures({})
export type Columns<T extends object> = ColumnDef<typeof features, T>[]

interface Props<T extends object> {
  /** Names the table for assistive technology. */
  label: string
  columns: Columns<T>
  rows: T[]
  totalCount: number
  pagination: PaginationState
  onPaginationChange: (next: PaginationState) => void
  sorting?: SortingState
  onSortingChange?: (next: SortingState) => void
  /** Column ids the server can sort by (the operation's `sort` enum). */
  sortable?: string[]
  /** Set for a table without links or buttons, so the keyboard can scroll it. */
  focusable?: boolean
}

export function DataTable<T extends object>({ label, columns, rows, totalCount, pagination, onPaginationChange, sorting = [], onSortingChange, sortable = [], focusable }: Props<T>) {
  // Rows are keyed by record, so a cell's button or open confirmation never passes to another record when the list changes.
  const table = useTable({ features, columns, data: rows, getRowId: (row, index) => ('id' in row ? String(row.id) : String(index)) })
  // Cell functions are called, not mounted as components (FlexRender): pages rebuild their columns on each render,
  // which would remount every cell and drop its focus and state. So a cell function must not use hooks.
  const content = (context: CellContext<typeof features, T, unknown>) => {
    const { cell } = context.column.columnDef
    return typeof cell === 'function' ? cell(context) : cell
  }
  const { pageIndex, pageSize } = pagination
  const pages = Math.max(1, Math.ceil(totalCount / pageSize))

  return (
    <div className="space-y-3">
      {/* The scroll padding keeps a row focused by keyboard out from under the sticky header. */}
      <div className="[&_[data-slot=table-container]]:max-h-[70vh] [&_[data-slot=table-container]]:scroll-pt-12">
        <Table aria-label={label} focusable={focusable}>
          {/* BUG-003: the rows scroll inside the 70vh container, so the header sticks to the top of that container, not of the page. */}
          <TableHeader className="sticky top-0 z-20 shadow-[0_1px_0_var(--border)]">
            {table.getHeaderGroups().map((group) => (
              <TableRow key={group.id}>
                {group.headers.map((header, index) => {
                  const id = header.column.id
                  const sort = sorting.find((s) => s.id === id)
                  const canSort = sortable.includes(id)
                  const Icon = !sort ? ArrowUpDown : sort.desc ? ArrowDown : ArrowUp
                  return (
                    <TableHead
                      key={header.id}
                      aria-sort={canSort ? (sort ? (sort.desc ? 'descending' : 'ascending') : 'none') : undefined}
                      className={index === 0 ? 'sticky left-0 z-10 bg-muted' : undefined}
                    >
                      {canSort ? (
                        <Button variant="ghost" size="sm" className="hover:bg-background" onClick={() => onSortingChange?.([{ id, desc: sort ? !sort.desc : false }])}>
                          <table.FlexRender header={header} />
                          <Icon aria-hidden="true" />
                        </Button>
                      ) : (
                        <table.FlexRender header={header} />
                      )}
                    </TableHead>
                  )
                })}
              </TableRow>
            ))}
          </TableHeader>
          <TableBody>
            {table.getRowModel().rows.map((row) => (
              <TableRow key={row.id}>
                {row.getAllCells().map((cell, index) => (
                  <TableCell key={cell.id} className={index === 0 ? 'sticky left-0 bg-background font-medium' : undefined}>
                    {index === 0 ? (
                      <div className={PINNED_CELL}>{content(cell.getContext())}</div>
                    ) : (
                      content(cell.getContext())
                    )}
                  </TableCell>
                ))}
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </div>
      <div className="flex flex-wrap items-center justify-between gap-3 text-sm text-muted-foreground">
        <p>
          Page {pageIndex + 1} of {pages} ({totalCount} in total)
        </p>
        <div className="flex flex-wrap items-center gap-2">
          <Select value={String(pageSize)} onValueChange={(value) => onPaginationChange({ pageIndex: 0, pageSize: Number(value) })}>
            <SelectTrigger aria-label="Rows per page">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {PAGE_SIZES.map((size) => (
                <SelectItem key={size} value={String(size)}>
                  {size} rows
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <Button variant="outline" disabled={pageIndex === 0} onClick={() => onPaginationChange({ pageIndex: pageIndex - 1, pageSize })}>
            Previous
          </Button>
          <Button variant="outline" disabled={pageIndex + 1 >= pages} onClick={() => onPaginationChange({ pageIndex: pageIndex + 1, pageSize })}>
            Next
          </Button>
        </div>
      </div>
    </div>
  )
}
