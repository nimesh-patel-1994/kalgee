// UI-038: the company's units of measure, their conversions and a conversion check.
import { useRef, useState } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { ExportButton, ImportButton } from '@/features/imports/FileActions'
import { ConfirmButton } from '@/shared/confirm-button'
import { DataTable, type Columns } from '@/shared/data-table'
import { formatQuantity } from '@/shared/lib/format'
import { PageHeader } from '@/shared/page-header'
import { FIRST_PAGE, toPageParams } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { useDeleteUnitMutation, useEveryUnitQuery, useUnitsQuery, type Unit } from './api'
import { ConvertPanel } from './ConvertPanel'
import { UnitDialog } from './UnitDialog'

export default function UnitsPage() {
  const [pagination, setPagination] = useState(FIRST_PAGE)
  const list = useUnitsQuery(toPageParams(pagination))
  const every = useEveryUnitQuery()
  const remove = useDeleteUnitMutation()
  const canCreate = usePermission('units', 'create')
  const canEdit = usePermission('units', 'edit')
  const canDelete = usePermission('units', 'delete')
  /** The open form: a new unit (`null`) or the edited one. */
  const [editing, setEditing] = useState<Unit | null>()
  const opener = useRef<HTMLButtonElement>(null)
  const open = (unit: Unit | null, button: HTMLButtonElement) => {
    opener.current = button
    setEditing(unit)
  }
  // The last unit of a later page was deleted.
  if (list.data && list.data.items.length === 0 && pagination.pageIndex > 0 && !list.isPlaceholderData) {
    setPagination({ ...pagination, pageIndex: pagination.pageIndex - 1 })
  }

  const columns: Columns<Unit> = [
    { id: 'code', header: 'Code', cell: ({ row }) => row.original.code },
    { id: 'name', header: 'Name', cell: ({ row }) => row.original.name },
    { id: 'decimals', header: 'Decimals', cell: ({ row }) => row.original.decimals },
    {
      id: 'conversion',
      header: 'Conversion',
      cell: ({ row: { original: unit } }) =>
        unit.conversion ? `1 ${unit.code} = ${formatQuantity(unit.conversion.factor)} ${unit.conversion.toUnitCode}` : 'None',
    },
    ...(canEdit || canDelete
      ? ([
          {
            id: 'actions',
            header: 'Actions',
            cell: ({ row: { original: unit } }) => (
              <span className="flex gap-2">
                {canEdit && (
                  // The form offers base units, so it waits for the whole list.
                  <Button type="button" variant="outline" aria-label={`Edit ${unit.code}`} disabled={!every.data} onClick={(event) => open(unit, event.currentTarget)}>
                    Edit
                  </Button>
                )}
                {canDelete && (
                  <ConfirmButton
                    destructive
                    label="Delete"
                    accessibleLabel={`Delete ${unit.code}`}
                    title={`Delete ${unit.name}?`}
                    description="The unit is removed. This cannot be undone."
                    confirmLabel="Delete unit"
                    disabled={remove.isPending}
                    onConfirm={() => remove.mutate(unit.id, { onSuccess: () => toast.success(`${unit.name} was deleted.`) })}
                  />
                )}
              </span>
            ),
          },
        ] satisfies Columns<Unit>)
      : []),
  ]

  function refusal() {
    const failure = problemOf(remove.error)
    const name = list.data?.items.find((unit) => unit.id === remove.variables)?.name ?? 'The unit'
    const why = failure.code === 'unit-in-use' ? 'It is in use: remove the conversions that use it first.' : writeMessage(failure)
    return `${name} was not deleted. ${why}`
  }

  function content() {
    if (list.isPending) return <LoadingRows label="Loading units" />
    if (!list.data) {
      return <ErrorWithRetry message={`The units could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.totalCount === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center text-muted-foreground">
          <p>No units yet.</p>
          {canCreate && (
            <Button type="button" disabled={!every.data} onClick={(event) => open(null, event.currentTarget)}>
              Add the first unit
            </Button>
          )}
        </div>
      )
    }
    return (
      <DataTable label="Units" columns={columns} rows={list.data.items} totalCount={list.data.totalCount} pagination={pagination} onPaginationChange={setPagination} />
    )
  }

  return (
    <>
      <PageHeader title="Units" crumbs={[{ label: 'Home', to: '/' }, { label: 'Units' }]}>
        <div className="flex flex-wrap items-start gap-2">
          <ImportButton entity="units" />
          <ExportButton entity="units" />
          {canCreate && (
            <Button type="button" disabled={!every.data} onClick={(event) => open(null, event.currentTarget)}>
              New unit
            </Button>
          )}
        </div>
      </PageHeader>
      <div className="space-y-6">
        {remove.isError && <FormError>{refusal()}</FormError>}
        {every.isError && !every.data && (
          <ErrorWithRetry message={`The unit choices could not be loaded. ${writeMessage(problemOf(every.error))}`} onRetry={() => void every.refetch()} />
        )}
        {content()}
        {every.data && every.data.length > 0 && <ConvertPanel units={every.data} />}
      </div>
      {every.data && editing !== undefined && (
        <UnitDialog
          unit={editing ?? undefined}
          units={every.data}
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
