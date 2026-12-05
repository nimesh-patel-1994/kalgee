// UI-006: change the own password (the server signs out every other device).
import { useEffect } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { applyFieldErrors } from '@/api/problem'
import { PageHeader } from '@/shared/page-header'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { PasswordInput } from '@/shared/ui/password-input'
import { useChangePasswordMutation } from './api'
import { fallbackMessage, problemOf } from './messages'
import { changePasswordSchema, type ChangePasswordValues } from './schemas'

const EMPTY: ChangePasswordValues = { currentPassword: '', newPassword: '', confirmPassword: '' }

export default function ChangePasswordPage() {
  const change = useChangePasswordMutation()
  const form = useForm<ChangePasswordValues>({ resolver: zodResolver(changePasswordSchema), mode: 'onTouched', defaultValues: EMPTY })
  const { errors } = form.formState
  const pending = change.isPending
  const problem = change.isError ? problemOf(change.error) : undefined
  const wrongCurrent = problem?.code === 'invalid-current-password'

  // The fields are disabled while the request runs, which drops the focus: put it back when the request ends.
  const { setFocus } = form
  useEffect(() => {
    if (change.isError || change.isSuccess) setFocus('currentPassword')
  }, [change.isError, change.isSuccess, setFocus])

  const onSubmit = form.handleSubmit(({ currentPassword, newPassword }) =>
    change.mutate(
      { currentPassword, newPassword },
      {
        onSuccess: () => {
          form.reset(EMPTY)
          toast.success('Password changed. Other devices were signed out.')
        },
        onError: (error) => {
          const failure = problemOf(error)
          if (failure.code === 'invalid-current-password') {
            form.setError('currentPassword', { type: 'server', message: 'The current password is wrong.' })
          } else applyFieldErrors(form, failure)
        },
      },
    ),
  )

  return (
    <>
      <PageHeader title="Change password" crumbs={[{ label: 'Home', to: '/' }, { label: 'Change password' }]} />
      <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid max-w-md gap-4">
        {problem && !wrongCurrent && <FormError>{fallbackMessage(problem)}</FormError>}
        <FormField label="Current password" required error={errors.currentPassword?.message}>
          {(control) => <PasswordInput {...control} {...form.register('currentPassword')} autoComplete="current-password" disabled={pending} />}
        </FormField>
        <FormField label="New password" required hint="8 to 128 characters." error={errors.newPassword?.message}>
          {(control) => <PasswordInput {...control} {...form.register('newPassword')} autoComplete="new-password" disabled={pending} />}
        </FormField>
        <FormField label="Confirm new password" required error={errors.confirmPassword?.message}>
          {(control) => <PasswordInput {...control} {...form.register('confirmPassword')} autoComplete="new-password" disabled={pending} />}
        </FormField>
        <Button type="submit" size="lg" disabled={pending} className="justify-self-start">
          {pending ? 'Saving…' : 'Change password'}
        </Button>
      </form>
    </>
  )
}
