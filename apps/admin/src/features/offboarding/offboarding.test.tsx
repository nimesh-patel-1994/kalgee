import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { page, superAdminPermissions } from '@/test/access-fixtures'
import { company, companyAdmin, superAdminMe } from '@/test/company-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { offboarding } from '@/test/platform-fixtures'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { subscription } from '@/test/subscription-fixtures'
import type { OffboardingRequest } from './api'

function serve(requests: OffboardingRequest[], companyOverride = company) {
  const state = { requests }
  server.use(
    http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
    http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
    http.get(`*/v1/platform/companies/${company.id}`, () => HttpResponse.json(companyOverride)),
    http.get('*/v1/platform/offboarding-requests', () => HttpResponse.json(page(state.requests))),
  )
  return state
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-032: offboarding', () => {
  it('UI-T-032: a finished export can be downloaded and shows its deletion date (AC WB-1.2.3 #4)', async () => {
    const state = serve([offboarding])
    const saved = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    URL.createObjectURL = vi.fn(() => 'blob:test')
    URL.revokeObjectURL = vi.fn()
    const authorization: (string | null)[] = []
    server.use(
      http.get('*/v1/platform/offboarding-requests/:id/export', ({ request }) => {
        authorization.push(request.headers.get('Authorization'))
        return new HttpResponse(new Uint8Array([80, 75, 5, 6]), { headers: { 'Content-Type': 'application/zip' } })
      }),
      http.post('*/v1/platform/offboarding-requests/:id/cancel', () => {
        state.requests = [{ ...offboarding, status: 'cancelled' }]
        return HttpResponse.json(state.requests[0])
      }),
    )
    renderApp('/platform/offboarding')
    const table = await screen.findByRole('table', { name: 'Offboarding requests' })
    expect(table).toHaveTextContent('1 Mar 2027')
    await userEvent.click(screen.getByRole('button', { name: `Download export of ${company.name}` }))
    await waitFor(() => expect(saved).toHaveBeenCalled())
    expect(authorization[0]).toMatch(/^Bearer /)
    saved.mockRestore()

    await userEvent.click(screen.getByRole('button', { name: `Cancel request of ${company.name}` }))
    await userEvent.click(screen.getByRole('button', { name: 'Cancel offboarding' }))
    await waitFor(() => expect(table).toHaveTextContent('Cancelled'))
    expect(screen.queryByRole('button', { name: /Download export|Cancel request of/ })).not.toBeInTheDocument()
  })

  it('UI-T-032: starting needs the exact company name and a reason; an open request blocks a second one', async () => {
    const state = serve([], { ...company, status: 'suspended' })
    const sent: unknown[] = []
    server.use(
      http.post('*/v1/platform/companies/:id/offboarding', async ({ request }) => {
        sent.push(await request.json())
        if (sent.length === 1) return problem(422, 'name-mismatch', 'Mismatch', { detail: 'Type the company name exactly as it is shown.' })
        state.requests = [{ ...offboarding, status: 'requested' }]
        return HttpResponse.json(state.requests[0], { status: 201 })
      }),
    )
    renderApp(`/platform/companies/${company.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Offboard' }))
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Company name'), 'Wrong')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Start offboarding' }))
    expect(await within(dialog).findByText('Type the company name exactly as it is shown.')).toBeInTheDocument()
    expect(within(dialog).getByText('Enter the reason.')).toBeInTheDocument()
    expect(sent).toHaveLength(0)
    await userEvent.clear(within(dialog).getByLabelText('Company name'))
    await userEvent.type(within(dialog).getByLabelText('Company name'), company.name)
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Closing')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Start offboarding' }))
    expect(await within(dialog).findAllByText('Type the company name exactly as it is shown.')).not.toHaveLength(0)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Start offboarding' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(sent[1]).toEqual({ confirmName: company.name, reason: 'Closing' })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Reactivate' })).toBeDisabled())
    expect(screen.queryByRole('button', { name: 'Offboard' })).not.toBeInTheDocument()
    // The "Offboard" button is gone: the focus is on the action group, not lost.
    await waitFor(() => expect(screen.getByRole('group', { name: 'Company actions' })).toHaveFocus())
  })

  it('UI-T-032: an open request hides the actions the server refuses', async () => {
    serve([offboarding], { ...company, status: 'suspended' })
    server.use(http.get('*/v1/platform/companies/:id/admin', () => problem(404, 'not-found', 'Not found')))
    renderApp(`/platform/companies/${company.id}`)
    expect(await screen.findByText(/cannot be changed, reactivated or entered/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reactivate' })).toBeDisabled()
    expect(screen.queryByRole('button', { name: /Log in as|Delete|Offboard/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('tab', { name: 'Company Admin' }))
    expect(await screen.findByText('This company has no Company Admin yet.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Create Admin' })).not.toBeInTheDocument()
  })

  it('UI-T-032: an open request leaves the existing Admin and the subscription read-only (CHG-046)', async () => {
    serve([offboarding], { ...company, status: 'suspended' })
    server.use(
      http.get('*/v1/platform/companies/:id/admin', () => HttpResponse.json(companyAdmin)),
      http.get('*/v1/platform/companies/:id/subscription', () => HttpResponse.json({ subscription })),
      http.get('*/v1/platform/companies/:id/subscription/events', () => HttpResponse.json(page([]))),
      http.get('*/v1/platform/plans', () => HttpResponse.json(page([]))),
    )
    renderApp(`/platform/companies/${company.id}`)
    expect(await screen.findByText(/cannot be changed, reactivated or entered/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('tab', { name: 'Company Admin' }))
    expect(await screen.findByText(companyAdmin.fullName)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Edit Admin|Reset credentials/ })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('tab', { name: 'Subscription' }))
    const heading = await screen.findByRole('heading', { name: 'Current plan' })
    expect(within(heading.closest('section')!).queryAllByRole('button')).toHaveLength(0)
  })

  it('UI-T-032: the edit page of a company being offboarded offers no form', async () => {
    serve([offboarding])
    renderApp(`/platform/companies/${company.id}/edit`)
    expect(await screen.findByText(/is being offboarded and cannot be changed/)).toBeInTheDocument()
    expect(screen.queryByLabelText('GSTIN')).not.toBeInTheDocument()
  })

  it('UI-T-032: while the offboarding status is unknown Reactivate is disabled, with a retry', async () => {
    serve([], { ...company, status: 'suspended' })
    let broken = true
    server.use(
      http.get('*/v1/platform/offboarding-requests', () => (broken ? problem(500, 'error', 'Broken') : HttpResponse.json(page([])))),
    )
    renderApp(`/platform/companies/${company.id}`)
    expect(await screen.findByText(/offboarding status could not be loaded/, {}, { timeout: 8_000 })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reactivate' })).toBeDisabled()
    broken = false
    await userEvent.click(screen.getByRole('button', { name: /try again|retry/i }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Reactivate' })).toBeEnabled())
  }, 15_000)

  it('UI-T-032: a refusal because of an offboarding this page does not know of is explained', async () => {
    serve([])
    server.use(http.post('*/v1/platform/companies/:id/status', () => problem(422, 'offboarding-open', 'Being offboarded')))
    renderApp(`/platform/companies/${company.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Suspend' }))
    const dialog = screen.getByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Payment overdue')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Suspend company' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Cancel the request on the Offboarding screen first.')
  })

  it('UI-T-032: a purged company offers no login-as, no reactivation and no new offboarding', async () => {
    serve([{ ...offboarding, status: 'deleted', deletedAt: '2027-03-02T00:00:00Z' }], { ...company, status: 'suspended', deleted: true, contactEmail: '' })
    renderApp(`/platform/companies/${company.id}`)
    expect(await screen.findByText(/its data|data has been deleted/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Offboard|Reactivate|Log in as/ })).not.toBeInTheDocument()
  })
})
