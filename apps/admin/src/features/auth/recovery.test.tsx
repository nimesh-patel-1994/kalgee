import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { getSession, resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const NEUTRAL = 'If an account exists for this email or mobile, we sent a link.'
const TOKEN = 'reset-token-0123456789abcdef' // secret-scan:ignore (dummy test value or field name, not a secret)

async function sendForgot(identifier: string) {
  renderApp('/forgot-password', { signedIn: false })
  await userEvent.type(await screen.findByLabelText('Email or mobile number'), identifier)
  await userEvent.click(screen.getByRole('button', { name: 'Send link' }))
}

async function openReset(path = `/reset-password?token=${TOKEN}`) {
  const app = renderApp(path, { signedIn: false })
  await screen.findByRole('heading', { name: 'Set your password' })
  return app
}

async function setPassword(password: string, confirm = password) {
  await userEvent.type(screen.getByLabelText('New password'), password)
  await userEvent.type(screen.getByLabelText('Confirm new password'), confirm)
  await userEvent.click(screen.getByRole('button', { name: 'Set password' }))
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('Forgot password (UI-T-006)', () => {
  it.each(['asha@example.test', 'nobody@example.test', '9800000000'])('UI-T-006: shows the same neutral message for %s', async (identifier) => {
    let body: unknown
    server.use(
      http.post('*/v1/auth/forgot', async ({ request }) => {
        body = await request.json()
        return new HttpResponse(null, { status: 202 })
      }),
    )
    await sendForgot(identifier)
    expect(await screen.findByRole('status')).toHaveTextContent(NEUTRAL)
    expect(body).toEqual({ identifier })
    expect(screen.queryByRole('button', { name: 'Send link' })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to sign in' })).toHaveAttribute('href', '/login')
  })

  it('validates the identifier before sending', async () => {
    renderApp('/forgot-password', { signedIn: false })
    await userEvent.click(await screen.findByRole('button', { name: 'Send link' }))
    expect(await screen.findByText('Enter your email or mobile number.')).toBeInTheDocument()
  })

  it('shows the wait for a 429 and an error (not the neutral message) when the server fails', async () => {
    server.use(http.post('*/v1/auth/forgot', () => problem(429, 'rate-limited', 'Slow down', {}, { 'Retry-After': '3600' })))
    await sendForgot('asha@example.test')
    expect(await screen.findByRole('alert')).toHaveTextContent('Too many requests. Try again in 60 minutes.')

    server.use(http.post('*/v1/auth/forgot', () => problem(500, 'internal-error', 'Internal error')))
    await userEvent.click(screen.getByRole('button', { name: 'Send link' }))
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Something went wrong. Please try again.'))
    expect(screen.queryByText(NEUTRAL)).not.toBeInTheDocument()
  })
})

describe('Reset / set password (UI-T-006)', () => {
  it('UI-T-006: the token is removed from the location after load and still sent with the new password', async () => {
    let body: unknown
    server.use(
      http.post('*/v1/auth/reset', async ({ request }) => {
        body = await request.json()
        return new HttpResponse(null, { status: 204 })
      }),
    )
    const { router } = await openReset()
    await waitFor(() => expect(router.state.location.search).toBe(''))
    expect(router.state.location.pathname).toBe('/reset-password')
    expect(router.state.historyAction).toBe('REPLACE')

    await setPassword('a-new-password')

    expect(await screen.findByRole('status')).toHaveTextContent('Password set. Please sign in.')
    expect(router.state.location.pathname).toBe('/login')
    expect(body).toEqual({ token: TOKEN, newPassword: 'a-new-password' })
    expect(getSession().status).toBe('anonymous')
    expect(localStorage.length + sessionStorage.length).toBe(0)
  })

  it('UI-T-006: mismatched passwords give a field error and no request', async () => {
    let calls = 0
    server.use(http.post('*/v1/auth/reset', () => (calls++, new HttpResponse(null, { status: 204 }))))
    await openReset()
    await setPassword('a-new-password', 'another-password')
    expect(await screen.findByText('The passwords do not match.')).toBeInTheDocument()
    expect(screen.getByLabelText('Confirm new password')).toHaveAttribute('aria-invalid', 'true')
    expect(calls).toBe(0)
  })

  it('enforces 8 to 128 characters', async () => {
    await openReset()
    await setPassword('short')
    expect(await screen.findByText('Use at least 8 characters.')).toBeInTheDocument()
  })

  it('UI-T-006: 400 invalid-reset-token shows the expired-link message with a link to request a new one', async () => {
    server.use(http.post('*/v1/auth/reset', () => problem(400, 'invalid-reset-token', 'Invalid token')))
    await openReset()
    await setPassword('a-new-password')
    expect(await screen.findByRole('alert')).toHaveTextContent('This link is invalid or has expired.')
    expect(screen.getByRole('link', { name: 'Request a new link' })).toHaveAttribute('href', '/forgot-password')
    expect(screen.queryByLabelText('New password')).not.toBeInTheDocument()
  })

  it('shows the expired-link message when the link has no token', async () => {
    await openReset('/reset-password')
    expect(screen.getByRole('alert')).toHaveTextContent('This link is invalid or has expired.')
  })

  it('maps a server field error on the new password and shows the wait for a 429', async () => {
    server.use(http.post('*/v1/auth/reset', () => problem(400, 'validation-failed', 'Validation failed', { errors: { newPassword: ['Do not use your email as the password.'] } })))
    await openReset()
    await setPassword('asha@example.test')
    expect(await screen.findByText('Do not use your email as the password.')).toBeInTheDocument()

    server.use(http.post('*/v1/auth/reset', () => problem(429, 'rate-limited', 'Slow down', {}, { 'Retry-After': '60' })))
    await userEvent.click(screen.getByRole('button', { name: 'Set password' }))
    expect(await screen.findByText('Too many requests. Try again in 1 minute.')).toBeInTheDocument()
  })
})
