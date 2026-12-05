// UI-005: request a reset link. The answer is the same whether or not an account exists (no enumeration).
import { useEffect } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { applyFieldErrors } from '@/api/problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { TextLink } from '@/shared/ui/text-link'
import { useForgotPasswordMutation } from './api'
import { fallbackMessage, problemOf } from './messages'
import { forgotPasswordSchema, type ForgotPasswordValues } from './schemas'

export default function ForgotPasswordPage() {
  const forgot = useForgotPasswordMutation()
  const form = useForm<ForgotPasswordValues>({ resolver: zodResolver(forgotPasswordSchema), mode: 'onTouched', defaultValues: { identifier: '' } })
  const pending = forgot.isPending

  const { setFocus } = form
  useEffect(() => {
    if (forgot.isError) setFocus('identifier')
  }, [forgot.isError, setFocus])

  const onSubmit = form.handleSubmit((values) =>
    forgot.mutate(values, { onError: (error) => applyFieldErrors(form, problemOf(error)) }),
  )

  return (
    <div className="grid gap-4">
      <h1 className="text-2xl font-semibold">Forgot your password?</h1>
      {forgot.isSuccess ? (
        <FormNotice>If an account exists for this email or mobile, we sent a link.</FormNotice>
      ) : (
        <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
          <p className="text-sm text-muted-foreground">Enter your email or mobile number and we will email you a link to set a new password.</p>
          {forgot.isError && <FormError>{fallbackMessage(problemOf(forgot.error))}</FormError>}
          <FormField label="Email or mobile number" required error={form.formState.errors.identifier?.message}>
            {(control) => <Input {...control} {...form.register('identifier')} autoComplete="username" disabled={pending} />}
          </FormField>
          <Button type="submit" size="lg" disabled={pending}>
            {pending ? 'Sending…' : 'Send link'}
          </Button>
        </form>
      )}
      <TextLink to="/login" className="justify-self-start">
        Back to sign in
      </TextLink>
    </div>
  )
}
