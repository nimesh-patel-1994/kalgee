import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { apiClient } from '@/api/client'
import { getSession, resetSession, startImpersonationSession, startSession } from '@/api/session'
import { signOut } from '@/features/auth/api'
import { page, staffMember, superAdminPermissions } from '@/test/access-fixtures'
import { company, gstStates, impersonatingMe, impersonatingPermissions, impersonationToken, superAdminMe } from '@/test/company-fixtures'
import { problem, tokenResponse } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const detail = `/platform/companies/${company.id}`
const asCompany = (request: Request) => request.headers.get('Authorization') === 'Bearer company-token-1'
const banner = () => screen.queryByRole('region', { name: 'Login as a company' })

/** `METHOD path token` of every call made to the handlers below. */
let calls: string[]
const log = (request: Request) => calls.push(`${request.method} ${new URL(request.url).pathname} ${request.headers.get('Authorization') ?? '-'}`)

beforeEach(() => {
  calls = []
  resetSession()
  setViewport(1280)
  server.use(
    http.get('*/v1/me', ({ request }) => HttpResponse.json(asCompany(request) ? impersonatingMe : superAdminMe)),
    http.get('*/v1/me/permissions', ({ request }) => HttpResponse.json(asCompany(request) ? impersonatingPermissions : superAdminPermissions)),
    http.get('*/v1/reference/gst-states', () => HttpResponse.json(gstStates)),
    http.get('*/v1/platform/companies/:companyId', ({ request }) => (log(request), HttpResponse.json(company))),
    http.post('*/v1/platform/companies/:companyId/impersonation', async ({ request }) => {
      log(request)
      expect(await request.json()).toEqual({ reason: 'Support call 42' })
      return HttpResponse.json(impersonationToken(), { status: 201 })
    }),
    http.post('*/v1/platform/impersonation/end', ({ request }) => (log(request), new HttpResponse(null, { status: 204 }))),
    http.get('*/v1/staff', ({ request }) => (log(request), HttpResponse.json(page([staffMember])))),
    http.get('*/v1/roles', () => HttpResponse.json(page([]))),
  )
})

afterEach(() => vi.useRealTimers())

async function startLoginAs() {
  await userEvent.click(await screen.findByRole('button', { name: 'Log in as this company' }))
  const dialog = screen.getByRole('dialog')
  expect(within(dialog).getByRole('button', { name: 'Start login-as' })).toBeDisabled()
  await userEvent.type(within(dialog).getByLabelText('Reason'), 'Support call 42')
  await userEvent.click(within(dialog).getByRole('button', { name: 'Start login-as' }))
}

describe('UI-T-019: login as a company', () => {
  it('UI-T-019: start shows the banner on two pages with the company token, and End returns to the company detail', async () => {
    const { router, queryClient } = renderApp(detail)
    await startLoginAs()
    await waitFor(() => expect(router.state.location.pathname).toBe('/'))
    expect(await screen.findByRole('heading', { name: 'Dashboard', level: 1 })).toBeInTheDocument()
    expect(banner()).toHaveTextContent('You are acting as Sunrise Foods (Super Admin). Every change is recorded.')
    expect(within(banner() as HTMLElement).getAllByRole('button')).toHaveLength(1) // no dismiss control
    // Nothing cached under the Super Admin carries over.
    expect(queryClient.getQueryCache().findAll({ queryKey: ['companies'] })).toEqual([])

    const menu = screen.getByRole('navigation', { name: 'Main' })
    await userEvent.click(await within(menu).findByRole('link', { name: 'Staff' }))
    expect(await screen.findByRole('link', { name: staffMember.fullName })).toBeInTheDocument()
    expect(banner()).toBeInTheDocument()
    expect(calls).toContain('GET /v1/staff Bearer company-token-1')
    // Neither platform pages nor the Super Admin's own account are offered.
    expect(within(menu).queryByRole('link', { name: 'Companies' })).not.toBeInTheDocument()
    expect(within(menu).queryByRole('link', { name: 'Profile' })).not.toBeInTheDocument()

    await userEvent.click(within(banner() as HTMLElement).getByRole('button', { name: 'End' }))
    await waitFor(() => expect(router.state.location.pathname).toBe(detail))
    expect(await screen.findByRole('button', { name: 'Log in as this company' })).toBeInTheDocument()
    expect(banner()).not.toBeInTheDocument()
    expect(calls).toContain('POST /v1/platform/impersonation/end Bearer company-token-1')
    expect(calls.filter((call) => call.startsWith(`GET /v1/platform${detail.slice(9)}`)).at(-1)).toContain('Bearer access-token-1')
    expect(queryClient.getQueryCache().findAll({ queryKey: ['staff'] })).toEqual([])
    expect(window.localStorage.length + window.sessionStorage.length).toBe(0)
  })

  it('UI-T-023: there is no bell and no unread-count call while acting as a company', async () => {
    server.use(http.get('*/v1/notifications/unread-count', ({ request }) => (log(request), HttpResponse.json({ unread: 3 }))))
    renderApp(detail)
    await startLoginAs()
    await screen.findByRole('heading', { name: 'Dashboard', level: 1 })
    await userEvent.click(await within(screen.getByRole('navigation', { name: 'Main' })).findByRole('link', { name: 'Staff' }))
    await screen.findByRole('link', { name: staffMember.fullName })
    expect(screen.queryByRole('button', { name: /^Notifications/ })).not.toBeInTheDocument()
    expect(calls.filter((call) => call.includes('/v1/notifications'))).toEqual([])
  })

  it('UI-T-019: the profile pages are closed while acting as a company', async () => {
    const { router } = renderApp(detail)
    await startLoginAs()
    await screen.findByRole('heading', { name: 'Dashboard', level: 1 })
    await userEvent.click(screen.getByRole('button', { name: 'User menu' }))
    expect(screen.getByRole('menuitem', { name: 'Sign out' })).toBeInTheDocument()
    for (const name of ['Profile', 'Change password', 'Active sessions']) {
      expect(screen.queryByRole('menuitem', { name })).not.toBeInTheDocument()
    }
    await userEvent.keyboard('{Escape}')
    for (const path of ['/profile', '/profile/password', '/profile/sessions']) {
      await act(() => router.navigate('/'))
      await screen.findByRole('heading', { name: 'Dashboard', level: 1 })
      await act(() => router.navigate(path))
      expect(await screen.findByRole('heading', { name: /permission|access|forbidden/i })).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: /save|change password|log out/i })).not.toBeInTheDocument()
    }
    expect(banner()).toBeInTheDocument()
    await act(() => router.navigate('/platform/companies'))
    expect(await screen.findByRole('heading', { name: /permission|access|forbidden/i })).toBeInTheDocument()
  })

  it('UI-T-019: the banner says when the company is suspended', async () => {
    server.use(
      http.get('*/v1/me', ({ request }) =>
        HttpResponse.json(asCompany(request) ? { ...impersonatingMe, company: { ...impersonatingMe.company, status: 'suspended' } } : superAdminMe),
      ),
    )
    renderApp(detail)
    await startLoginAs()
    expect(await screen.findByText(/This company is suspended\./)).toBeInTheDocument()
  })

  it.each([
    [403, 'forbidden', 'You may not do this.'],
    [404, 'not-found', 'The company was not found.'],
  ])('UI-T-019: a %i on start is an alert and nothing changes', async (status, code, title) => {
    server.use(http.post('*/v1/platform/companies/:companyId/impersonation', () => problem(status, code, title)))
    const { router } = renderApp(detail)
    await startLoginAs()
    expect(await screen.findByRole('alert')).toHaveTextContent(title)
    expect(router.state.location.pathname).toBe(detail)
    expect(getSession().impersonation).toBeUndefined()
  })

  it('UI-T-019: expiry of the token ends it and returns to the company detail', async () => {
    server.use(http.post('*/v1/platform/companies/:companyId/impersonation', () => HttpResponse.json(impersonationToken(1500), { status: 201 })))
    const { router } = renderApp(detail)
    await startLoginAs()
    await screen.findByRole('heading', { name: 'Dashboard', level: 1 })
    await waitFor(() => expect(router.state.location.pathname).toBe(detail), { timeout: 4000 })
    expect(await screen.findByText('Login-as ended. You are back as Super Admin.')).toBeInTheDocument()
    expect(banner()).not.toBeInTheDocument()
  })

  it('UI-T-019: a 401 for the company token ends it without a refresh or a retry with the own token', async () => {
    let refreshes = 0
    server.use(
      http.post('*/v1/auth/refresh', () => ((refreshes += 1), HttpResponse.json(tokenResponse('access-token-2')))),
      http.post('*/v1/staff', ({ request }) => (log(request), problem(401, 'unauthenticated', 'Sign in'))),
    )
    startSession(tokenResponse())
    startImpersonationSession(impersonationToken())
    const { response } = await apiClient.POST('/v1/staff', {
      params: { header: { 'Idempotency-Key': 'k-1' } },
      body: { fullName: 'A', email: 'a@example.test', roleIds: [] },
    })
    expect(response.status).toBe(401)
    expect(calls).toEqual(['POST /v1/staff Bearer company-token-1'])
    expect(refreshes).toBe(0)
    expect(getSession()).toMatchObject({ status: 'authenticated', impersonation: undefined })
  })

  it('UI-T-019: the own session is kept alive while acting as a company, and a refused refresh signs out', async () => {
    let refreshes = 0
    server.use(
      http.post('*/v1/auth/refresh', ({ request }) => {
        log(request)
        refreshes += 1
        return refreshes === 1 ? HttpResponse.json({ ...tokenResponse('access-token-2'), user: superAdminMe }) : problem(401, 'refresh-token-invalid', 'Sign in again')
      }),
    )
    const { router } = renderApp(detail)
    await screen.findByRole('button', { name: 'Log in as this company' })
    vi.useFakeTimers({ shouldAdvanceTime: true })
    act(() => startImpersonationSession(impersonationToken()))
    await screen.findByRole('heading', { name: 'Dashboard', level: 1 })
    expect(refreshes).toBe(0)
    // A third of the 30-minute idle timeout.
    await act(() => vi.advanceTimersByTimeAsync(10 * 60_000))
    await waitFor(() => expect(refreshes).toBe(1))
    expect(calls).toContain('POST /v1/auth/refresh -')
    expect(getSession().impersonation?.companyId).toBe(company.id)
    expect(banner()).toBeInTheDocument()
    await act(() => vi.advanceTimersByTimeAsync(10 * 60_000))
    await waitFor(() => expect(router.state.location.pathname).toBe('/login'))
    expect(getSession()).toMatchObject({ status: 'anonymous' })
    expect(getSession().impersonation).toBeUndefined()
  })

  it('UI-T-019: signing out ends the company session first, then the own one with the own token', async () => {
    server.use(http.post('*/v1/auth/logout', ({ request }) => (log(request), new HttpResponse(null, { status: 204 }))))
    startSession(tokenResponse())
    startImpersonationSession(impersonationToken())
    await signOut()
    expect(calls).toEqual(['POST /v1/platform/impersonation/end Bearer company-token-1', 'POST /v1/auth/logout Bearer access-token-1'])
    expect(getSession()).toMatchObject({ status: 'anonymous' })
    expect(getSession().impersonation).toBeUndefined()
  })

  it('UI-T-019: signing out still ends the own session when the company session cannot be ended', async () => {
    server.use(
      http.post('*/v1/platform/impersonation/end', ({ request }) => (log(request), HttpResponse.error())),
      http.post('*/v1/auth/logout', ({ request }) => (log(request), new HttpResponse(null, { status: 204 }))),
    )
    startSession(tokenResponse())
    startImpersonationSession(impersonationToken())
    await signOut()
    expect(calls).toEqual(['POST /v1/platform/impersonation/end Bearer company-token-1', 'POST /v1/auth/logout Bearer access-token-1'])
    expect(getSession()).toMatchObject({ status: 'anonymous' })
  })

  it('UI-T-019: End returns even when the server cannot be told', async () => {
    server.use(http.post('*/v1/platform/impersonation/end', () => HttpResponse.error()))
    const { router } = renderApp(detail)
    await startLoginAs()
    await userEvent.click(await screen.findByRole('button', { name: 'End' }))
    await waitFor(() => expect(router.state.location.pathname).toBe(detail))
    expect(await screen.findByText(/The server could not be told/)).toBeInTheDocument()
  })
})
