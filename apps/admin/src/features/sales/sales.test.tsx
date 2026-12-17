import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { components } from '@/api/schema'
import { resetSession } from '@/api/session'
import { gstinError } from '@/shared/lib/gstin'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { customerId, MAHARASHTRA_GSTIN, MASALA_BARCODE, productId } from '@/test/sales-fixtures'
import { salesGrants, serveSales } from '@/test/sales-server'
import { server } from '@/test/server'

type SalesInvoiceCreate = components['schemas']['SalesInvoiceCreate']
type SalesInvoicePreview = components['schemas']['SalesInvoicePreview']

const NEW = '/sales/invoices/new'
const LIST = '/sales/invoices'
const MASALA = 'Masala Mix 200 g'

const field = (label: string | RegExp) => screen.getByLabelText(label)
const type = async (label: string | RegExp, text: string) => {
  await userEvent.clear(field(label))
  await userEvent.type(field(label), text)
}
const choose = async (label: string | RegExp, option: string | RegExp) => {
  await userEvent.click(screen.getByRole('combobox', { name: label }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}
const click = (name: string | RegExp) => userEvent.click(screen.getByRole('button', { name }))
const formReady = () => screen.findByRole('form', { name: 'Sales invoice' })
const search = () => screen.getByRole('searchbox', { name: 'Scan or search product' })
const scan = (term: string = MASALA_BARCODE) => userEvent.type(search(), `${term}{Enter}`)
const preview = () => screen.getByRole('region', { name: 'Preview' })
const lineGroup = (n: number) => screen.getByRole('group', { name: new RegExp(`^Line ${n}:`) })
const b2b = () => screen.getByRole('switch', { name: 'B2B invoice' })
const pickCustomer = async (name: string) => {
  await userEvent.type(screen.getByRole('searchbox', { name: 'Customer' }), name.slice(0, 4))
  await userEvent.click(await screen.findByRole('button', { name: new RegExp(`^${name}`) }))
}

async function openWithMasala(api = serveSales()) {
  const app = renderApp(NEW)
  await formReady()
  await scan()
  await screen.findByRole('group', { name: `Line 1: ${MASALA}` })
  return { api, ...app }
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})
afterEach(() => vi.restoreAllMocks())

describe('UI-T-099: SalesInvoiceList', () => {
  const two = () => {
    const api = serveSales()
    const line = { productId: productId(1), quantity: 1 }
    const b2bInvoice = api.seed({ billType: 'credit', customerId: customerId(1), lines: [line] })
    const b2cInvoice = api.seed({ billType: 'cash', lines: [line] })
    b2cInvoice.status = 'cancelled'
    return { api, b2bInvoice, b2cInvoice }
  }

  it('UI-T-099: shows type and status in words and links to the invoice', async () => {
    const { b2bInvoice } = two()
    renderApp(LIST)
    const table = await screen.findByRole('table', { name: 'Sales invoices' })
    for (const word of ['B2B', 'B2C', 'Issued', 'Cancelled', 'Lakshmi Stores', 'Cash customer']) expect(within(table).getByText(word)).toBeInTheDocument()
    expect(within(table).getByRole('link', { name: b2bInvoice.number })).toHaveAttribute('href', `/sales/invoices/${b2bInvoice.id}`)
    expect(screen.getByRole('link', { name: 'New invoice' })).toBeInTheDocument()
  })

  it('UI-T-099: the request carries the filters', async () => {
    const { api } = two()
    renderApp(LIST)
    await screen.findByRole('table', { name: 'Sales invoices' })
    await choose('Status', 'Cancelled')
    await choose('Invoice type', 'B2C')
    await choose('Bill type', 'Cash')
    await choose('Customer', 'Meena Rao')
    await type('From date', '2026-04-01')
    await type('To date', '2027-03-31')
    await type('Number or buyer', 'cash')
    await waitFor(() => {
      const query = api.posts('GET /v1/sales-invoices').at(-1)!.query
      expect(Object.fromEntries(query)).toMatchObject({ status: 'cancelled', invoiceType: 'b2c', billType: 'cash', customerId: customerId(2), fromDate: '2026-04-01', toDate: '2027-03-31', q: 'cash' })
    })
    expect(await screen.findByText('No invoices match these filters.')).toBeInTheDocument()
  })

  it('UI-T-099: the empty state offers New; staff without create get no button', async () => {
    serveSales()
    renderApp(LIST)
    expect(await screen.findByText('No invoices yet.')).toBeInTheDocument()
    expect(await screen.findByRole('link', { name: 'New invoice' })).toBeInTheDocument()
  })

  it('UI-T-099: staff without sales_invoices:create see no New button and cannot open the form', async () => {
    serveSales({ grants: salesGrants(['view']) })
    const { router } = renderApp(LIST)
    expect(await screen.findByText('No invoices yet.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'New invoice' })).not.toBeInTheDocument()
    await router.navigate(NEW)
    await waitFor(() => expect(screen.queryByRole('form', { name: 'Sales invoice' })).not.toBeInTheDocument())
  })

  it('UI-T-099: a failed load offers Retry', async () => {
    serveSales()
    server.use(http.get('*/v1/sales-invoices', () => problem(403, 'permission-denied', 'You may not see invoices.')))
    renderApp(LIST)
    expect(await screen.findByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })
})

describe('UI-T-100: SalesInvoiceForm', () => {
  it('UI-T-100: scanning a barcode twice gives one line of 2; the earliest batch and the price are filled in', async () => {
    const { api } = await openWithMasala()
    await scan()
    await waitFor(() => expect(field(/^Quantity/)).toHaveValue('2'))
    expect(screen.getAllByRole('group', { name: /^Line/ })).toHaveLength(1)
    expect(await within(lineGroup(1)).findByText('Batch MM-JAN10, expires 10 Jan 2099')).toBeInTheDocument()
    await waitFor(() => expect(field('Rate (₹)')).toHaveValue('100'))
    await waitFor(() => expect(within(preview()).getByText('Total').nextSibling).toHaveTextContent('₹224.00'))
    // An unedited rate is left to the server.
    await click('Save invoice')
    await waitFor(() => expect(api.posts()).toHaveLength(1))
    expect(api.posts()[0]!.body).toMatchObject({ billType: 'cash', invoiceDate: null, lines: [{ productId: productId(1), quantity: 2, rate: null }] })
    expect(api.posts('POST /v1/sales-invoices/preview').at(-1)!.body).toMatchObject({ invoiceDate: null })
  })

  it('UI-T-100: a date the user changed is sent', async () => {
    const { api } = await openWithMasala()
    await type('Invoice date', '2026-04-02')
    await click('Save invoice')
    await waitFor(() => expect(api.posts()).toHaveLength(1))
    expect(api.posts()[0]!.body).toMatchObject({ invoiceDate: '2026-04-02' })
  })

  it('UI-T-100: a date before GST began is a field error and nothing is sent', async () => {
    const { api } = await openWithMasala()
    await type('Invoice date', '2017-06-30')
    await click('Save invoice')
    expect(await screen.findByText('The date cannot be before 1 July 2017.')).toBeInTheDocument()
    expect(api.posts()).toHaveLength(0)
  })

  it('UI-T-100: totals are not shown while the preview reports a shortfall', async () => {
    await openWithMasala()
    await within(preview()).findByText('Total')
    await type(/^Quantity/, '16')
    expect(await within(preview()).findByText(/totals are not shown/)).toBeInTheDocument()
    expect(within(preview()).queryByText('Total')).not.toBeInTheDocument()
    await type(/^Quantity/, '1')
    expect(await within(preview()).findByText('Total')).toBeInTheDocument()
  })

  it('UI-T-100: totals are not shown while the preview reports an expired batch', async () => {
    const api = serveSales()
    server.use(
      http.post('*/v1/sales-invoices/preview', async ({ request }) => {
        const body = (await request.clone().json()) as SalesInvoiceCreate
        const answer = api.handle('POST', 'sales-invoices/preview', new URLSearchParams(), body, null)!.body as SalesInvoicePreview
        return HttpResponse.json({ ...answer, problems: [{ requestLineIndex: 0, code: 'batch-expired', message: 'Batch MM-JAN10 has expired.' }] })
      }),
    )
    await openWithMasala(api)
    expect(await within(preview()).findByText(/totals are not shown/)).toBeInTheDocument()
    expect(within(preview()).queryByText('Total')).not.toBeInTheDocument()
  })

  it('UI-T-100: a scan answered late keeps what is being typed for the next one', async () => {
    let answer = () => {}
    const held = new Promise<void>((resolve) => (answer = resolve))
    serveSales()
    server.use(
      http.get('*/v1/sales/products', async ({ request }) => {
        if (new URL(request.url).searchParams.get('q') === MASALA_BARCODE) await held
        // Falls through to the mock.
        return undefined
      }),
    )
    renderApp(NEW)
    await formReady()
    await scan()
    await userEvent.type(search(), 'Tur')
    answer()
    expect(await screen.findByRole('group', { name: `Line 1: ${MASALA}` })).toBeInTheDocument()
    expect(search()).toHaveValue('Tur')
    expect(await screen.findByRole('button', { name: /Turmeric powder/ })).toBeInTheDocument()
  })

  it('UI-T-100: typed text lists the matches with the sellable quantity and first batch', async () => {
    serveSales()
    renderApp(NEW)
    await formReady()
    await userEvent.type(search(), 'Turm{Enter}')
    const match = await screen.findByRole('button', { name: /Turmeric powder 1 kg/ })
    expect(match).toHaveTextContent('2 kg to sell. Batch TP-7')
    await userEvent.click(match)
    expect(await screen.findByRole('group', { name: 'Line 1: Turmeric powder 1 kg' })).toBeInTheDocument()
    await userEvent.type(search(), 'nothing{Enter}')
    expect(await screen.findByText('No product matches "nothing".')).toBeInTheDocument()
  })

  it('UI-T-100: a quantity beyond the first batch shows both parts', async () => {
    await openWithMasala()
    await type(/^Quantity/, '15')
    const list = await screen.findByRole('list', { name: 'Batches of line 1' })
    expect(within(list).getAllByRole('listitem').map((item) => item.textContent)).toEqual([expect.stringMatching(/MM-JAN10.*: 10 pcs/), expect.stringMatching(/MM-JAN20.*: 5 pcs/)])
  })

  it('UI-T-100: a role without stock:view pins a batch from the sales batch list', async () => {
    expect(salesGrants().map((grant) => grant.module)).not.toContain('stock')
    const { api } = await openWithMasala()
    await click('Choose batch for line 1')
    await userEvent.click(screen.getByRole('combobox', { name: 'Batch' }))
    await userEvent.click(await screen.findByRole('option', { name: /MM-JAN20.*5 pcs/ }))
    expect(await within(lineGroup(1)).findByText('Batch MM-JAN20, expires 20 Jan 2099')).toBeInTheDocument()
    await click('Save invoice')
    await waitFor(() => expect(api.posts()).toHaveLength(1))
    expect(api.posts()[0]!.body).toMatchObject({ lines: [{ batchId: expect.stringMatching(/730002$/) }] })
    expect(api.calls.some((c) => c.call.includes('/v1/stock/'))).toBe(false)
  })

  it('UI-T-100: a buyer GSTIN of another state suggests B2B with IGST; B2C is sent when chosen', async () => {
    const { api } = await openWithMasala()
    expect(b2b()).toBeDisabled()
    await pickCustomer('Meena Rao')
    await type('GSTIN for this sale', MAHARASHTRA_GSTIN.toLowerCase())
    expect(await screen.findByText('B2B (suggested from GSTIN)')).toBeInTheDocument()
    expect(await within(preview()).findByText('IGST')).toBeInTheDocument()
    expect(within(preview()).getByText(/Maharashtra \(from the buyer's GSTIN\)/)).toBeInTheDocument()
    await userEvent.click(b2b())
    expect(screen.getByText('B2C')).toBeInTheDocument()
    await click('Save invoice')
    await waitFor(() => expect(api.posts()).toHaveLength(1))
    expect(api.posts()[0]!.body).toMatchObject({ customerId: customerId(2), buyerGstin: MAHARASHTRA_GSTIN, invoiceType: 'b2c' })
  })

  it('UI-T-100: B2B without a GSTIN cannot be chosen; a chosen place of supply is sent', async () => {
    const { api } = await openWithMasala()
    await within(preview()).findByText('CGST')
    expect(b2b()).toBeDisabled()
    expect(screen.getByText('B2C (no GSTIN)')).toBeInTheDocument()
    await click('Change place of supply')
    await choose('Place of supply', 'Maharashtra (27)')
    expect(await within(preview()).findByText('IGST')).toBeInTheDocument()
    await click('Save invoice')
    await waitFor(() => expect(api.posts()).toHaveLength(1))
    expect(api.posts()[0]!.body).toMatchObject({ placeOfSupplyStateCode: '27' })
    expect(api.posts()[0]!.body).not.toHaveProperty('invoiceType')
  })

  it('UI-T-100: a credit bill without a customer is a field error', async () => {
    const { api } = await openWithMasala()
    await choose('Bill type', 'Credit')
    await click('Save invoice')
    expect(await screen.findByText('Choose a customer for this bill type (Credit).')).toBeInTheDocument()
    expect(api.posts()).toHaveLength(0)
  })

  it('UI-T-100: charges, discount % and transport details are sent', async () => {
    const { api } = await openWithMasala()
    await waitFor(() => expect(field('Rate (₹)')).toHaveValue('100'))
    await userEvent.type(field('Discount %'), '10')
    expect(field('Discount (₹)')).toHaveValue('10.00')
    await click('Add charge')
    await type('Label', 'Packing')
    await type('Amount (₹)', '20')
    await choose('GST rate', '18 %')
    await userEvent.click(screen.getByText('Transport details'))
    await type('Vehicle number', 'GJ03AB1234')
    await type('Buyer name', 'Ramesh')
    await click('Save invoice')
    await waitFor(() => expect(api.posts()).toHaveLength(1))
    expect(api.posts()[0]!.body).toMatchObject({
      walkIn: { name: 'Ramesh' },
      lines: [{ discount: 10 }],
      charges: [{ label: 'Packing', amount: 20, igstRate: 18 }],
      transport: { vehicleNumber: 'GJ03AB1234' },
    })
  })

  it('UI-T-100: a price above the MRP shows on the line before saving', async () => {
    await openWithMasala()
    await waitFor(() => expect(field('Rate (₹)')).toHaveValue('100'))
    await type('Rate (₹)', '110')
    expect(await within(lineGroup(1)).findByText('Above MRP ₹118.00')).toBeInTheDocument()
  })

  it('UI-T-100: a short line refused by the server says how much is left, on that line', async () => {
    const api = serveSales()
    server.use(http.post('*/v1/sales-invoices', () => problem(422, 'insufficient-stock', 'Not enough stock', { lineIndex: 1, itemName: 'Turmeric powder 1 kg', available: 2, requested: 3, unitCode: 'kg' })))
    await openWithMasala(api)
    await userEvent.type(search(), 'Turm{Enter}')
    await userEvent.click(await screen.findByRole('button', { name: /Turmeric powder/ }))
    await screen.findByRole('group', { name: /^Line 2/ })
    await click('Save invoice')
    expect(await within(lineGroup(2)).findByText('Only 2 left')).toBeInTheDocument()
    expect(within(lineGroup(1)).queryByText('Only 2 left')).not.toBeInTheDocument()
  })

  it('UI-T-100: a busy stock is sent again with the same key, then the invoice opens', async () => {
    const api = serveSales()
    const keys: (string | null)[] = []
    server.use(
      http.post('*/v1/sales-invoices', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        // Falls through to the mock on the second send.
        return keys.length === 1 ? problem(409, 'stock-busy', 'Busy', {}, { 'Retry-After': '1' }) : undefined
      }),
    )
    const { router } = await openWithMasala(api)
    await click('Save invoice')
    await waitFor(() => expect(router.state.location.pathname).toMatch(/^\/sales\/invoices\/0b0f/), { timeout: 10_000 })
    expect(keys).toHaveLength(2)
    expect(keys[1]).toBe(keys[0])
    expect(await screen.findByRole('heading', { level: 1, name: 'INV/2627/00001' })).toBeInTheDocument()
  })

  it('UI-T-100: after a network error the result is unknown and the retry reuses the key', async () => {
    const api = serveSales()
    const keys: (string | null)[] = []
    let down = true
    server.use(
      http.post('*/v1/sales-invoices', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        return down ? HttpResponse.error() : undefined
      }),
    )
    const { router } = await openWithMasala(api)
    await click('Save invoice')
    expect(await screen.findByText(/Not sure it was saved/, {}, { timeout: 15_000 })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'invoice list' })).toHaveAttribute('href', LIST)
    down = false
    await click('Try again')
    await waitFor(() => expect(router.state.location.pathname).toMatch(/^\/sales\/invoices\/0b0f/))
    expect(new Set(keys).size).toBe(1)
    expect(api.invoices).toHaveLength(1)
  })
})

describe('UI-T-101: SalesInvoiceView and cancel', () => {
  const saved = () => {
    const api = serveSales()
    const invoice = api.seed({ billType: 'credit', customerId: customerId(1), lines: [{ productId: productId(1), quantity: 12 }], charges: [{ label: 'Freight', amount: 50, igstRate: 18 }] })
    return { api, invoice }
  }
  const open = async (id: string) => {
    renderApp(`${LIST}/${id}`)
    await screen.findByRole('table', { name: 'Lines' })
  }
  const cancel = () => screen.findByRole('button', { name: 'Cancel invoice' })

  it('UI-T-101: shows the grouped lines, stored rates, charges, round-off and amount in words', async () => {
    const { invoice } = saved()
    await open(invoice.id)
    const table = screen.getByRole('table', { name: 'Lines' })
    expect(within(table).getByRole('rowheader', { name: /MM-JAN10/ })).toHaveTextContent(MASALA)
    expect(within(table).getByRole('rowheader', { name: /MM-JAN20/ })).toBeInTheDocument()
    expect(within(table).getByRole('rowheader', { name: 'Freight' })).toBeInTheDocument()
    expect(within(table).getAllByText('(12 %)')).toHaveLength(2)
    expect(screen.getByText('Round-off')).toBeInTheDocument()
    expect(screen.getByText(new RegExp(invoice.amountInWords!))).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Buyer' })).toHaveTextContent(MAHARASHTRA_GSTIN)
  })

  it('UI-T-101: cancelling needs a reason, then the invoice shows as cancelled', async () => {
    const { api, invoice } = saved()
    await open(invoice.id)
    await userEvent.click(await cancel())
    const dialog = await screen.findByRole('dialog')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel invoice' }))
    expect(await within(dialog).findByText('Enter a reason of at least 3 characters.')).toBeInTheDocument()
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Wrong buyer')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel invoice' }))
    expect(await screen.findByText('Reason: Wrong buyer')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Cancel invoice' })).not.toBeInTheDocument()
    expect(api.posts(`POST /v1/sales-invoices/${invoice.id}/cancel`)[0]).toMatchObject({ body: { version: 1, reason: 'Wrong buyer' }, key: expect.any(String) })
  })

  it('UI-T-101: a refused cancellation shows why', async () => {
    const { invoice } = saved()
    server.use(http.post('*/v1/sales-invoices/:id/cancel', () => problem(422, 'invoice-not-cancellable', 'Cannot cancel', { detail: 'A receipt is allocated to this invoice.' })))
    await open(invoice.id)
    await userEvent.click(await cancel())
    const dialog = await screen.findByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Wrong buyer')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel invoice' }))
    expect(await within(dialog).findByText('A receipt is allocated to this invoice.')).toBeInTheDocument()
  })

  it('UI-T-101: an invoice of an earlier day has no cancel button', async () => {
    const { invoice } = saved()
    invoice.invoiceDate = '2026-04-02'
    await open(invoice.id)
    expect(screen.queryByRole('button', { name: 'Cancel invoice' })).not.toBeInTheDocument()
  })
})

describe('UI-T-102: Customers', () => {
  const customerForm = () => screen.findByRole('form', { name: 'Customer' })
  const save = () => click('Save customer')

  it('UI-T-102: a GSTIN fills and locks the state', async () => {
    expect(gstinError(MAHARASHTRA_GSTIN)).toBeNull()
    const api = serveSales()
    renderApp('/sales/customers/new')
    await customerForm()
    await type('Name', 'Asha Traders')
    await type('GSTIN', MAHARASHTRA_GSTIN)
    const state = screen.getByRole('combobox', { name: 'State' })
    await waitFor(() => expect(state).toHaveTextContent('Maharashtra (27)'))
    expect(state).toBeDisabled()
    await save()
    await waitFor(() => expect(api.posts('POST /v1/customers')).toHaveLength(1))
    expect(api.posts('POST /v1/customers')[0]!.body).toMatchObject({ name: 'Asha Traders', gstin: MAHARASHTRA_GSTIN, stateCode: '27', shippingAddress: null })
    expect(await screen.findByRole('table', { name: 'Customers' })).toHaveTextContent('Asha Traders')
  })

  it('UI-T-102: a wrong checksum and a ship-to without state are field errors, nothing is sent', async () => {
    const api = serveSales()
    renderApp('/sales/customers/new')
    await customerForm()
    await type('Name', 'Asha Traders')
    await type('GSTIN', `${MAHARASHTRA_GSTIN.slice(0, 14)}A`)
    await userEvent.click(screen.getByRole('checkbox', { name: 'Ship to a different address' }))
    await save()
    expect(await screen.findByText('Enter a valid GSTIN.')).toBeInTheDocument()
    expect(screen.getByText('Choose the state of the shipping address.')).toBeInTheDocument()
    expect(api.posts('POST /v1/customers')).toHaveLength(0)
  })

  it('UI-T-102: the list filters by type and an existing customer is saved with its version', async () => {
    const api = serveSales()
    renderApp('/sales/customers')
    await screen.findByRole('table', { name: 'Customers' })
    await choose('Type', 'Retail')
    await waitFor(() => expect(api.posts('GET /v1/customers').at(-1)!.query.get('customerType')).toBe('retail'))
    await userEvent.click(await screen.findByRole('link', { name: 'Meena Rao' }))
    await customerForm()
    await type('Payment terms (days)', '15')
    await save()
    await waitFor(() => expect(api.posts(`PUT /v1/customers/${customerId(2)}`)).toHaveLength(1))
    expect(api.posts(`PUT /v1/customers/${customerId(2)}`)[0]!.body).toMatchObject({ paymentTermsDays: 15, active: true, version: 1 })
  })

  it('UI-T-102: quick add from the invoice form selects the new customer and saves no invoice', async () => {
    const { api } = await openWithMasala()
    await click('New customer')
    const dialog = await screen.findByRole('dialog', { name: 'New customer' })
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Kiran Foods')
    await userEvent.click(within(dialog).getByRole('combobox', { name: 'State' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Gujarat (24)' }))
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save customer' }))
    expect(await screen.findByText('Kiran Foods')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByRole('button', { name: 'Change customer' })).toBeInTheDocument()
    expect(api.posts()).toHaveLength(0)
  })

  it('UI-T-102: staff without customers:create get no New button and no quick add', async () => {
    serveSales({ grants: salesGrants(['view', 'create'], ['view']) })
    const { router } = renderApp('/sales/customers')
    await screen.findByRole('table', { name: 'Customers' })
    expect(screen.queryByRole('link', { name: 'New customer' })).not.toBeInTheDocument()
    await router.navigate(NEW)
    await formReady()
    expect(screen.getByRole('searchbox', { name: 'Customer' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'New customer' })).not.toBeInTheDocument()
  })

  it('UI-T-102: without customers:view only a walk-in buyer is offered', async () => {
    serveSales({ grants: salesGrants(['view', 'create'], []) })
    renderApp(NEW)
    await formReady()
    expect(screen.queryByRole('searchbox', { name: 'Customer' })).not.toBeInTheDocument()
    expect(screen.getByRole('group', { name: 'Walk-in buyer' })).toBeInTheDocument()
  })
})
