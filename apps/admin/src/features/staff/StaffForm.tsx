// UI-011: the staff form. An edit sends only what differs from the stored record.
import { useEffect } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useIsMutating } from '@tanstack/react-query'
import { Controller, useForm } from 'react-hook-form'
import { Link } from 'react-router'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { fileKeys } from '@/features/files/api'
import { PhotoField } from '@/features/files/PhotoField'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import type { Staff } from './api'
import { RolePicker } from './RolePicker'
import { staffSchema, type StaffValues } from './schemas'

const EMPTY: StaffValues = { fullName: '', email: '', mobile: '', roleIds: [], photoFileId: null }

const toValues = (staff: Staff): StaffValues => ({
  fullName: staff.fullName,
  email: staff.email,
  mobile: staff.mobile ?? '',
  roleIds: staff.roles.flatMap((role) => (role.id ? [role.id] : [])),
  photoFileId: staff.photoFileId ?? null,
})

/** Field and text of the API's "already used" conflicts. */
const TAKEN: Record<string, ['email' | 'mobile', string]> = {
  'email-taken': ['email', 'This email address is already used by another user.'],
  'mobile-taken': ['mobile', 'This mobile number is already used by another user.'],
}

const comparable = (value: StaffValues[keyof StaffValues]) => (Array.isArray(value) ? [...value].sort().join() : value)

export function StaffForm({
  staff,
  readOnly = false,
  pending,
  problem,
  onSave,
}: {
  /** Left out for a new staff member. */
  staff?: Staff
  readOnly?: boolean
  pending: boolean
  problem?: AppProblem
  /** `changed` holds the field names that differ from the stored record (all of them for a new one). */
  onSave: (values: StaffValues, changed: Set<keyof StaffValues>, onError: (failure: AppProblem) => void) => void
}) {
  const uploading = useIsMutating({ mutationKey: fileKeys.upload }) > 0
  const form = useForm<StaffValues>({
    resolver: zodResolver(staffSchema),
    mode: 'onTouched',
    defaultValues: EMPTY,
    // A reload (after a 409) updates untouched fields and keeps what the user typed.
    values: staff && toValues(staff),
    resetOptions: { keepDirtyValues: true },
  })
  const { errors } = form.formState
  const disabled = pending || readOnly

  // The fields are disabled while the request runs, so the focus moves to the first refused field when it ends.
  const refusedField = problem && (TAKEN[problem.code]?.[0] ?? (Object.keys(problem.fieldErrors)[0] as keyof StaffValues | undefined))
  const { setFocus } = form
  useEffect(() => {
    if (refusedField && !pending) setFocus(refusedField)
  }, [refusedField, pending, setFocus])

  const onSubmit = form.handleSubmit((values) => {
    const stored = staff && toValues(staff)
    const keys = Object.keys(values) as (keyof StaffValues)[]
    const changed = new Set(keys.filter((key) => !stored || comparable(values[key]) !== comparable(stored[key])))
    onSave(values, changed, (failure) => {
      const taken = TAKEN[failure.code]
      if (taken) form.setError(taken[0], { type: 'server', message: taken[1] })
      else if (failure.code === 'permission-not-grantable') {
        form.setError('roleIds', { type: 'server', message: 'A chosen role has permissions you cannot grant.' })
      } else applyFieldErrors(form, failure)
    })
  })

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid max-w-3xl gap-4">
      {problem && !TAKEN[problem.code] && <FormError>{writeMessage(problem)}</FormError>}
      <Controller
        control={form.control}
        name="photoFileId"
        render={({ field }) => <PhotoField value={field.value} onChange={field.onChange} disabled={disabled} error={errors.photoFileId?.message} />}
      />
      <div className="grid gap-4 lg:grid-cols-2">
        <FormField label="Full name" required={!readOnly} error={errors.fullName?.message}>
          {(control) => <Input {...control} {...form.register('fullName')} disabled={disabled} />}
        </FormField>
        <FormField label="Email" required={!readOnly} error={errors.email?.message}>
          {(control) => <Input {...control} {...form.register('email')} type="email" disabled={disabled} />}
        </FormField>
        <FormField label="Mobile number" hint="Optional. 10 digits, with or without +91." error={errors.mobile?.message}>
          {(control) => <Input {...control} {...form.register('mobile')} type="tel" disabled={disabled} />}
        </FormField>
      </div>
      <Controller
        control={form.control}
        name="roleIds"
        render={({ field, fieldState }) => (
          <RolePicker
            value={field.value}
            onChange={field.onChange}
            focusRef={field.ref}
            onBlur={field.onBlur}
            required={!readOnly}
            assigned={staff?.roles.flatMap((role) => (role.name ? [role.name] : [])) ?? []}
            disabled={disabled}
            error={fieldState.error?.message}
          />
        )}
      />
      <div className="flex flex-wrap gap-2">
        {!readOnly && (
          <Button type="submit" size="lg" disabled={pending || uploading}>
            {pending ? 'Saving…' : staff ? 'Save changes' : 'Add staff member'}
          </Button>
        )}
        <Button asChild variant="outline" size="lg">
          <Link to="/staff">{readOnly ? 'Back to the list' : 'Cancel'}</Link>
        </Button>
      </div>
    </form>
  )
}
