import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { page, superAdminPermissions } from '@/test/access-fixtures'
import { billingSettings, invoice, payment } from '@/test/billing-fixtures'
import { company, superAdminMe } from '@/test/company-fixtures'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import type { Invoice, Payment, PlatformSettings } from './api'

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime('2026-11-29T06:00:00Z')
  resetSession()
  setViewport(1280)
  server.use(
    http.get('*/v1/me', () => HttpResponse.json(superAdminMe)),
    http.get('*/v1/me/permissions', () => HttpResponse.json(superAdminPermissions)),
    http.get('*/v1/platform/companies', () => HttpResponse.json(page([company]))),
    http.get(`*/v1/platform/companies/${company.id}`, () => HttpResponse.json(company)),
  )
})

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
})

const invalid = (field: string, message: string) =>
  problem(400, 'validation-failed', 'The request is not valid.', { errors: { [field]: [message] } })

function serve(start: { settings?: PlatformSettings; invoices?: Invoice[] } = {}) {
  const state = {
    settings: start.settings ?? { billing: billingSettings, secrets: [], version: 1 },
    // The company's subscription period; an invoice may start on any of its days or the day after.
    period: { start: '2026-11-01', end: '2026-11-30' },
    invoices: start.invoices ?? [invoice],
    payments: [] as Payment[],
  }
  const sent: { url: string; body: unknown; key: string | null }[] = []
  const record = async (request: Request) => {
    const body = (await request.json()) as Record<string, unknown>
    sent.push({ url: new URL(request.url).pathname, body, key: request.headers.get('Idempotency-Key') })
    return body
  }
  server.use(
    http.get('*/v1/platform/settings', () => HttpResponse.json(state.settings)),
    http.put('*/v1/platform/settings', async ({ request }) => {
      const body = await record(request)
      state.settings = { ...state.settings, billing: body.billing as typeof billingSettings, version: state.settings.version + 1 }
      return HttpResponse.json(state.settings)
    }),
    http.get('*/v1/platform/subscription-invoices', () => HttpResponse.json(page(state.invoices))),
    http.post('*/v1/platform/subscription-invoices', async ({ request }) => {
      const body = await record(request)
      if (!state.settings.billing) return problem(422, 'billing-settings-missing', 'Billing settings are missing')
      const day = String(body.periodStart)
      const dayAfterEnd = new Date(Date.parse(state.period.end) + 86_400_000).toISOString().slice(0, 10)
      if (day < state.period.start || day > dayAfterEnd) {
        return invalid('periodStart', 'Choose a day from the start of the subscription to the day after its end.')
      }
      state.invoices = [invoice]
      return HttpResponse.json(invoice, { status: 201 })
    }),
    http.post('*/v1/platform/subscription-invoices/:id/payments', async ({ request }) => {
      const body = await record(request)
      if (String(body.paidOn) > '2026-11-29') return invalid('paidOn', 'The payment date cannot be after today.')
      if (body.amount !== invoice.total) return problem(422, 'amount-mismatch', 'The amount differs from the amount due.')
      state.invoices = [{ ...invoice, status: 'paid', paidAt: payment.paidAt }]
      state.payments = [payment]
      return HttpResponse.json(payment, { status: 201 })
    }),
    http.get(`*/v1/platform/companies/${company.id}/payments`, () => HttpResponse.json(page(state.payments))),
  )
  return { sent, state }
}

async function choose(combobox: string, option: string) {
  await userEvent.click(await screen.findByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

describe('UI-T-025: billing page', () => {
  it('UI-T-025: a recorded payment marks the invoice Paid and appears in the history (AC REQ-011 #3)', async () => {
    const { sent } = serve()
    const { router } = renderApp('/platform/billing')
    const table = await screen.findByRole('table', { name: 'Invoices' })
    expect(within(table).getByText('Due')).toBeInTheDocument()

    await userEvent.click(within(table).getByRole('button', { name: `Record payment for ${invoice.number}` }))
    const dialog = screen.getByRole('dialog', { name: 'Record a payment' })
    expect(within(dialog).getByLabelText('Amount (INR)')).toHaveValue('1178.82')
    expect(within(dialog).getByLabelText('Payment date')).toHaveValue('2026-11-29')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Record payment' }))
    expect(await within(dialog).findByText('Choose how it was paid.')).toBeInTheDocument()
    expect(within(dialog).getByText('Enter the payment reference.')).toBeInTheDocument()
    expect(sent).toHaveLength(0)

    await choose('Payment method', 'Bank transfer')
    await userEvent.type(within(dialog).getByLabelText('Reference'), 'NEFT-000123')
    await userEvent.clear(within(dialog).getByLabelText('Amount (INR)'))
    await userEvent.type(within(dialog).getByLabelText('Amount (INR)'), '1000')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Record payment' }))
    expect(await within(dialog).findByText(/must equal the amount due, ₹1,178\.82/)).toBeInTheDocument()

    await userEvent.clear(within(dialog).getByLabelText('Amount (INR)'))
    await userEvent.type(within(dialog).getByLabelText('Amount (INR)'), '1178.82')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Record payment' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await waitFor(() => expect(within(screen.getByRole('table', { name: 'Invoices' })).getByText('Paid')).toBeInTheDocument())
    expect(screen.queryByRole('button', { name: `Record payment for ${invoice.number}` })).not.toBeInTheDocument()
    expect(sent[1].body).toEqual({ method: 'bank-transfer', reference: 'NEFT-000123', paidOn: '2026-11-29', amount: 1178.82 })
    expect(sent[1].key).toBeTruthy()
    expect(sent[1].key).not.toBe(sent[0].key)

    await router.navigate(`/platform/companies/${company.id}`)
    await userEvent.click(await screen.findByRole('tab', { name: 'Payments' }))
    const history = await screen.findByRole('table', { name: 'Payment history' })
    expect(within(history).getByText('NEFT-000123')).toBeInTheDocument()
    expect(within(history).getByText('Bank transfer')).toBeInTheDocument()
  })

  it('UI-T-025: a retry after a server failure keeps the Idempotency-Key; a paid invoice is explained', async () => {
    serve()
    const keys: (string | null)[] = []
    server.use(
      http.post('*/v1/platform/subscription-invoices/:id/payments', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        return keys.length === 1 ? problem(500, 'unexpected', 'Failed') : problem(422, 'invoice-not-payable', 'This invoice is already paid.')
      }),
    )
    renderApp('/platform/billing')
    await userEvent.click(await screen.findByRole('button', { name: `Record payment for ${invoice.number}` }))
    const dialog = screen.getByRole('dialog')
    await choose('Payment method', 'UPI')
    await userEvent.type(within(dialog).getByLabelText('Reference'), 'U1')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Record payment' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('trace-test-1')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Record payment' }))
    expect(await within(dialog).findByText('This invoice is already paid.')).toBeInTheDocument()
    expect(keys[1]).toBe(keys[0])
    expect(within(dialog).getByRole('button', { name: 'Record payment' })).toBeDisabled()
  })

  it('UI-T-025: issuing keeps the Idempotency-Key while in progress and when throttled', async () => {
    serve({ invoices: [] })
    const keys: (string | null)[] = []
    server.use(
      http.post('*/v1/platform/subscription-invoices', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        if (keys.length === 1) return problem(409, 'idempotency-in-progress', 'Still being processed.')
        if (keys.length === 2) return problem(429, 'rate-limited', 'Slow down', {}, { 'Retry-After': '5' })
        return HttpResponse.json(invoice, { status: 201 })
      }),
    )
    renderApp('/platform/billing')
    await userEvent.click(await screen.findByRole('button', { name: 'Issue invoice' }))
    const dialog = screen.getByRole('dialog')
    await choose('Company', company.name)
    await userEvent.type(within(dialog).getByLabelText('Period start date'), '2026-12-01')
    const send = () => userEvent.click(within(dialog).getByRole('button', { name: 'Issue invoice' }))
    await send()
    expect(await within(dialog).findByText('Still being processed.')).toBeInTheDocument()
    await send()
    expect(await within(dialog).findByText(/Try again in 5 seconds/)).toBeInTheDocument()
    await send()
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(keys).toHaveLength(3)
    expect(new Set(keys).size).toBe(1)
  })

  it('UI-T-025: a payment date in the future and a period outside the subscription are refused on their fields', async () => {
    serve()
    renderApp('/platform/billing')
    await userEvent.click(await screen.findByRole('button', { name: `Record payment for ${invoice.number}` }))
    let dialog = screen.getByRole('dialog')
    await choose('Payment method', 'Cash')
    await userEvent.type(within(dialog).getByLabelText('Reference'), 'C1')
    await userEvent.clear(within(dialog).getByLabelText('Payment date'))
    await userEvent.type(within(dialog).getByLabelText('Payment date'), '2026-11-30')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Record payment' }))
    await waitFor(() => expect(within(dialog).getByLabelText('Payment date')).toHaveAccessibleDescription('The payment date cannot be after today.'))
    await userEvent.keyboard('{Escape}')

    await userEvent.click(screen.getByRole('button', { name: 'Issue invoice' }))
    dialog = screen.getByRole('dialog', { name: 'Issue an invoice' })
    await choose('Company', company.name)
    await userEvent.type(within(dialog).getByLabelText('Period start date'), '2026-12-02')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Issue invoice' }))
    await waitFor(() =>
      expect(within(dialog).getByLabelText('Period start date')).toHaveAccessibleDescription(
        'Choose a day from the start of the subscription to the day after its end.',
      ),
    )
  })

  it('UI-T-025: views the invoice and downloads its PDF', async () => {
    serve()
    let downloaded = ''
    URL.createObjectURL = vi.fn(() => 'blob:invoice')
    URL.revokeObjectURL = vi.fn()
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      downloaded = this.download
    })
    server.use(
      http.get(`*/v1/platform/subscription-invoices/${invoice.id}`, () => HttpResponse.json(invoice)),
      http.get(`*/v1/platform/subscription-invoices/${invoice.id}/pdf`, () =>
        new HttpResponse('%PDF-1.4', { headers: { 'Content-Type': 'application/pdf' } }),
      ),
    )
    renderApp('/platform/billing')
    const view = await screen.findByRole('button', { name: `View ${invoice.number}` })
    await userEvent.click(view)
    const dialog = screen.getByRole('dialog', { name: `Invoice ${invoice.number}` })
    expect(await within(dialog).findAllByText('₹89.91')).toHaveLength(2)
    expect(within(dialog).getByText('Place of supply', { selector: 'dt' }).nextElementSibling).toHaveTextContent('24')
    await userEvent.keyboard('{Escape}')
    expect(view).toHaveFocus()

    await userEvent.click(screen.getByRole('button', { name: `Download PDF of ${invoice.number}` }))
    await waitFor(() => expect(downloaded).toBe('KLG-2627-00001.pdf'))
  })

  it('UI-T-025: filters by status and shows the filtered empty state; a refused list shows Retry', async () => {
    serve()
    const queries: string[] = []
    server.use(
      http.get('*/v1/platform/subscription-invoices', ({ request }) => {
        const query = new URL(request.url).searchParams
        queries.push(query.toString())
        return HttpResponse.json(page(query.get('status') === 'paid' ? [] : [invoice]))
      }),
    )
    renderApp('/platform/billing')
    await screen.findByRole('table', { name: 'Invoices' })
    await choose('Status', 'Paid')
    expect(await screen.findByText('No invoice matches these filters.')).toBeInTheDocument()
    expect(queries.at(-1)).toContain('status=paid')
    await choose('Company', company.name)
    await waitFor(() => expect(queries.at(-1)).toContain(`companyId=${company.id}`))
    server.use(http.get('*/v1/platform/subscription-invoices', () => problem(403, 'forbidden', 'Not allowed')))
    await userEvent.click(screen.getByRole('button', { name: 'Clear filters' }))
    await choose('Status', 'Due')
    expect(await screen.findByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })
})

describe('UI-T-032: invoice issue during offboarding', () => {
  it('UI-T-032: issuing an invoice for a company being offboarded explains the refusal (CHG-046)', async () => {
    serve()
    server.use(http.post('*/v1/platform/subscription-invoices', () => problem(422, 'offboarding-open', 'Being offboarded')))
    renderApp('/platform/billing')
    await userEvent.click(await screen.findByRole('button', { name: 'Issue invoice' }))
    const dialog = screen.getByRole('dialog', { name: 'Issue an invoice' })
    await choose('Company', company.name)
    await userEvent.type(within(dialog).getByLabelText('Period start date'), '2026-12-01')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Issue invoice' }))
    expect(await within(dialog).findByText(/Cancel the request on the Offboarding screen first\./)).toBeInTheDocument()
  })
})

describe('UI-T-058: billing settings', () => {
  it('UI-T-058: issuing with settings missing asks to complete them; after saving the invoice is issued', async () => {
    const { sent } = serve({ settings: { secrets: [], version: 0 }, invoices: [] })
    renderApp('/platform/billing')
    expect(await screen.findByText('No invoices yet.')).toBeInTheDocument()
    expect(await screen.findByText(/Complete these first: legal name, GSTIN/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Complete billing settings' }))
    await waitFor(() => expect(screen.getByRole('tab', { name: 'Billing settings' })).toHaveFocus())
    await userEvent.click(screen.getByRole('tab', { name: 'Invoices' }))

    const issue = async () => {
      await userEvent.click(screen.getByRole('button', { name: 'Issue invoice' }))
      const dialog = screen.getByRole('dialog', { name: 'Issue an invoice' })
      await choose('Company', company.name)
      await userEvent.type(within(dialog).getByLabelText('Period start date'), '2026-12-01')
      await userEvent.click(within(dialog).getByRole('button', { name: 'Issue invoice' }))
      return dialog
    }
    const refused = await issue()
    expect(await within(refused).findByText('Complete these first: save the billing settings.')).toBeInTheDocument()
    await userEvent.click(within(refused).getByRole('button', { name: 'Open billing settings' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    // Also after the pop-up's own delayed focus handling.
    await new Promise((resolve) => setTimeout(resolve, 20))
    expect(screen.getByRole('tab', { name: 'Billing settings' })).toHaveFocus()

    // Nothing is pre-filled; an invalid GSTIN is refused before anything is sent.
    expect(await screen.findByLabelText('Legal name')).toHaveValue('')
    await userEvent.type(screen.getByLabelText('GSTIN'), '24AAAAA0000A1Z5')
    await userEvent.click(screen.getByRole('button', { name: 'Save billing settings' }))
    expect(await screen.findByText('Enter a valid GSTIN (15 characters).')).toBeInTheDocument()
    expect(screen.getByText('Enter a GST rate from 0 to 100, with at most two decimal places.')).toBeInTheDocument()
    expect(sent).toHaveLength(1)

    await userEvent.type(screen.getByLabelText('Legal name'), billingSettings.legalName)
    await userEvent.clear(screen.getByLabelText('GSTIN'))
    await userEvent.type(screen.getByLabelText('GSTIN'), billingSettings.gstin)
    await userEvent.type(screen.getByLabelText('Address'), billingSettings.address)
    await userEvent.type(screen.getByLabelText('SAC code'), billingSettings.sac)
    await userEvent.type(screen.getByLabelText('GST rate (%)'), '18')
    await userEvent.type(screen.getByLabelText('Invoice number prefix'), 'klg')
    await userEvent.click(screen.getByRole('button', { name: 'Save billing settings' }))
    expect(await screen.findByText('Billing settings saved.')).toBeInTheDocument()
    expect(sent[1].body).toEqual({ billing: billingSettings, version: 0 })
    await waitFor(() => expect(screen.queryByText(/Complete these first/)).not.toBeInTheDocument())

    await userEvent.click(screen.getByRole('tab', { name: 'Invoices' }))
    await issue()
    expect(await screen.findByText(`Invoice ${invoice.number} was issued.`)).toBeInTheDocument()
    expect(await screen.findByRole('table', { name: 'Invoices' })).toHaveTextContent(invoice.number)
    expect(sent.at(-1)?.body).toEqual({ companyId: company.id, periodStart: '2026-12-01' })
    expect(sent.at(-1)?.key).toBeTruthy()
  })
})
