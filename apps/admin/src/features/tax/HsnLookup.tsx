// UI-040: look up an HSN code by its digits or by words of its description.
import { useId, useState } from 'react'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { DataTable, type Columns } from '@/shared/data-table'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { useDebounced } from '@/shared/use-debounced'
import { useHsnCodesQuery, type HsnCode } from './api'

const columns: Columns<HsnCode> = [
  { id: 'code', header: 'HSN code', cell: ({ row }) => row.original.code },
  { id: 'description', header: 'Description', cell: ({ row }) => <span className="whitespace-normal">{row.original.description}</span> },
]

export function HsnLookup() {
  const searchId = useId()
  const headingId = useId()
  const [search, setSearch] = useState('')
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const q = useDebounced(search.trim())
  const list = useHsnCodesQuery({ ...toPageParams(pagination), ...(q && { q }) })

  function content() {
    if (list.isPending) return <LoadingRows label="Loading HSN codes" />
    if (!list.data) {
      return <ErrorWithRetry message={`The HSN codes could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.totalCount === 0) {
      return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">{q ? 'No HSN codes match the search.' : 'No HSN codes.'}</p>
    }
    return (
      <DataTable
        label="HSN codes"
        columns={columns}
        rows={list.data.items}
        totalCount={list.data.totalCount}
        pagination={pagination}
        onPaginationChange={setPagination}
        focusable
      />
    )
  }

  return (
    <section aria-labelledby={headingId} className="space-y-3">
      <h2 id={headingId} className="text-lg font-semibold">
        HSN lookup
      </h2>
      <div className="grid w-full gap-1.5 sm:w-80">
        <Label htmlFor={searchId}>Search HSN codes</Label>
        <Input
          id={searchId}
          type="search"
          value={search}
          maxLength={100}
          placeholder="Code or words"
          onChange={(event) => {
            setSearch(event.target.value)
            setPagination((current) => ({ ...current, pageIndex: 0 }))
          }}
        />
      </div>
      {content()}
    </section>
  )
}
