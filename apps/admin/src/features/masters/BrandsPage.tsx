// UI-037: the company's brands, with search.
import { useId, useRef, useState } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { ExportButton, ImportButton } from '@/features/imports/FileActions'
import { ConfirmButton } from '@/shared/confirm-button'
import { DataTable, type Columns } from '@/shared/data-table'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { useDebounced } from '@/shared/use-debounced'
import { useBrandsQuery, useDeleteBrandMutation, type Brand } from './api'
import { BrandDialog } from './BrandDialog'

export default function BrandsPage() {
  const searchId = useId()
  const [search, setSearch] = useState('')
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const q = useDebounced(search.trim())
  const list = useBrandsQuery({ ...toPageParams(pagination), ...(q && { q }) })
  const remove = useDeleteBrandMutation()
  const canCreate = usePermission('brands', 'create')
  const canEdit = usePermission('brands', 'edit')
  const canDelete = usePermission('brands', 'delete')
  /** The open form: a new brand (`null`) or the edited one. */
  const [editing, setEditing] = useState<Brand | null>()
  const opener = useRef<HTMLButtonElement>(null)
  const open = (brand: Brand | null, button: HTMLButtonElement) => {
    opener.current = button
    setEditing(brand)
  }
  // The last brand of a later page was deleted.
  if (list.data && list.data.items.length === 0 && pagination.pageIndex > 0 && !list.isPlaceholderData) {
    setPagination({ ...pagination, pageIndex: pagination.pageIndex - 1 })
  }

  const columns: Columns<Brand> = [
    { id: 'name', header: 'Name', cell: ({ row }) => row.original.name },
    ...(canEdit || canDelete
      ? ([
          {
            id: 'actions',
            header: 'Actions',
            cell: ({ row: { original: brand } }) => (
              <span className="flex gap-2">
                {canEdit && (
                  <Button type="button" variant="outline" aria-label={`Edit ${brand.name}`} onClick={(event) => open(brand, event.currentTarget)}>
                    Edit
                  </Button>
                )}
                {canDelete && (
                  <ConfirmButton
                    destructive
                    label="Delete"
                    accessibleLabel={`Delete ${brand.name}`}
                    title={`Delete ${brand.name}?`}
                    description="The brand is removed. This cannot be undone."
                    confirmLabel="Delete brand"
                    disabled={remove.isPending}
                    onConfirm={() => remove.mutate(brand.id, { onSuccess: () => toast.success(`${brand.name} was deleted.`) })}
                  />
                )}
              </span>
            ),
          },
        ] satisfies Columns<Brand>)
      : []),
  ]

  function refusal() {
    const failure = problemOf(remove.error)
    const name = list.data?.items.find((brand) => brand.id === remove.variables)?.name ?? 'The brand'
    const why = failure.code === 'brand-in-use' ? 'Products use it.' : writeMessage(failure)
    return `${name} was not deleted. ${why}`
  }

  function content() {
    if (list.isPending) return <LoadingRows label="Loading brands" />
    if (!list.data) {
      return <ErrorWithRetry message={`The brands could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.totalCount === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center text-muted-foreground">
          <p>{q ? 'No brands match the search.' : 'No brands yet.'}</p>
          {canCreate && !q && (
            <Button type="button" onClick={(event) => open(null, event.currentTarget)}>
              Add the first brand
            </Button>
          )}
        </div>
      )
    }
    return (
      <DataTable
        label="Brands"
        columns={columns}
        rows={list.data.items}
        totalCount={list.data.totalCount}
        pagination={pagination}
        onPaginationChange={setPagination}
        focusable={!canEdit && !canDelete}
      />
    )
  }

  return (
    <>
      <PageHeader title="Brands" crumbs={[{ label: 'Home', to: '/' }, { label: 'Brands' }]}>
        <div className="flex flex-wrap items-start gap-2">
          <ImportButton entity="brands" />
          <ExportButton entity="brands" q={q} />
          {canCreate && (
            <Button type="button" onClick={(event) => open(null, event.currentTarget)}>
              New brand
            </Button>
          )}
        </div>
      </PageHeader>
      <div className="space-y-4">
        <div className="grid w-full gap-1.5 sm:w-64">
          <Label htmlFor={searchId}>Search</Label>
          <Input
            id={searchId}
            type="search"
            value={search}
            maxLength={100}
            placeholder="Brand name"
            onChange={(event) => {
              setSearch(event.target.value)
              setPagination((current) => ({ ...current, pageIndex: 0 }))
            }}
          />
        </div>
        {remove.isError && <FormError>{refusal()}</FormError>}
        {content()}
      </div>
      {editing !== undefined && (
        <BrandDialog
          brand={editing ?? undefined}
          onClose={() => setEditing(undefined)}
          onCloseAutoFocus={(event) => {
            event.preventDefault()
            if (opener.current?.isConnected) opener.current.focus()
          }}
        />
      )}
    </>
  )
}
