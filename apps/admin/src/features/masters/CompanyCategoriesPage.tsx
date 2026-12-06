// UI-036: the company's categories beside the global ones, as a two-level tree. Global rows are read-only.
import { useRef, useState } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { ExportButton, ImportButton } from '@/features/imports/FileActions'
import { cn } from '@/lib/utils'
import { ConfirmButton } from '@/shared/confirm-button'
import { FilterSelect } from '@/shared/filter-select'
import { PageHeader } from '@/shared/page-header'
import { PINNED_CELL } from '@/shared/pinned-cell'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/shared/ui/table'
import { useCategoriesQuery, useDeleteCategoryMutation, useReferenceProfilesQuery, type Category, type CategoryScope } from './api'
import { CompanyCategoryDialog } from './CompanyCategoryDialog'

const EMPTY: Record<CategoryScope, string> = {
  all: 'No categories yet.',
  own: 'No categories of your own yet.',
  global: 'No global categories.',
}

/** In the server's name order, each parent followed by its sub-categories. A row whose parent is filtered out stands alone. */
function asTree(shown: Category[]) {
  const ids = new Set(shown.map((category) => category.id))
  return shown
    .filter((category) => !category.parentId || !ids.has(category.parentId))
    .flatMap((top) => [top, ...shown.filter((category) => category.parentId === top.id)])
}

export default function CompanyCategoriesPage() {
  const [scope, setScope] = useState<CategoryScope>('all')
  const list = useCategoriesQuery(scope)
  /** Both kinds, for the parent choices of the form. */
  const every = useCategoriesQuery('all')
  const profiles = useReferenceProfilesQuery()
  const remove = useDeleteCategoryMutation()
  const canCreate = usePermission('categories', 'create')
  const canEdit = usePermission('categories', 'edit')
  const canDelete = usePermission('categories', 'delete')
  /** The open form: a new category (`null`) or the edited one. */
  const [editing, setEditing] = useState<Category | null>()
  const opener = useRef<HTMLButtonElement>(null)
  const open = (category: Category | null, button: HTMLButtonElement) => {
    opener.current = button
    setEditing(category)
  }
  const profileName = (code: string) => profiles.data?.items.find((profile) => profile.code === code)?.name ?? code

  function refusal() {
    const failure = problemOf(remove.error)
    const name = every.data?.find((category) => category.id === remove.variables)?.name ?? 'The category'
    const why = failure.code === 'category-in-use' ? 'It is in use: delete its sub-categories first.' : writeMessage(failure)
    return `${name} was not deleted. ${why}`
  }

  function content() {
    if (list.isPending) return <LoadingRows label="Loading categories" />
    if (!list.data) {
      return <ErrorWithRetry message={`The categories could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.length === 0) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center text-muted-foreground">
          <p>{EMPTY[scope]}</p>
          {canCreate && scope !== 'global' && (
            <Button type="button" disabled={!every.data} onClick={(event) => open(null, event.currentTarget)}>
              Add a category
            </Button>
          )}
        </div>
      )
    }
    const shown = list.data
    return (
      <Table aria-label="Categories">
        <TableHeader>
          <TableRow>
            <TableHead className="sticky left-0 z-10 bg-muted">Name</TableHead>
            <TableHead>Compliance profile</TableHead>
            {(canEdit || canDelete) && <TableHead>Actions</TableHead>}
          </TableRow>
        </TableHeader>
        <TableBody>
          {asTree(shown).map((category) => {
            const nested = shown.some((other) => other.id === category.parentId)
            return (
              <TableRow key={category.id}>
                <TableCell className="sticky left-0 bg-background font-medium">
                  <div className={cn(PINNED_CELL, nested && 'pl-6 font-normal')}>
                    <span className="mr-2">{category.name}</span>
                    {category.isGlobal && <Badge variant="outline">Global</Badge>}
                    {category.parentName &&
                      (nested ? (
                        <span className="sr-only">, sub-category of {category.parentName}</span>
                      ) : (
                        <span className="block text-sm font-normal text-muted-foreground">Under {category.parentName}</span>
                      ))}
                  </div>
                </TableCell>
                <TableCell>{profileName(category.profileCode)}</TableCell>
                {(canEdit || canDelete) && (
                  <TableCell>
                    {!category.isGlobal && (
                      <span className="flex gap-2">
                        {canEdit && (
                          // The form offers parents, so it waits for the whole list.
                          <Button type="button" variant="outline" aria-label={`Edit ${category.name}`} disabled={!every.data} onClick={(event) => open(category, event.currentTarget)}>
                            Edit
                          </Button>
                        )}
                        {canDelete && (
                          <ConfirmButton
                            destructive
                            label="Delete"
                            accessibleLabel={`Delete ${category.name}`}
                            title={`Delete ${category.name}?`}
                            description="The category is removed. This cannot be undone."
                            confirmLabel="Delete category"
                            disabled={remove.isPending}
                            onConfirm={() => remove.mutate(category.id, { onSuccess: () => toast.success(`${category.name} was deleted.`) })}
                          />
                        )}
                      </span>
                    )}
                  </TableCell>
                )}
              </TableRow>
            )
          })}
        </TableBody>
      </Table>
    )
  }

  return (
    <>
      <PageHeader title="Categories" crumbs={[{ label: 'Home', to: '/' }, { label: 'Categories' }]}>
        <div className="flex flex-wrap items-start gap-2">
          <ImportButton entity="categories" />
          <ExportButton entity="categories" />
          {canCreate && (
            <Button type="button" disabled={!every.data} onClick={(event) => open(null, event.currentTarget)}>
              New category
            </Button>
          )}
        </div>
      </PageHeader>
      <div className="space-y-4">
        <FilterSelect
          label="Show"
          value={scope}
          onChange={(value) => setScope(value as CategoryScope)}
          options={[
            ['all', 'All'],
            ['own', 'Own'],
            ['global', 'Global'],
          ]}
        />
        {remove.isError && <FormError>{refusal()}</FormError>}
        {scope !== 'all' && every.isError && !every.data && (
          <ErrorWithRetry message={`The parent choices could not be loaded. ${writeMessage(problemOf(every.error))}`} onRetry={() => void every.refetch()} />
        )}
        {content()}
      </div>
      {every.data && editing !== undefined && (
        <CompanyCategoryDialog
          category={editing ?? undefined}
          categories={every.data}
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
