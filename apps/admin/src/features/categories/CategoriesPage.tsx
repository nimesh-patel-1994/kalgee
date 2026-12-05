// UI-028: the two-level list of global categories.
import { useRef, useState } from 'react'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { cn } from '@/lib/utils'
import { ConfirmButton } from '@/shared/confirm-button'
import { PageHeader } from '@/shared/page-header'
import { PINNED_CELL } from '@/shared/pinned-cell'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/shared/ui/table'
import { useCategoriesQuery, useDeleteCategoryMutation, useProfilesQuery, type Category } from './api'
import { CategoryDialog } from './CategoryDialog'

/** Top-level categories in the server's name order, each followed by its sub-categories. */
const asTree = (all: Category[]) => all.filter((c) => !c.parentId).flatMap((top) => [top, ...all.filter((c) => c.parentId === top.id)])

export default function CategoriesPage() {
  const list = useCategoriesQuery()
  const profiles = useProfilesQuery()
  const remove = useDeleteCategoryMutation()
  /** The open form: a new category (`null`) or the id of the edited one. */
  const [editing, setEditing] = useState<string | null>()
  const opener = useRef<HTMLButtonElement>(null)
  const edited = list.data?.find((item) => item.id === editing)
  const open = (id: string | null, button: HTMLButtonElement) => {
    opener.current = button
    setEditing(id)
  }
  const profileName = (code: string) => profiles.data?.items.find((p) => p.code === code)?.name ?? code

  function content() {
    if (list.isPending) return <LoadingRows label="Loading categories" />
    if (!list.data) {
      return <ErrorWithRetry message={`The categories could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />
    }
    if (list.data.length === 0) return <p className="rounded-lg border border-dashed p-8 text-center text-muted-foreground">No categories yet.</p>
    const all = list.data
    return (
      <Table aria-label="Category list">
        <TableHeader>
          <TableRow>
            <TableHead className="sticky left-0 z-10 bg-background">Name</TableHead>
            <TableHead>Compliance profile</TableHead>
            <TableHead>Actions</TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>
          {asTree(all).map((category) => {
            const parent = all.find((c) => c.id === category.parentId)
            return (
              <TableRow key={category.id}>
                <TableCell className="sticky left-0 bg-background font-medium">
                  <div className={cn(PINNED_CELL, parent && 'pl-6 font-normal')}>
                    {category.name}
                    {parent && <span className="sr-only">, sub-category of {parent.name}</span>}
                  </div>
                </TableCell>
                <TableCell>{profileName(category.profileCode)}</TableCell>
                <TableCell>
                  <span className="flex gap-2">
                    <Button type="button" variant="outline" aria-label={`Edit ${category.name}`} onClick={(event) => open(category.id, event.currentTarget)}>
                      Edit
                    </Button>
                    <ConfirmButton
                      destructive
                      label="Delete"
                      accessibleLabel={`Delete ${category.name}`}
                      title={`Delete ${category.name}?`}
                      description="The category is removed for every company. This cannot be undone."
                      confirmLabel="Delete category"
                      disabled={remove.isPending}
                      onConfirm={() => remove.mutate(category.id, { onSuccess: () => toast.success(`${category.name} was deleted.`) })}
                    />
                  </span>
                </TableCell>
              </TableRow>
            )
          })}
        </TableBody>
      </Table>
    )
  }

  return (
    <>
      <PageHeader title="Global categories" crumbs={[{ label: 'Home', to: '/' }, { label: 'Global categories' }]}>
        <Button type="button" disabled={!list.data} onClick={(event) => open(null, event.currentTarget)}>
          New category
        </Button>
      </PageHeader>
      <div className="space-y-4">
        {remove.isError && (
          <FormError>
            {list.data?.find((c) => c.id === remove.variables)?.name ?? 'The category'} was not deleted. {writeMessage(problemOf(remove.error))}
          </FormError>
        )}
        {content()}
      </div>
      {list.data && (editing === null || edited) && (
        <CategoryDialog
          category={edited}
          categories={list.data}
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
