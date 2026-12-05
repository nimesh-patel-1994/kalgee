// UI-017: the single Company Admin. A create form only while there is none; no second-Admin action exists.
import { useEffect, useState } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { problemOf } from '@/features/auth/messages'
import { useAdminRolesQuery } from '@/features/platform-roles/api'
import { StatusBadge } from '@/features/staff/StaffStatus'
import { ConfirmButton } from '@/shared/confirm-button'
import { formatDateTime } from '@/shared/lib/format'
import { MAX_PAGE_SIZE } from '@/shared/paging'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import {
  useCompanyAdminQuery,
  useCreateCompanyAdminMutation,
  useResetAdminCredentialsMutation,
  useUpdateCompanyAdminMutation,
  type CompanyAdmin,
} from './api'
import { Details } from './Details'
import { companyAdminSchema, type CompanyAdminValues } from './schemas'

const EMPTY: CompanyAdminValues = { fullName: '', email: '', mobile: '', adminRoleId: '' }

const toValues = (admin: CompanyAdmin): CompanyAdminValues => ({
  fullName: admin.fullName,
  email: admin.email,
  mobile: admin.mobile ?? '',
  adminRoleId: admin.adminRoleId,
})

/** Field and text of the API's "already used" conflicts. */
const TAKEN: Record<string, ['email' | 'mobile', string]> = {
  'email-taken': ['email', 'This email address is already used by another user.'],
  'mobile-taken': ['mobile', 'This mobile number is already used by another user.'],
}

function AdminForm({
  admin,
  pending,
  onSave,
  onCancel,
}: {
  /** Left out for a new Admin. */
  admin?: CompanyAdmin
  pending: boolean
  onSave: (values: CompanyAdminValues, onError: (failure: AppProblem) => void) => void
  onCancel: () => void
}) {
  // shortcut(UI-017): the first 100 admin roles (one page); upgrade to a searchable picker beyond that.
  const roles = useAdminRolesQuery({ page: 1, pageSize: MAX_PAGE_SIZE })
  const form = useForm<CompanyAdminValues>({
    resolver: zodResolver(companyAdminSchema),
    mode: 'onTouched',
    defaultValues: EMPTY,
    // A reload (after a 409) updates untouched fields and keeps what the user typed.
    values: admin && toValues(admin),
    resetOptions: { keepDirtyValues: true },
  })
  const { errors } = form.formState
  const { setFocus } = form
  useEffect(() => setFocus('fullName'), [setFocus])

  const onSubmit = form.handleSubmit((values) =>
    onSave(values, (failure) => {
      const taken = TAKEN[failure.code]
      if (taken) form.setError(taken[0], { type: 'server', message: taken[1] })
      else applyFieldErrors(form, failure)
    }),
  )

  return (
    <form noValidate onSubmit={onSubmit} aria-label={admin ? 'Edit Company Admin' : 'New Company Admin'} aria-busy={pending} className="grid max-w-3xl gap-4">
      {roles.isError && <ErrorWithRetry message="The admin roles could not be loaded." onRetry={() => void roles.refetch()} />}
      <div className="grid items-start gap-4 lg:grid-cols-2">
        <FormField label="Full name" required error={errors.fullName?.message}>
          {(control) => <Input {...control} {...form.register('fullName')} disabled={pending} />}
        </FormField>
        <FormField label="Email" required error={errors.email?.message}>
          {(control) => <Input {...control} {...form.register('email')} type="email" disabled={pending} />}
        </FormField>
        <FormField label="Mobile number" hint="Optional. 10 digits, with or without +91." error={errors.mobile?.message}>
          {(control) => <Input {...control} {...form.register('mobile')} type="tel" disabled={pending} />}
        </FormField>
        <Controller
          control={form.control}
          name="adminRoleId"
          render={({ field }) => (
            <FormField label="Admin role" required error={errors.adminRoleId?.message}>
              {(control) => (
                // Keyed on the loaded options: Radix Select drops a value that has no item yet.
                <Select key={roles.data ? 'ready' : 'loading'} value={field.value} onValueChange={field.onChange} disabled={pending || !roles.data}>
                  <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                    <SelectValue placeholder={roles.isPending ? 'Loading roles…' : 'Choose a role'} />
                  </SelectTrigger>
                  <SelectContent>
                    {roles.data?.items.map((role) => (
                      <SelectItem key={role.id} value={role.id}>
                        {role.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              )}
            </FormField>
          )}
        />
      </div>
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="lg" disabled={pending}>
          {pending ? 'Saving…' : admin ? 'Save Admin' : 'Create Admin'}
        </Button>
        <Button type="button" variant="outline" size="lg" onClick={onCancel}>
          Cancel
        </Button>
      </div>
    </form>
  )
}

export function CompanyAdminTab({ companyId, readOnly }: { companyId: string; readOnly: boolean }) {
  const admin = useCompanyAdminQuery(companyId)
  const create = useCreateCompanyAdminMutation(companyId)
  const update = useUpdateCompanyAdminMutation(companyId)
  const reset = useResetAdminCredentialsMutation(companyId)
  const submitNew = useCreateSubmit(create.mutate)
  const [editing, setEditing] = useState(false)

  if (admin.isPending) return <LoadingRows label="Loading Company Admin" />
  if (admin.data === undefined) {
    return <ErrorWithRetry message={`The Company Admin could not be loaded. ${writeMessage(problemOf(admin.error))}`} onRetry={() => void admin.refetch()} />
  }
  // Held here so that a refusal stays visible when the refetch then shows another state (409 `company-admin-exists`).
  const failed = [create, update, reset].find((mutation) => mutation.isError)
  const failure = failed && problemOf(failed.error)
  const alert = failure && !TAKEN[failure.code] && <FormError className="mb-4">{writeMessage(failure)}</FormError>
  const open = (next: boolean) => {
    create.reset()
    update.reset()
    reset.reset()
    setEditing(next)
  }
  const current = admin.data

  if (editing && !readOnly) {
    return (
      <>
        {alert}
        <AdminForm
          admin={current ?? undefined}
          pending={create.isPending || update.isPending}
          onCancel={() => open(false)}
          onSave={(values, onError) => {
            const { fullName, email, mobile, adminRoleId } = values
            const saved = (message: string) => () => {
              toast.success(message)
              setEditing(false)
            }
            if (!current) {
              const body = { fullName, email, adminRoleId, ...(mobile && { mobile }) }
              submitNew(body, saved('Company Admin created. We emailed them a link to set a password.'), onError)
              return
            }
            const before = toValues(current)
            update.mutate(
              {
                version: current.version,
                ...(fullName !== before.fullName && { fullName }),
                ...(email !== before.email && { email }),
                ...(mobile !== before.mobile && { mobile: mobile || null }),
                ...(adminRoleId !== before.adminRoleId && { adminRoleId }),
              },
              { onSuccess: saved('Changes saved.'), onError: (error) => onError(problemOf(error)) },
            )
          }}
        />
      </>
    )
  }

  if (!current) {
    return (
      <>
        {alert}
        <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-8 text-center">
          <p className="text-muted-foreground">This company has no Company Admin yet.</p>
          {!readOnly && <Button onClick={() => open(true)}>Create Admin</Button>}
        </div>
      </>
    )
  }

  return (
    <>
      {alert}
      <Details
        items={[
          ['Name', current.fullName],
          ['Email', current.email],
          ['Mobile number', current.mobile],
          ['Admin role', current.adminRoleName],
          ['Status', <StatusBadge key="status" status={current.status} />],
          ['Last sign-in', current.lastLoginAt ? formatDateTime(current.lastLoginAt) : 'Never'],
        ]}
      />
      {!readOnly && (
        <div className="mt-4 flex flex-wrap gap-2">
          <Button variant="outline" onClick={() => open(true)}>
            Edit Admin
          </Button>
          <ConfirmButton
            label="Reset credentials"
            title={`Reset the credentials of ${current.fullName}?`}
            description="The current password stops working at once. They are signed out everywhere and get an email with a link to set a new password."
            confirmLabel="Reset now"
            destructive
            disabled={reset.isPending}
            onConfirm={() => reset.mutate(undefined, { onSuccess: () => toast.success('Credentials reset. We emailed a link to set a new password.') })}
          />
        </div>
      )}
    </>
  )
}
