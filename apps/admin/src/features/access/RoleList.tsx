// UI-010, UI-014: the role list of both role levels.
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query'
import type { PaginationState } from '@tanstack/react-table'
import { Link } from 'react-router'
import { toast } from 'sonner'
import { problemOf } from '@/features/auth/messages'
import { ConfirmButton } from '@/shared/confirm-button'
import { DataTable, type Columns } from '@/shared/data-table'
import { PageHeader } from '@/shared/page-header'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { FormError } from '@/shared/ui/form'
import { TextLink } from '@/shared/ui/text-link'
import type { RoleSummary } from './api'
import { writeMessage } from './messages'

export function RoleList({
  title,
  basePath,
  list,
  pagination,
  onPaginationChange,
  remove,
  can,
  inUseMessage,
}: {
  title: string
  basePath: string
  list: UseQueryResult<{ items: RoleSummary[]; totalCount?: number }>
  pagination: PaginationState
  onPaginationChange: (next: PaginationState) => void
  remove: UseMutationResult<unknown, Error, string>
  can: { create: boolean; edit: boolean; delete: boolean }
  inUseMessage: (role: RoleSummary) => string
}) {
  const addButton = can.create && (
    <Button asChild>
      <Link to={`${basePath}/new`}>Add role</Link>
    </Button>
  )
  const removed = list.data?.items.find((role) => role.id === remove.variables)
  const failure = remove.isError ? problemOf(remove.error) : undefined
  const total = list.data?.totalCount ?? 0

  const columns: Columns<RoleSummary> = [
    {
      id: 'name',
      header: 'Name',
      cell: ({ row: { original: role } }) => (
        <span className="flex items-center gap-2">
          <TextLink to={`${basePath}/${role.id}`}>{role.name}</TextLink>
          {role.isSystem && <Badge variant="secondary">System role</Badge>}
        </span>
      ),
    },
    { id: 'description', header: 'Description', cell: ({ row }) => row.original.description },
    { id: 'userCount', header: 'Users', cell: ({ row }) => row.original.userCount },
    {
      id: 'actions',
      header: () => <span className="sr-only">Actions</span>,
      cell: ({ row: { original: role } }) =>
        !role.isSystem && (
          <span className="flex justify-end gap-2">
            {can.edit && (
              <Button asChild variant="outline">
                <Link to={`${basePath}/${role.id}`} aria-label={`Edit ${role.name}`}>
                  Edit
                </Link>
              </Button>
            )}
            {can.delete && (
              <ConfirmButton
                label="Delete"
                accessibleLabel={`Delete ${role.name}`}
                title={`Delete the role "${role.name}"?`}
                description="This cannot be undone."
                confirmLabel="Delete role"
                destructive
                disabled={remove.isPending}
                onConfirm={() => remove.mutate(role.id, { onSuccess: () => toast.success('Role deleted.') })}
              />
            )}
          </span>
        ),
    },
  ]

  return (
    <>
      <PageHeader title={title} crumbs={[{ label: 'Home', to: '/' }, { label: title }]}>
        {total > 0 && addButton}
      </PageHeader>
      {failure && (
        <FormError className="mb-4">{failure.code === 'role-in-use' && removed ? inUseMessage(removed) : writeMessage(failure)}</FormError>
      )}
      {list.isPending && <LoadingRows label="Loading roles" />}
      {list.isError && <ErrorWithRetry message={`The roles could not be loaded. ${writeMessage(problemOf(list.error))}`} onRetry={() => void list.refetch()} />}
      {list.data &&
        (total === 0 ? (
          <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
            <p className="text-muted-foreground">No roles yet.{can.create && ' Create the first role.'}</p>
            {addButton}
          </div>
        ) : (
          <DataTable label={title} columns={columns} rows={list.data.items} totalCount={total} pagination={pagination} onPaginationChange={onPaginationChange} />
        ))}
    </>
  )
}
