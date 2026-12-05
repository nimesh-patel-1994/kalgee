import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

async function fill(current: string, next: string, confirm = next) {
  await userEvent.type(await screen.findByLabelText('Current password'), current)
  await userEvent.type(screen.getByLabelText('New password'), next)
  await userEvent.type(screen.getByLabelText('Confirm new password'), confirm)
  await userEvent.click(screen.getByRole('button', { name: 'Change password' }))
}

describe('ChangePasswordForm (UI-T-007)', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
  })

  it('UI-T-007: 422 invalid-current-password is a field error on "Current password"', async () => {
    server.use(http.post('*/v1/auth/change-password', () => problem(422, 'invalid-current-password', 'Wrong password')))
    renderApp('/profile/password')
    await fill('wrong-password', 'a-new-password')

    const current = screen.getByLabelText('Current password')
    expect(await screen.findByText('The current password is wrong.')).toBeInTheDocument()
    expect(current).toHaveAttribute('aria-invalid', 'true')
    expect(current).toHaveAccessibleDescription('The current password is wrong.')
    await waitFor(() => expect(current).toHaveFocus())
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('UI-T-007: success shows the toast, sends only the two passwords and empties the form', async () => {
    let body: unknown
    server.use(
      http.post('*/v1/auth/change-password', async ({ request }) => {
        body = await request.json()
        return new HttpResponse(null, { status: 204 })
      }),
    )
    renderApp('/profile/password')
    await fill('old-password', 'a-new-password')

    expect(await screen.findByText('Password changed. Other devices were signed out.')).toBeInTheDocument()
    expect(body).toEqual({ currentPassword: 'old-password', newPassword: 'a-new-password' })
    expect(screen.getByLabelText('Current password')).toHaveValue('')
    expect(screen.getByLabelText('New password')).toHaveValue('')
  })

  it('validates before sending: required, length and matching passwords', async () => {
    let calls = 0
    server.use(http.post('*/v1/auth/change-password', () => (calls++, new HttpResponse(null, { status: 204 }))))
    renderApp('/profile/password')
    await userEvent.click(await screen.findByRole('button', { name: 'Change password' }))
    expect(await screen.findByText('Enter your current password.')).toBeInTheDocument()
    expect(screen.getByText('Enter the new password.')).toBeInTheDocument()

    await userEvent.type(screen.getByLabelText('New password'), 'short')
    expect(await screen.findByText('Use at least 8 characters.')).toBeInTheDocument()
    await userEvent.clear(screen.getByLabelText('New password'))

    await fill('old-password', 'a-new-password', 'something-else')
    expect(await screen.findByText('The passwords do not match.')).toBeInTheDocument()
    expect(calls).toBe(0)
  })

  it('shows the lock message for a 429 and a generic error for a 500', async () => {
    server.use(http.post('*/v1/auth/change-password', () => problem(429, 'login-locked', 'Locked', {}, { 'Retry-After': '900' })))
    renderApp('/profile/password')
    await fill('wrong-password', 'a-new-password')
    expect(await screen.findByRole('alert')).toHaveTextContent('Too many attempts. Try again in 15 minutes.')

    server.use(http.post('*/v1/auth/change-password', () => problem(500, 'internal-error', 'Internal error')))
    await userEvent.click(screen.getByRole('button', { name: 'Change password' }))
    expect(await screen.findByText(/Something went wrong\. Please try again\./)).toBeInTheDocument()
  })
})
