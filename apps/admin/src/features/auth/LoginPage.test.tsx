import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem, tokenResponse } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

async function openLogin(path = '/login') {
  const app = renderApp(path, { signedIn: false })
  await screen.findByRole('heading', { name: 'Sign in' })
  return app
}

async function submit(identifier: string, password: string) {
  await userEvent.type(screen.getByLabelText('Email or mobile number'), identifier)
  await userEvent.type(screen.getByLabelText('Password'), password)
  await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
}

describe('LoginForm (UI-T-005)', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
  })

  it('UI-T-005: an empty submit shows field errors linked to the inputs and sends nothing', async () => {
    let calls = 0
    server.use(http.post('*/v1/auth/login', () => (calls++, HttpResponse.json(tokenResponse()))))
    await openLogin()
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    const identifier = screen.getByLabelText('Email or mobile number')
    expect(await screen.findByText('Enter your email or mobile number.')).toBeInTheDocument()
    expect(screen.getByText('Enter your password.')).toBeInTheDocument()
    expect(identifier).toHaveAttribute('aria-invalid', 'true')
    expect(identifier).toHaveAccessibleDescription('Enter your email or mobile number.')
    expect(identifier).toHaveFocus()
    expect(calls).toBe(0)
  })

  it('rejects an identifier that is neither an email nor a 10-digit mobile', async () => {
    await openLogin()
    await submit('98000', 'secret-password')
    expect(await screen.findByText('Enter a valid email or a 10-digit mobile number.')).toBeInTheDocument()
  })

  it('UI-T-005: mobile "9800000000" is accepted and a 200 navigates to the dashboard (AC WB-1.1.2 #1)', async () => {
    let body: unknown
    server.use(
      http.post('*/v1/auth/login', async ({ request }) => {
        body = await request.json()
        return HttpResponse.json(tokenResponse())
      }),
    )
    const { router } = await openLogin()
    await submit('9800000000', 'secret-password')

    expect(await screen.findByRole('heading', { name: 'Dashboard', level: 1 })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/')
    expect(body).toMatchObject({ identifier: '9800000000', password: 'secret-password', clientType: 'web', device: { platform: 'web' } }) // secret-scan:ignore (dummy test value or field name, not a secret)
    expect((body as { device: { name: string } }).device.name).not.toBe('')
    expect(localStorage.length + sessionStorage.length).toBe(0)
  })

  it('accepts +91 mobiles and emails', async () => {
    const identifiers: string[] = []
    server.use(
      http.post('*/v1/auth/login', async ({ request }) => {
        identifiers.push(((await request.json()) as { identifier: string }).identifier)
        return problem(401, 'invalid-credentials', 'Invalid credentials')
      }),
    )
    await openLogin()
    await submit('+919800000000', 'x')
    await screen.findByRole('alert')
    await userEvent.clear(screen.getByLabelText('Email or mobile number'))
    await userEvent.type(screen.getByLabelText('Email or mobile number'), ' asha@example.test ')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    await screen.findByRole('alert')
    expect(identifiers).toEqual(['+919800000000', 'asha@example.test'])
  })

  it('UI-T-005: a 401 shows the generic wrong-credentials text and returns the focus to the form', async () => {
    server.use(http.post('*/v1/auth/login', () => problem(401, 'invalid-credentials', 'Invalid credentials')))
    await openLogin()
    await submit('asha@example.test', 'wrong-password')
    expect(await screen.findByRole('alert')).toHaveTextContent('The email/mobile number or password is wrong.')
    expect(screen.getByLabelText('Email or mobile number')).toHaveFocus()
    expect(screen.getByRole('button', { name: 'Sign in' })).toBeEnabled()
  })

  it('UI-T-005: a 429 login-locked with Retry-After 900 says "Try again in 15 minutes" (AC WB-1.1.2 #2)', async () => {
    server.use(http.post('*/v1/auth/login', () => problem(429, 'login-locked', 'Locked', {}, { 'Retry-After': '900' })))
    await openLogin()
    await submit('asha@example.test', 'wrong-password')
    expect(await screen.findByRole('alert')).toHaveTextContent('Too many attempts. Try again in 15 minutes.')
  })

  it.each([
    ['account-inactive', 'Your account is not active. Contact your administrator.'],
    ['company-suspended', "Your company's access is suspended."],
  ])('shows the message for 403 %s', async (code, message) => {
    server.use(http.post('*/v1/auth/login', () => problem(403, code, 'Forbidden')))
    await openLogin()
    await submit('asha@example.test', 'secret-password')
    expect(await screen.findByRole('alert')).toHaveTextContent(message)
  })

  it('maps server field errors of a 400 and shows a generic text with the trace id for a 500', async () => {
    server.use(http.post('*/v1/auth/login', () => problem(400, 'validation-failed', 'Validation failed', { errors: { identifier: ['Not a valid mobile number.'] } })))
    await openLogin()
    await submit('9800000000', 'secret-password')
    expect(await screen.findByText('Not a valid mobile number.')).toBeInTheDocument()

    server.use(http.post('*/v1/auth/login', () => problem(500, 'internal-error', 'NullReferenceException at X')))
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    expect(await screen.findByText('Something went wrong. Please try again. (Reference: trace-test-1)')).toBeInTheDocument()
    expect(screen.queryByText(/NullReference/)).not.toBeInTheDocument()
  })

  it('disables the fields and the button while signing in', async () => {
    let release: () => void = () => {}
    const gate = new Promise<void>((resolve) => (release = resolve))
    server.use(
      http.post('*/v1/auth/login', async () => {
        await gate
        return HttpResponse.json(tokenResponse())
      }),
    )
    await openLogin()
    await submit('asha@example.test', 'secret-password')
    expect(await screen.findByRole('button', { name: 'Signing in…' })).toBeDisabled()
    expect(screen.getByLabelText('Email or mobile number')).toBeDisabled()
    expect(screen.getByLabelText('Password')).toBeDisabled()
    release()
    expect(await screen.findByRole('heading', { name: 'Dashboard', level: 1 })).toBeInTheDocument()
  })

  it('toggles the password visibility', async () => {
    await openLogin()
    const password = screen.getByLabelText('Password') // secret-scan:ignore (dummy test value or field name, not a secret)
    expect(password).toHaveAttribute('type', 'password')
    await userEvent.click(screen.getByRole('button', { name: 'Show password' }))
    expect(password).toHaveAttribute('type', 'text')
    await userEvent.click(screen.getByRole('button', { name: 'Hide password' }))
    expect(password).toHaveAttribute('type', 'password')
  })

  it('shows "You were signed out after inactivity." for ?reason=expired', async () => {
    await openLogin('/login?reason=expired')
    expect(screen.getByRole('status')).toHaveTextContent('You were signed out after inactivity.')
  })

  it('redirects a signed-in user away from the login page', async () => {
    renderApp('/login')
    expect(await screen.findByRole('heading', { name: 'Dashboard', level: 1 })).toBeInTheDocument()
  })
})
