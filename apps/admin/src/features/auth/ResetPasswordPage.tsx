// UI-005: set a new password from a reset or invite link (`/reset-password?token=`).
import { useEffect, useState } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { Navigate, useLocation, useNavigate } from 'react-router'
import { applyFieldErrors } from '@/api/problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { PasswordInput } from '@/shared/ui/password-input'
import { TextLink } from '@/shared/ui/text-link'
import { useResetPasswordMutation } from './api'
import { fallbackMessage, problemOf } from './messages'
import { resetPasswordSchema, type ResetPasswordValues } from './schemas'

function InvalidLink() {
  return (
    <FormError>
      This link is invalid or has expired.{' '}
      <TextLink to="/forgot-password" className="text-inherit hover:text-inherit">
        Request a new link
      </TextLink>
    </FormError>
  )
}

export default function ResetPasswordPage() {
  const location = useLocation()
  const navigate = useNavigate()
  // SEC-UI-001: the token is kept in memory and removed from the address bar (and the history entry) after load.
  const [token] = useState(() => new URLSearchParams(location.search).get('token') ?? '')
  useEffect(() => {
    if (location.search) void navigate({ pathname: location.pathname, search: '' }, { replace: true })
  }, [location.pathname, location.search, navigate])

  const reset = useResetPasswordMutation()
  const form = useForm<ResetPasswordValues>({ resolver: zodResolver(resetPasswordSchema), mode: 'onTouched', defaultValues: { newPassword: '', confirmPassword: '' } })
  const { errors } = form.formState
  const pending = reset.isPending
  const problem = reset.isError ? problemOf(reset.error) : undefined
  const invalidLink = !token || problem?.code === 'invalid-reset-token'

  const { setFocus } = form
  useEffect(() => {
    if (reset.isError) setFocus('newPassword')
  }, [reset.isError, setFocus])

  if (reset.isSuccess) return <Navigate replace to="/login?reason=password-set" />

  const onSubmit = form.handleSubmit(({ newPassword }) =>
    reset.mutate({ token, newPassword }, { onError: (error) => applyFieldErrors(form, problemOf(error)) }),
  )

  return (
    <div className="grid gap-4">
      <h1 className="text-2xl font-semibold">Set your password</h1>
      {invalidLink ? (
        <InvalidLink />
      ) : (
        <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
          {problem && <FormError>{fallbackMessage(problem)}</FormError>}
          <FormField label="New password" required hint="8 to 128 characters." error={errors.newPassword?.message}>
            {(control) => <PasswordInput {...control} {...form.register('newPassword')} autoComplete="new-password" disabled={pending} />}
          </FormField>
          <FormField label="Confirm new password" required error={errors.confirmPassword?.message}>
            {(control) => <PasswordInput {...control} {...form.register('confirmPassword')} autoComplete="new-password" disabled={pending} />}
          </FormField>
          <Button type="submit" size="lg" disabled={pending}>
            {pending ? 'Saving…' : 'Set password'}
          </Button>
        </form>
      )}
      <TextLink to="/login" className="justify-self-start">
        Back to sign in
      </TextLink>
    </div>
  )
}
