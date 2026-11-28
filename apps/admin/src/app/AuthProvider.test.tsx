import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { RouterProvider, createMemoryRouter } from 'react-router'
import { beforeEach, describe, expect, it } from 'vitest'
import { getSession, resetSession, startSession } from '@/api/session'
import { authKeys } from '@/features/auth/api'
import { me, problem, tokenResponse } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { createQueryClient } from './query-client'
import { CompanyRoute, SuperAdminRoute } from './guards'

describe('AuthProvider and protected routes (UI-T-004)', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
    localStorage.clear()
    sessionStorage.clear()
  })

  it('shows a full-page spinner during the silent refresh, then restores the session from the cookie', async () => {
    server.use(http.post('*/v1/auth/refresh', () => HttpResponse.json(tokenResponse())))
    renderApp('/', { signedIn: false })
    expect(screen.getByRole('status')).toHaveTextContent('Checking your session')
    expect(await screen.findByRole('heading', { name: 'Dashboard', level: 1 })).toBeInTheDocument()
    expect(screen.getByTestId('company-name')).toHaveTextContent('Sunrise Foods')
  })

  it('sends an anonymous visitor to the login page without a message and back to the requested page after sign-in', async () => {
    server.use(http.post('*/v1/auth/login', () => HttpResponse.json(tokenResponse())))
    const { router } = renderApp('/profile/sessions', { signedIn: false })
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(router.state.location.pathname + router.state.location.search).toBe('/login')
    expect(screen.queryByText('You were signed out after inactivity.')).not.toBeInTheDocument()

    server.use(http.get('*/v1/auth/sessions', () => HttpResponse.json({ page: 1, pageSize: 100, totalCount: 0, hasNextPage: false, items: [] })))
    await userEvent.type(screen.getByLabelText('Email or mobile number'), 'asha@example.test')
    await userEvent.type(screen.getByLabelText('Password'), 'a-good-password')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    expect(await screen.findByRole('heading', { name: 'Active sessions', level: 1 })).toBeInTheDocument()
  })

  it('UI-T-004: when the refresh fails the cache is cleared and the user lands on /login?reason=expired; no token in storage', async () => {
    const { router, queryClient } = renderApp('/')
    await screen.findByRole('heading', { name: 'Dashboard', level: 1 })
    expect(queryClient.getQueryData(authKeys.me)).toBeDefined()

    // The access token has expired and the refresh cookie is refused (MSW default).
    server.use(http.get('*/v1/me', () => problem(401, 'unauthenticated', 'Sign in')))
    void queryClient.invalidateQueries({ queryKey: authKeys.me })

    expect(await screen.findByText('You were signed out after inactivity.')).toBeInTheDocument()
    expect(router.state.location.pathname + router.state.location.search).toBe('/login?reason=expired')
    expect(queryClient.getQueryData(authKeys.me)).toBeUndefined()
    expect(localStorage.length).toBe(0)
    expect(sessionStorage.length).toBe(0)
    expect(JSON.stringify(router.state.location)).not.toContain('access-token')
  })

  it('shows the signed-in user in the user menu and signs out from it (cache and memory cleared)', async () => {
    let logoutCalls = 0
    server.use(
      http.post('*/v1/auth/logout', () => {
        logoutCalls++
        return new HttpResponse(null, { status: 204 })
      }),
    )
    const { router, queryClient } = renderApp('/')
    await screen.findByRole('heading', { name: 'Dashboard', level: 1 })
    await userEvent.click(screen.getByRole('button', { name: 'User menu' }))
    expect(await screen.findByText('Asha Verma')).toBeInTheDocument()
    expect(screen.getByText('asha@example.test')).toBeInTheDocument()
    expect(screen.getByRole('menuitem', { name: 'Change password' })).toHaveAttribute('href', '/profile/password')
    expect(screen.getByRole('menuitem', { name: 'Active sessions' })).toHaveAttribute('href', '/profile/sessions')

    await userEvent.click(screen.getByRole('menuitem', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(logoutCalls).toBe(1)
    expect(router.state.location.search).toBe('')
    expect(getSession()).toMatchObject({ status: 'anonymous', reason: 'signed-out' })
    expect(queryClient.getQueryData(authKeys.me)).toBeUndefined()
  })
})

describe('role-kind route wrappers (UI-003)', () => {
  beforeEach(() => resetSession())

  function renderGuarded(element: React.ReactNode) {
    startSession(tokenResponse())
    const router = createMemoryRouter([{ path: '/', element }])
    render(
      <QueryClientProvider client={createQueryClient()}>
        <RouterProvider router={router} />
      </QueryClientProvider>,
    )
  }

  it('SuperAdminRoute denies a company user and CompanyRoute lets them in', async () => {
    renderGuarded(
      <>
        <SuperAdminRoute>platform page</SuperAdminRoute>
        <CompanyRoute>company page</CompanyRoute>
      </>,
    )
    expect(await screen.findByText('company page')).toBeInTheDocument()
    expect(screen.getByText("You don't have access to this page.")).toBeInTheDocument()
    expect(screen.queryByText('platform page')).not.toBeInTheDocument()
  })

  it('SuperAdminRoute lets the Super Admin in, but not while acting as a company', async () => {
    server.use(http.get('*/v1/me', () => HttpResponse.json({ ...me, roleKind: 'super_admin', company: null })))
    renderGuarded(<SuperAdminRoute>platform page</SuperAdminRoute>)
    expect(await screen.findByText('platform page')).toBeInTheDocument()
  })

  it('treats an impersonating Super Admin as a company user', async () => {
    const impersonation = { companyId: me.company?.id, companyName: 'Sunrise Foods', expiresAt: '2026-11-16T10:00:00Z' }
    server.use(http.get('*/v1/me', () => HttpResponse.json({ ...me, roleKind: 'super_admin', company: null, impersonation })))
    renderGuarded(
      <>
        <SuperAdminRoute>platform page</SuperAdminRoute>
        <CompanyRoute>company page</CompanyRoute>
      </>,
    )
    expect(await screen.findByText('company page')).toBeInTheDocument()
    expect(screen.queryByText('platform page')).not.toBeInTheDocument()
  })

  it('offers Retry when the account cannot be loaded', async () => {
    server.use(http.get('*/v1/me', () => problem(500, 'internal-error', 'Internal error')))
    renderGuarded(<CompanyRoute>company page</CompanyRoute>)
    expect(await screen.findByRole('button', { name: 'Retry' })).toBeInTheDocument()
    server.use(http.get('*/v1/me', () => HttpResponse.json(me)))
    await userEvent.click(screen.getByRole('button', { name: 'Retry' }))
    await waitFor(() => expect(screen.getByText('company page')).toBeInTheDocument())
  })
})
