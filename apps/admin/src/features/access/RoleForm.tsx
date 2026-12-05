// UI-010, UI-014: the role form of both role levels (name, description, permission matrix).
import { useEffect } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm } from 'react-hook-form'
import { Link } from 'react-router'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import type { Module, Role, RoleWrite } from './api'
import { fromGrants, toGrants } from './grants'
import { writeMessage } from './messages'
import { PermissionMatrix } from './PermissionMatrix'
import { roleSchema, type RoleValues } from './schemas'

const EMPTY: RoleValues = { name: '', description: '', grants: [] }
const toValues = (role: Role): RoleValues => ({ name: role.name, description: role.description ?? '', grants: [...toGrants(role.permissions)] })

export function RoleForm({
  role,
  modules,
  grantable,
  readOnly = false,
  pending,
  problem,
  backTo,
  onSave,
}: {
  /** Left out for a new role. */
  role?: Role
  modules: Module[]
  grantable?: ReadonlySet<string>
  readOnly?: boolean
  pending: boolean
  /** The failure of the last save. */
  problem?: AppProblem
  backTo: string
  onSave: (body: RoleWrite, onError: (failure: AppProblem) => void) => void
}) {
  const form = useForm<RoleValues>({
    resolver: zodResolver(roleSchema),
    mode: 'onTouched',
    defaultValues: EMPTY,
    // A reload (after a 409) updates untouched fields and keeps what the user typed.
    values: role && toValues(role),
    resetOptions: { keepDirtyValues: true },
  })
  const { errors } = form.formState
  const pairs = problem?.code === 'permission-not-grantable' ? (problem.refused ?? []) : []
  const refused = pairs.map(({ module, action }) => `${module}:${action}`)
  const refusedNames = pairs.map(({ module, action }) => `${modules.find((m) => m.code === module)?.name ?? module}: ${action}`)

  // The fields are disabled while the request runs, so the focus moves to a refused field when it ends.
  const refusedField = problem?.code === 'role-name-taken' || problem?.fieldErrors.name ? 'name' : undefined
  const { setFocus } = form
  useEffect(() => {
    if (refusedField && !pending) setFocus(refusedField)
  }, [refusedField, pending, setFocus])

  const onSubmit = form.handleSubmit(({ name, description, grants }) =>
    onSave({ name, description: description || null, permissions: fromGrants(grants) }, (failure) => {
      if (failure.code === 'role-name-taken') {
        form.setError('name', { type: 'server', message: 'A role with this name already exists.' })
      } else applyFieldErrors(form, failure)
    }),
  )

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
      {problem && problem.code !== 'role-name-taken' && (
        <FormError>
          {refused.length > 0 ? `You can't grant these permissions: ${refusedNames.join(', ')}.` : writeMessage(problem)}
          {problem.status === 400 && problem.fieldErrors.permissions && ` ${problem.fieldErrors.permissions.join(' ')}`}
        </FormError>
      )}
      <div className="grid gap-4 lg:grid-cols-2">
        <FormField label="Name" required={!readOnly} error={errors.name?.message}>
          {(control) => <Input {...control} {...form.register('name')} readOnly={readOnly} disabled={pending} />}
        </FormField>
        <FormField label="Description" error={errors.description?.message}>
          {(control) => <Input {...control} {...form.register('description')} readOnly={readOnly} disabled={pending} />}
        </FormField>
      </div>
      <Controller
        control={form.control}
        name="grants"
        render={({ field }) => (
          <PermissionMatrix modules={modules} value={field.value} onChange={field.onChange} grantable={grantable} refused={refused} readOnly={readOnly || pending} />
        )}
      />
      <div className="flex flex-wrap gap-2">
        {!readOnly && (
          <Button type="submit" size="lg" disabled={pending}>
            {pending ? 'Saving…' : 'Save role'}
          </Button>
        )}
        <Button asChild variant="outline" size="lg">
          <Link to={backTo}>{readOnly ? 'Back to the list' : 'Cancel'}</Link>
        </Button>
      </div>
    </form>
  )
}
