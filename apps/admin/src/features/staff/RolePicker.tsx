// UI-011: the roles of a staff member (a staff member may hold several).
import { useId } from 'react'
import { useRestrictedRoleIds, useRoleOptionsQuery } from '@/features/access/api'
import { writeMessage } from '@/features/access/messages'
import { usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Checkbox } from '@/shared/ui/checkbox'
import { Label } from '@/shared/ui/label'
import { TextLink } from '@/shared/ui/text-link'

export function RolePicker({
  value,
  onChange,
  assigned,
  disabled,
  error,
  focusRef,
}: {
  value: string[]
  onChange: (next: string[]) => void
  /** The stored role names, shown when the list cannot be read. */
  assigned: string[]
  disabled?: boolean
  error?: string
  /** Receives the first checkbox, so a failed submit can focus the field. */
  focusRef: (element: HTMLButtonElement | null) => void
}) {
  const id = useId()
  const canView = usePermission('roles', 'view')
  const canCreate = usePermission('roles', 'create')
  const roles = useRoleOptionsQuery(canView)
  const restricted = useRestrictedRoleIds()

  function content() {
    if (!canView) {
      return (
        <p className="text-sm text-muted-foreground">
          {assigned.length > 0 && `${assigned.join(', ')}. `}You need permission to view roles to choose them.
        </p>
      )
    }
    if (roles.isPending) return <LoadingRows label="Loading roles" />
    if (!roles.data) {
      return <ErrorWithRetry message={`The roles could not be loaded. ${writeMessage(problemOf(roles.error))}`} onRetry={() => void roles.refetch()} />
    }
    if (roles.data.items.length === 0) {
      return (
        <p className="text-sm text-muted-foreground">
          No roles yet. {canCreate ? <TextLink to="/roles/new">Create a role first.</TextLink> : 'Ask your administrator to create one.'}
        </p>
      )
    }
    return roles.data.items.map((role, index) => {
      const checked = value.includes(role.id)
      const notHeld = restricted.has(role.id)
      return (
        <div key={role.id} className="flex min-h-6 items-center gap-2">
          <Checkbox
            id={`${id}-${role.id}`}
            ref={index === 0 ? focusRef : undefined}
            checked={checked}
            disabled={disabled || (notHeld && !checked)}
            aria-invalid={Boolean(error) || undefined}
            aria-describedby={error ? `${id}-error` : undefined}
            onCheckedChange={(next) => onChange(next === true ? [...value, role.id] : value.filter((v) => v !== role.id))}
          />
          <Label htmlFor={`${id}-${role.id}`}>{role.name}</Label>
          {notHeld && <span className="text-sm text-muted-foreground">(has permissions you don't have)</span>}
        </div>
      )
    })
  }

  return (
    <fieldset className="grid gap-2">
      <legend className="mb-2 text-sm font-medium">Roles</legend>
      {content()}
      {error && (
        <p id={`${id}-error`} className="text-sm text-destructive">
          {error}
        </p>
      )}
    </fieldset>
  )
}
