import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { components } from '@/api/schema'
import { resetSession } from '@/api/session'
import { page, superAdminPermissions, systemAdminRole } from '@/test/access-fixtures'
import { company, companyAdmin, gstStates, superAdminMe, usage } from '@/test/company-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

type Schemas = components['schemas']
const base = '*/v1/platform/companies'
const detail = `/platform/companies/${company.id}`

beforeEach(() => {
  resetSession()
  setViewport(1280)
  server.use(
    http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
    http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
    http.get('*/v1/reference/gst-states', () => HttpResponse.json(gstStates)),
    http.get('*/v1/platform/admin-roles', () => HttpResponse.json(page([systemAdminRole]))),
    http.get(`${base}/:companyId`, () => HttpResponse.json(company)),
  )
})

/** Serves the list and records the query of every request. */
function serveList(answer: (query: URLSearchParams) => Schemas['CompanySummary'][], totalCount?: number) {
  const queries: URLSearchParams[] = []
  server.use(
    http.get(base, ({ request }) => {
      const query = new URL(request.url).searchParams
      queries.push(query)
      const items = answer(query)
      return HttpResponse.json({ ...page(items), totalCount: totalCount ?? items.length } satisfies Schemas['PageCompanySummary'])
    }),
  )
  return queries
}

const last = (queries: URLSearchParams[]) => Object.fromEntries(queries[queries.length - 1])

describe('UI-T-016: company list', () => {
  it('UI-T-016: shows the columns with the state name, status badge and missing Admin, and marks a deleted company', async () => {
    serveList(() => [company, { ...company, id: 'x', name: 'Old Mill', status: 'suspended', stateCode: '29', deleted: true, adminName: 'Meena Shah' }])
    renderApp('/platform/companies')
    const row = (await screen.findByRole('link', { name: 'Sunrise Foods' })).closest('tr') as HTMLElement
    expect(await within(row).findByText('Gujarat')).toBeInTheDocument()
    for (const text of ['24AAAAA0000A1Z8', 'Active', 'Not created', '16 Nov 2026']) expect(within(row).getByText(text)).toBeInTheDocument()
    const old = screen.getByRole('link', { name: 'Old Mill' }).closest('tr') as HTMLElement
    for (const text of ['29', 'Suspended', 'Deleted', 'Meena Shah']) expect(within(old).getByText(text)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'New company' })).toHaveAttribute('href', '/platform/companies/new')
  })

  it('UI-T-016: a status filter sends `status`, goes back to page 1, and no match offers "Clear filters"', async () => {
    const queries = serveList((query) => (query.get('status') ? [] : [company]), 60)
    renderApp('/platform/companies')
    await screen.findByRole('link', { name: 'Sunrise Foods' })
    await userEvent.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(last(queries).page).toBe('2'))
    expect(last(queries)).toEqual({ page: '2', pageSize: '25', sort: 'name' })

    server.use(http.get(base, ({ request }) => {
      queries.push(new URL(request.url).searchParams)
      return HttpResponse.json(page(queries[queries.length - 1].get('status') ? [] : [company]))
    }))
    await userEvent.click(screen.getByRole('combobox', { name: 'Status' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Expired' }))
    expect(await screen.findByText('No company matches these filters.')).toBeInTheDocument()
    expect(last(queries)).toEqual({ page: '1', pageSize: '25', sort: 'name', status: 'expired' })

    await userEvent.click(screen.getByRole('button', { name: 'Clear filters' }))
    expect(await screen.findByRole('link', { name: 'Sunrise Foods' })).toBeInTheDocument()
  })

  it('UI-T-016: search and "Show deleted" reach the query; `status` is never sorted descending', async () => {
    const queries = serveList(() => [company])
    renderApp('/platform/companies')
    await screen.findByRole('link', { name: 'Sunrise Foods' })
    await userEvent.type(screen.getByLabelText('Search'), '24AA')
    await userEvent.click(screen.getByRole('checkbox', { name: 'Show deleted' }))
    await waitFor(() => expect(last(queries)).toMatchObject({ q: '24AA', includeDeleted: 'true', page: '1' }))

    const header = within(screen.getByRole('table', { name: 'Companies' }))
    await userEvent.click(header.getByRole('button', { name: 'Status' }))
    await waitFor(() => expect(last(queries).sort).toBe('status'))
    await userEvent.click(header.getByRole('button', { name: 'Status' })) // would be descending: stays ascending
    await userEvent.click(header.getByRole('button', { name: 'Name' }))
    await userEvent.click(header.getByRole('button', { name: 'Name' }))
    await waitFor(() => expect(last(queries).sort).toBe('-name'))
    expect(queries.map((query) => query.get('sort'))).not.toContain('-status')
  })

  it('UI-T-016: an empty list offers to create the first company', async () => {
    serveList(() => [])
    renderApp('/platform/companies')
    expect(await screen.findByText('No companies yet. Create the first company.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'New company' })).toBeInTheDocument()
  })

  it('UI-T-016: a failed load can be retried', async () => {
    server.use(http.get(base, () => problem(403, 'forbidden', 'You may not do this.')))
    renderApp('/platform/companies')
    expect(await screen.findByRole('alert')).toHaveTextContent('The company list could not be loaded. You may not do this.')
    serveList(() => [company])
    await userEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByRole('link', { name: 'Sunrise Foods' })).toBeInTheDocument()
  })

  it.each(['/platform/companies', '/platform/companies/new', detail])('UI-T-016: %s is denied to a Company Admin', async (path) => {
    server.use(http.get('*/v1/me', () => HttpResponse.json({ ...superAdminMe, roleKind: 'company_admin' })))
    renderApp(path)
    expect(await screen.findByRole('heading', { name: /permission|access|forbidden/i })).toBeInTheDocument()
  })
})

const fill = async (label: string, text: string) => {
  const field = screen.getByLabelText(label)
  await userEvent.clear(field)
  await userEvent.type(field, text)
}

async function fillProfile(gstin: string) {
  await fill('Company name', 'Sunrise Foods')
  await fill('GSTIN', gstin)
  await fill('Address line 1', '12 Market Road')
  await fill('City', 'Ahmedabad')
  await fill('Pincode', '380001')
  await fill('Contact email', 'office@sunrise.example.test')
  await fill('Contact phone', '+91 79 4000 0000')
}

function serveCreate(answer: () => Response = () => HttpResponse.json(company, { status: 201 })) {
  const requests: { body: Schemas['CompanyCreate']; key: string | null }[] = []
  server.use(
    http.post(base, async ({ request }) => {
      requests.push({ body: (await request.json()) as Schemas['CompanyCreate'], key: request.headers.get('Idempotency-Key') })
      return answer()
    }),
  )
  return requests
}

describe('UI-T-017: company form', () => {
  it('UI-T-017: a GSTIN with a wrong check character shows a field error and sends nothing (AC WB-1.1.4 #2)', async () => {
    const requests = serveCreate()
    renderApp('/platform/companies/new')
    await screen.findByLabelText('GSTIN')
    await fillProfile('24AAAAA0000A1Z5')
    await userEvent.click(screen.getByRole('button', { name: 'Create company' }))
    expect(await screen.findByText('The check character of the GSTIN is wrong. Check the number.')).toBeInTheDocument()
    expect(screen.getByLabelText('GSTIN')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByLabelText('GSTIN')).toHaveFocus()
    expect(requests).toHaveLength(0)
  })

  it('UI-T-017: upper-cases the GSTIN, fills PAN and state from it, and creates with the contract body', async () => {
    const requests = serveCreate()
    const { router } = renderApp('/platform/companies/new')
    await screen.findByLabelText('GSTIN')
    await fillProfile('24aaaaa0000a1z8')
    expect(screen.getByLabelText('GSTIN')).toHaveValue('24AAAAA0000A1Z8')
    expect(screen.getByLabelText('PAN')).toHaveValue('AAAAA0000A')
    await waitFor(() => expect(screen.getByLabelText('State')).toHaveValue('Gujarat'))
    await userEvent.click(screen.getByRole('button', { name: 'Create company' }))
    await waitFor(() => expect(router.state.location.pathname).toBe(detail))
    expect(requests).toHaveLength(1)
    expect(requests[0].key).toBeTruthy()
    expect(requests[0].body).toEqual({
      name: 'Sunrise Foods',
      logoFileId: null,
      gstin: '24AAAAA0000A1Z8',
      pan: 'AAAAA0000A',
      address: { line1: '12 Market Road', line2: null, city: 'Ahmedabad', pincode: '380001' },
      contactEmail: 'office@sunrise.example.test',
      contactPhone: '+91 79 4000 0000',
      currency: 'INR',
      timezone: 'Asia/Kolkata',
      fyStartMonth: 4,
      initialStatus: 'trial',
    })
  })

  it('UI-T-017: refuses a PAN that differs from the GSTIN, a bad phone and an unknown time zone', async () => {
    const requests = serveCreate()
    renderApp('/platform/companies/new')
    await screen.findByLabelText('GSTIN')
    await fillProfile('24AAAAA0000A1Z8')
    await fill('PAN', 'BBBBB1111B')
    await fill('Contact phone', 'call me')
    await fill('Time zone', 'Mars/Base')
    await userEvent.click(screen.getByRole('button', { name: 'Create company' }))
    expect(await screen.findByText('The PAN must equal characters 3 to 12 of the GSTIN.')).toBeInTheDocument()
    expect(screen.getByText(/Enter a phone number of 6 to 16 characters/)).toBeInTheDocument()
    expect(screen.getByText('Enter a time zone name, for example Asia/Kolkata.')).toBeInTheDocument()
    expect(requests).toHaveLength(0)
  })

  it.each([
    ['gstin-taken', 'GSTIN', 'Another company already uses this GSTIN.'],
    ['pan-taken', 'PAN', 'Another company already uses this PAN.'],
  ])('UI-T-017: 409 %s is a field error (AC WB-1.1.4 #1)', async (code, label, message) => {
    serveCreate(() => problem(409, code, 'Taken'))
    renderApp('/platform/companies/new')
    await screen.findByLabelText('GSTIN')
    await fillProfile('24AAAAA0000A1Z8')
    await userEvent.click(screen.getByRole('button', { name: 'Create company' }))
    expect(await screen.findByText(message)).toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText(label)).toHaveFocus())
  })

  it('UI-T-017: a server field error of a nested field is shown on it', async () => {
    serveCreate(() => problem(400, 'validation', 'Invalid', { errors: { 'address.pincode': ['No such pincode.'] } }))
    renderApp('/platform/companies/new')
    await screen.findByLabelText('GSTIN')
    await fillProfile('24AAAAA0000A1Z8')
    await userEvent.click(screen.getByRole('button', { name: 'Create company' }))
    expect(await screen.findByText('No such pincode.')).toBeInTheDocument()
  })

  it('UI-T-017: an edit warns about corrections, sends only changes with the version, and offers Reload after a conflict', async () => {
    const bodies: Schemas['CompanyUpdate'][] = []
    let stored = company
    server.use(
      http.get(`${base}/:companyId`, () => HttpResponse.json(stored)),
      http.patch(`${base}/:companyId`, async ({ request }) => {
        bodies.push((await request.json()) as Schemas['CompanyUpdate'])
        if (bodies.length > 1) return HttpResponse.json(stored)
        stored = { ...company, name: 'Sunrise Foods Pvt Ltd', version: 8 }
        return problem(409, 'conflict-version', 'Changed')
      }),
    )
    const { router } = renderApp(`${detail}/edit`)
    expect(await screen.findByLabelText('GSTIN')).toHaveValue('24AAAAA0000A1Z8')
    expect(screen.getAllByText('Corrections are recorded in the audit trail.')).toHaveLength(2)
    expect(screen.queryByLabelText('Initial status')).not.toBeInTheDocument()
    await fill('City', 'Surat')
    await userEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('This company was changed by someone else. Reload.')
    expect(bodies[0]).toEqual({ version: 7, address: { line1: '12 Market Road', line2: null, city: 'Surat', pincode: '380001' } })

    await userEvent.click(screen.getByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(screen.getByLabelText('Company name')).toHaveValue('Sunrise Foods Pvt Ltd'))
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    await fill('Contact phone', '079 400000')
    await userEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    await waitFor(() => expect(router.state.location.pathname).toBe(detail))
    expect(bodies[1]).toEqual({ version: 8, contactPhone: '079 400000' })
  })

  it('UI-T-017: uploads the logo with the company-logo purpose', async () => {
    // jsdom's multipart body cannot be read back in a handler: watch what is put into the form.
    const append = vi.spyOn(FormData.prototype, 'append')
    server.use(http.post('*/v1/files', () => problem(413, 'payload-too-large', 'Too large')))
    renderApp('/platform/companies/new')
    await userEvent.upload(await screen.findByLabelText('Logo'), new File(['x'], 'logo.png', { type: 'image/png' }))
    expect(await screen.findByText('The file is larger than 2 MB.')).toBeInTheDocument()
    expect(append).toHaveBeenCalledWith('purpose', 'company-logo')
    append.mockRestore()
  })

  it('UI-T-017: a deleted company cannot be edited', async () => {
    server.use(http.get(`${base}/:companyId`, () => HttpResponse.json({ ...company, deleted: true })))
    renderApp(`${detail}/edit`)
    expect(await screen.findByText('This company is deleted and cannot be changed.')).toBeInTheDocument()
  })
})

describe('UI-T-018: company detail', () => {
  const history: Schemas['CompanyStatusHistoryEntry'][] = []
  let stored: Schemas['Company']
  let admin: Schemas['CompanyAdmin'] | null
  let sent: unknown[]

  beforeEach(() => {
    history.length = 0
    stored = { ...company }
    admin = null
    sent = []
    server.use(
      http.get(`${base}/:companyId`, () => HttpResponse.json(stored)),
      http.get(`${base}/:companyId/status-history`, () => HttpResponse.json(page(history))),
      http.get(`${base}/:companyId/usage`, () => HttpResponse.json(usage)),
      http.get(`${base}/:companyId/admin`, () => (admin ? HttpResponse.json(admin) : problem(404, 'not-found', 'Not found'))),
      http.post(`${base}/:companyId/status`, async ({ request }) => {
        const body = (await request.json()) as Schemas['CompanyStatusChange']
        sent.push(body)
        const toStatus = body.action === 'suspend' ? 'suspended' : 'active'
        history.unshift({ id: `h${history.length}`, fromStatus: stored.status, toStatus, reason: body.reason, changedAt: '2026-11-29T05:00:00Z', changedByName: 'Platform Owner' })
        stored = { ...stored, status: toStatus, version: stored.version + 1 }
        return HttpResponse.json(stored)
      }),
    )
  })

  it('UI-T-018: suspend needs a reason; then the badge says Suspended and the history has the row (AC REQ-005 #2)', async () => {
    renderApp(detail)
    await userEvent.click(await screen.findByRole('button', { name: 'Suspend' }))
    const dialog = screen.getByRole('dialog', { name: 'Suspend Sunrise Foods?' })
    const confirm = within(dialog).getByRole('button', { name: 'Suspend company' })
    expect(confirm).toBeDisabled()
    await userEvent.type(within(dialog).getByLabelText('Reason'), '  ab ')
    expect(confirm).toBeDisabled()
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'c: unpaid')
    await userEvent.click(confirm)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(sent).toEqual([{ action: 'suspend', reason: 'ab c: unpaid', version: 7 }])
    expect(await screen.findByText('Suspended')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reactivate' })).toBeInTheDocument()

    await userEvent.click(screen.getByRole('tab', { name: 'Status history' }))
    const table = await screen.findByRole('table', { name: 'Status history' })
    for (const text of ['Active', 'Suspended', 'ab c: unpaid', 'Platform Owner']) expect(within(table).getByText(text)).toBeInTheDocument()
  })

  it('UI-T-018: a refused status change is an alert in the dialog', async () => {
    server.use(http.post(`${base}/:companyId/status`, () => problem(422, 'invalid-status-transition', 'The company is already suspended.')))
    renderApp(detail)
    await userEvent.click(await screen.findByRole('button', { name: 'Suspend' }))
    await userEvent.type(screen.getByLabelText('Reason'), 'unpaid')
    await userEvent.click(screen.getByRole('button', { name: 'Suspend company' }))
    expect(await within(screen.getByRole('dialog')).findByRole('alert')).toHaveTextContent('The company is already suspended.')
  })

  it('UI-T-018: delete asks for the exact company name and returns to the list', async () => {
    let deleted = false
    serveList(() => [])
    server.use(http.delete(`${base}/:companyId`, () => ((deleted = true), new HttpResponse(null, { status: 204 }))))
    const { router } = renderApp(detail)
    await userEvent.click(await screen.findByRole('button', { name: 'Delete' }))
    const dialog = screen.getByRole('alertdialog')
    const confirm = within(dialog).getByRole('button', { name: 'Delete company' })
    await userEvent.type(within(dialog).getByLabelText('Company name'), 'Sunrise')
    expect(confirm).toBeDisabled()
    await userEvent.type(within(dialog).getByLabelText('Company name'), ' Foods')
    await userEvent.click(confirm)
    await waitFor(() => expect(router.state.location.pathname).toBe('/platform/companies'))
    expect(deleted).toBe(true)
  })

  it('UI-T-018: without an Admin it offers the create form, then shows the Admin and no create action (AC REQ-005 #1)', async () => {
    server.use(
      http.post(`${base}/:companyId/admin`, async ({ request }) => {
        sent.push(await request.json())
        admin = { ...companyAdmin, status: 'invited' }
        return HttpResponse.json(admin, { status: 201 })
      }),
    )
    renderApp(detail)
    await userEvent.click(await screen.findByRole('tab', { name: 'Company Admin' }))
    expect(await screen.findByText('This company has no Company Admin yet.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Create Admin' }))
    await userEvent.click(screen.getByRole('button', { name: 'Create Admin' }))
    expect(await screen.findByText('Choose an admin role.')).toBeInTheDocument()
    await fill('Full name', 'Asha Verma')
    await fill('Email', 'asha@example.test')
    await userEvent.click(screen.getByRole('combobox', { name: 'Admin role' }))
    await userEvent.click(await screen.findByRole('option', { name: systemAdminRole.name }))
    await userEvent.click(screen.getByRole('button', { name: 'Create Admin' }))
    expect(await screen.findByRole('button', { name: 'Reset credentials' })).toBeInTheDocument()
    expect(sent).toEqual([{ fullName: 'Asha Verma', email: 'asha@example.test', adminRoleId: systemAdminRole.id }])
    expect(screen.getByText('Invited')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Create Admin' })).not.toBeInTheDocument()
  })

  it('UI-T-018: 409 company-admin-exists is an alert and the existing Admin is shown', async () => {
    server.use(
      http.post(`${base}/:companyId/admin`, () => {
        admin = companyAdmin
        return problem(409, 'company-admin-exists', 'This company already has a Company Admin.')
      }),
    )
    renderApp(detail)
    await userEvent.click(await screen.findByRole('tab', { name: 'Company Admin' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Create Admin' }))
    await fill('Full name', 'Ravi')
    await fill('Email', 'ravi@example.test')
    await userEvent.click(screen.getByRole('combobox', { name: 'Admin role' }))
    await userEvent.click(await screen.findByRole('option', { name: systemAdminRole.name }))
    await userEvent.click(screen.getByRole('button', { name: 'Create Admin' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('This company already has a Company Admin.')
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(await screen.findByRole('button', { name: 'Edit Admin' })).toBeInTheDocument()
  })

  it('UI-T-018: the Admin can be edited and the credentials reset after a confirmation (AC REQ-005 #3)', async () => {
    admin = companyAdmin
    let resets = 0
    server.use(
      http.patch(`${base}/:companyId/admin`, async ({ request }) => {
        const body = (await request.json()) as Schemas['CompanyAdminUpdate']
        sent.push(body)
        if (body.email) return problem(409, 'email-taken', 'Taken')
        admin = { ...companyAdmin, mobile: null, version: 3 }
        return HttpResponse.json(admin)
      }),
      http.post(`${base}/:companyId/admin/reset-credentials`, () => ((resets += 1), new HttpResponse(null, { status: 202 }))),
    )
    renderApp(detail)
    await userEvent.click(await screen.findByRole('tab', { name: 'Company Admin' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Edit Admin' }))
    await fill('Email', 'taken@example.test')
    await userEvent.click(screen.getByRole('button', { name: 'Save Admin' }))
    expect(await screen.findByText('This email address is already used by another user.')).toBeInTheDocument()
    await fill('Email', companyAdmin.email)
    await userEvent.clear(screen.getByLabelText('Mobile number'))
    await userEvent.click(screen.getByRole('button', { name: 'Save Admin' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Reset credentials' }))
    expect(sent[1]).toEqual({ version: 2, mobile: null })
    const confirm = screen.getByRole('alertdialog')
    expect(confirm).toHaveTextContent('The current password stops working at once.')
    expect(resets).toBe(0)
    await userEvent.click(within(confirm).getByRole('button', { name: 'Reset now' }))
    expect(await screen.findByText('Credentials reset. We emailed a link to set a new password.')).toBeInTheDocument()
    expect(resets).toBe(1)
  })

  it('UI-T-018: shows the profile and the usage counters', async () => {
    renderApp(detail)
    expect(await screen.findByText('12 Market Road, Ahmedabad, 380001')).toBeInTheDocument()
    expect(screen.getByText('April')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('tab', { name: 'Usage' }))
    expect(await screen.findByText('1.5 MB')).toBeInTheDocument()
    expect(screen.getByText('Orders this month')).toBeInTheDocument()
  })

  it('UI-T-018: a deleted company offers no login-as and no change', async () => {
    stored = { ...company, deleted: true }
    renderApp(detail)
    expect(await screen.findByRole('button', { name: 'Offboard' })).toBeInTheDocument()
    for (const name of ['Log in as this company', 'Suspend', 'Delete']) expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('tab', { name: 'Company Admin' }))
    expect(await screen.findByText('This company has no Company Admin yet.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Create Admin' })).not.toBeInTheDocument()
  })

  it('UI-T-018: an unknown company shows an error with Retry', async () => {
    server.use(http.get(`${base}/:companyId`, () => problem(404, 'not-found', 'Not found')))
    renderApp(detail)
    expect(await screen.findByRole('alert')).toHaveTextContent('The company could not be loaded.')
  })
})
