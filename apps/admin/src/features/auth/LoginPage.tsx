// UI-004: login with email or mobile number and password.
import { useEffect } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { Navigate, useLocation, useSearchParams } from 'react-router'
import { applyFieldErrors } from '@/api/problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { PasswordInput } from '@/shared/ui/password-input'
import { Spinner } from '@/shared/ui/spinner'
import { TextLink } from '@/shared/ui/text-link'
import { useLoginMutation, useSession } from './api'
import { loginMessage, problemOf } from './messages'
import { loginSchema, type LoginValues } from './schemas'

const NOTICES: Record<string, string> = {
  expired: 'You were signed out after inactivity.',
  'password-set': 'Password set. Please sign in.',
}

/** The page the user asked for before being sent here (set by `ProtectedRoute`); only in-app paths. */
function returnPath(state: unknown): string {
  const from = typeof state === 'object' && state !== null && 'from' in state ? state.from : undefined
  return typeof from === 'string' && from.startsWith('/') && !from.startsWith('//') ? from : '/'
}

export default function LoginPage() {
  const { status } = useSession()
  const location = useLocation()
  const [params] = useSearchParams()
  const login = useLoginMutation()
  const form = useForm<LoginValues>({ resolver: zodResolver(loginSchema), mode: 'onTouched', defaultValues: { identifier: '', password: '' } })
  const { errors } = form.formState
  const pending = login.isPending
  const notice = NOTICES[params.get('reason') ?? '']

  // The fields are disabled while the request runs, which drops the focus: put it back for the next try.
  const { setFocus } = form
  useEffect(() => {
    if (login.isError) setFocus('identifier')
  }, [login.isError, setFocus])

  if (status === 'loading') return <Spinner label="Checking your session" />
  if (status === 'authenticated') return <Navigate replace to={returnPath(location.state)} />

  const onSubmit = form.handleSubmit((values) =>
    login.mutate(values, { onError: (error) => applyFieldErrors(form, problemOf(error)) }),
  )

  return (
    <form noValidate onSubmit={onSubmit} aria-busy={pending} className="grid gap-4">
      <h1 className="text-2xl font-semibold">Sign in</h1>
      {notice && !login.isError && <FormNotice>{notice}</FormNotice>}
      {login.isError && <FormError>{loginMessage(problemOf(login.error))}</FormError>}
      <FormField label="Email or mobile number" required error={errors.identifier?.message}>
        {(control) => <Input {...control} {...form.register('identifier')} autoComplete="username" disabled={pending} />}
      </FormField>
      <FormField label="Password" required error={errors.password?.message}>
        {(control) => <PasswordInput {...control} {...form.register('password')} autoComplete="current-password" disabled={pending} />}
      </FormField>
      <Button type="submit" size="lg" disabled={pending}>
        {pending ? 'Signing in…' : 'Sign in'}
      </Button>
      <TextLink to="/forgot-password" className="justify-self-start">
        Forgot your password?
      </TextLink>
    </form>
  )
}
