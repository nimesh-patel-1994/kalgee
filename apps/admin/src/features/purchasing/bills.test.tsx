import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { todayIn } from '@/shared/lib/format'
import { problem } from '@/test/handlers'
import { supplierId, suppliers } from '@/test/masters-fixtures'
import { setViewport } from '@/test/matchMedia'
import { billId, orderId, receiptId } from '@/test/purchasing-fixtures'
import { purchasingGrants, servePurchasing } from '@/test/purchasing-server'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { stockItemId } from '@/test/stock-fixtures'

const MASALA = 'Masala Mix 200 g'
const NEW = '/purchasing/bills/new'
const FROM_GRN = `${NEW}?goodsReceiptId=${receiptId(1)}`
const today = todayIn(Intl.DateTimeFormat().resolvedOptions().timeZone)

/** A receipt of 40 kg turmeric at 220 (5 % GST), not billed yet. */
function serve() {
  const api = servePurchasing()
  const order = api.add({ supplierId: supplierId(1), lines: [{ stockItemId: stockItemId(10), quantity: 40, rate: 220, igstRate: 5 }] }, { status: 'approved' })
  api.receive({ purchaseOrderId: order.id, lines: [{ purchaseOrderLineId: order.lines[0].id, quantity: 40 }] })
  return api
}

/** A saved direct bill for 10 Masala Mix at 12 % (CGST and SGST 6 %). */
const masalaBill = (api: ReturnType<typeof serve>, over: { supplierBillNumber?: string; attachmentFileId?: string } = {}) =>
  api.bill({
    supplierId: supplierId(1),
    supplierBillNumber: 'HF-77',
    billDate: today,
    roundOff: 0,
    lines: [{ stockItemId: stockItemId(1), quantity: 10, rate: 60, igstRate: 12, holding: { expiryDate: '2028-01-01' } }],
    ...over,
  })

const posts = (api: ReturnType<typeof serve>, call = 'POST /v1/purchase-bills') => api.calls.filter((c) => c.call === call)
const field = (label: string | RegExp) => screen.getByLabelText(label)
const type = async (label: string | RegExp, text: string) => {
  await userEvent.clear(field(label))
  await userEvent.type(field(label), text)
}
const choose = async (label: string | RegExp, option: string | RegExp) => {
  await userEvent.click(screen.getByRole('combobox', { name: label }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}
const save = () => userEvent.click(screen.getByRole('button', { name: 'Save bill' }))
const estimate = () => screen.getByRole('region', { name: 'Tax estimate' })
const columns = () => within(estimate()).getAllByRole('columnheader').map((cell) => cell.textContent)
const file = (name: string, bytes: number, mime = 'application/pdf') => new File([new Uint8Array(bytes)], name, { type: mime })
const formReady = () => screen.findByRole('form', { name: 'Purchase bill' })

beforeEach(() => {
  resetSession()
  setViewport(1280)
  URL.createObjectURL = vi.fn(() => 'blob:bill')
  URL.revokeObjectURL = vi.fn()
})
afterEach(() => vi.restoreAllMocks())

describe('UI-T-093: BillForm', () => {
  it('UI-T-093: a receipt prefills the lines; more than the unbilled quantity is a field error', async () => {
    const api = serve()
    renderApp(FROM_GRN)
    await formReady()
    expect(screen.getByRole('group', { name: 'Line 1: Turmeric powder' })).toBeInTheDocument()
    expect(field(/^Quantity/)).toHaveValue('40')
    expect(field(/^Rate/)).toHaveValue('220')
    expect(screen.getByRole('combobox', { name: 'Supplier' })).toHaveTextContent('Banyan Packaging Works')
    expect(screen.getByText('Stock is added from the goods receipt; this bill records price and tax.')).toBeInTheDocument()
    await type('Supplier bill number', 'B-1')
    await type(/^Quantity/, '41')
    await save()
    expect(await screen.findByText('Only 40 kg of this receipt line are not billed yet.')).toBeInTheDocument()
    expect(posts(api)).toHaveLength(0)
  })

  it('UI-T-093: choosing the receipt fills the lines; choosing none goes back to a direct bill', async () => {
    serve()
    renderApp(NEW)
    await formReady()
    await choose('Against goods receipt', /^GRN\/2627\/00001/)
    expect(await screen.findByRole('group', { name: 'Line 1: Turmeric powder' })).toBeInTheDocument()
    await choose('Against goods receipt', 'None (direct bill)')
    expect(await screen.findByRole('combobox', { name: 'Item' })).toBeInTheDocument()
    expect(screen.getByText('Each line creates a new lot or batch.')).toBeInTheDocument()
  })

  it('UI-T-093: a finished good needs an expiry date, and another state shows IGST', async () => {
    const api = serve()
    // The second supplier (Maharashtra) is inactive in the fixtures; here it may be billed directly.
    const all = suppliers().map((supplier) => ({ ...supplier, active: true }))
    server.use(http.get('*/v1/suppliers', () => HttpResponse.json({ page: 1, pageSize: 100, totalCount: all.length, hasNextPage: false, items: all })))
    renderApp(NEW)
    await formReady()
    await choose('Supplier', 'Banyan Packaging Works')
    await waitFor(() => expect(columns()).toEqual(['Part', 'Taxable', 'CGST', 'SGST', 'Total']))
    await choose('Supplier', /^Hill Farm/)
    await waitFor(() => expect(columns()).toEqual(['Part', 'Taxable', 'IGST', 'Total']))
    await choose('Item', /^Masala Mix 200 g/)
    await waitFor(() => expect(screen.getByRole('combobox', { name: 'GST rate' })).toHaveTextContent('12 %'))
    await type('Supplier bill number', 'HF-1')
    await type(/^Quantity/, '10')
    await type(/^Rate/, '60')
    await save()
    expect(await screen.findByText('Enter the expiry date.')).toBeInTheDocument()
    expect(posts(api)).toHaveLength(0)
  })

  it('UI-T-093: freight and its tax are part of the estimate; a discount above the value is refused', async () => {
    serve()
    renderApp(FROM_GRN)
    await formReady()
    await type('Freight (₹)', '100')
    await choose('GST rate on freight', '18 %')
    const freight = within(estimate()).getByRole('row', { name: /^Freight/ })
    expect(freight).toHaveTextContent('₹118.00')
    // 40 × 220 = 8800 + 5 % = 9240, and 118 of freight.
    expect(screen.getByText('Bill total with round-off: ₹9,358.00')).toBeInTheDocument()
    await type('Round-off (₹)', '-')
    await type('Discount (₹)', '9000')
    await type('Supplier bill number', 'B-1')
    await save()
    expect(await screen.findByText('The discount cannot be more than quantity × rate.')).toBeInTheDocument()
    expect(screen.getByText('Enter an amount from -0.99 to 0.99.')).toBeInTheDocument()
  })

  it('UI-T-093: after a partial bill the same receipt prefills only what is left', async () => {
    serve()
    const { router } = renderApp(FROM_GRN)
    await formReady()
    await type('Supplier bill number', 'B-1')
    await type(/^Quantity/, '15')
    await save()
    expect(await screen.findByRole('heading', { level: 1, name: 'PB/2627/00001' })).toBeInTheDocument()
    await router.navigate(FROM_GRN)
    await formReady()
    expect(field(/^Quantity/)).toHaveValue('25')
  })

  it('UI-T-093: a taken supplier bill number is said on its field', async () => {
    const api = serve()
    masalaBill(api, { supplierBillNumber: 'hf-77' })
    renderApp(FROM_GRN)
    await formReady()
    await type('Supplier bill number', 'HF-77')
    await save()
    expect(await screen.findByText('This supplier bill number is already entered for this supplier.')).toBeInTheDocument()
    expect(field('Supplier bill number')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.queryByText(/The bill was not saved/)).not.toBeInTheDocument()
  })

  it('UI-T-093: a PDF above 5 MB or an image above 2 MB is refused without a request', async () => {
    const api = serve()
    renderApp(FROM_GRN)
    await formReady()
    await userEvent.upload(field("Attach the supplier's bill"), file('scan.pdf', 6 * 1024 * 1024))
    expect(await screen.findByText('scan.pdf is larger than 5 MB.')).toBeInTheDocument()
    await userEvent.upload(field("Attach the supplier's bill"), file('photo.png', 3 * 1024 * 1024, 'image/png'))
    expect(await screen.findByText('photo.png is larger than 2 MB.')).toBeInTheDocument()
    expect(posts(api, 'POST /v1/files')).toHaveLength(0)
  })

  it('UI-T-093: an unknown result keeps the key for the retry, then the saved bill opens with its file', async () => {
    const api = serve()
    const keys: (string | null)[] = []
    server.use(
      http.post(
        '*/v1/purchase-bills',
        ({ request }) => {
          keys.push(request.headers.get('Idempotency-Key'))
          return problem(500, 'internal-error', 'Internal error')
        },
        { once: true },
      ),
    )
    const { router } = renderApp(FROM_GRN)
    await formReady()
    await userEvent.upload(field("Attach the supplier's bill"), file('scan.pdf', 100))
    expect(await screen.findByText('Attached: scan.pdf')).toBeInTheDocument()
    await type('Supplier bill number', 'B-1')
    await save()
    expect(await screen.findByText(/The result is unknown: the bill may have been saved/)).toBeInTheDocument()
    await save()
    await waitFor(() => expect(router.state.location.pathname).toBe(`/purchasing/bills/${billId(1)}`))
    expect(posts(api)[0].key).toBe(keys[0])
    expect(posts(api)[0].body).toMatchObject({ goodsReceiptId: receiptId(1), attachmentFileId: expect.any(String), lines: [{ quantity: 40, rate: 220, igstRate: 5 }] })
    expect(await screen.findByRole('button', { name: 'Download bill (PDF)' })).toBeInTheDocument()
  })
})

describe('UI-T-094: Bill list and view', () => {
  it('UI-T-094: the list shows what is owed and the Open filter asks for open bills', async () => {
    const api = serve()
    masalaBill(api)
    renderApp('/purchasing/bills')
    const table = await screen.findByRole('table', { name: 'Purchase bills' })
    expect(within(table).getByRole('link', { name: 'PB/2627/00001' })).toBeInTheDocument()
    expect(within(table).getByText('HF-77')).toBeInTheDocument()
    expect(within(table).getAllByText('₹672.00')).toHaveLength(2)
    await choose('Payment', 'Open')
    await waitFor(() => expect(api.calls.filter((c) => c.call === 'GET /v1/purchase-bills').at(-1)?.query.get('status')).toBe('open'))
  })

  it('UI-T-094: the view keeps the stored 12 % after the product changed, and downloads a PDF', async () => {
    const api = serve()
    const bill = masalaBill(api, { attachmentFileId: 'f1' })
    server.use(http.get('*/v1/products/:productId', () => HttpResponse.json({ taxType: 'taxable', rates: { igstRate: 18 } })))
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    renderApp(`/purchasing/bills/${bill.id}`)
    const table = await screen.findByRole('table', { name: 'Lines' })
    expect(within(table).getByRole('rowheader', { name: new RegExp(MASALA) })).toBeInTheDocument()
    expect(within(table).getAllByText('(6 %)')).toHaveLength(2)
    expect(within(table).queryByText('(9 %)')).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Download bill (PDF)' }))
    await waitFor(() => expect(click).toHaveBeenCalled())
  })

  it('UI-T-094: an image attachment is previewed from a blob address', async () => {
    const api = serve()
    const bill = masalaBill(api, { attachmentFileId: 'f1' })
    bill.attachment!.contentType = 'image/png'
    const { router } = renderApp(`/purchasing/bills/${bill.id}`)
    expect(await screen.findByRole('img', { name: 'Supplier bill HF-77' })).toHaveAttribute('src', 'blob:bill')
    // SEC-UI-010: the object URL is released when the view is left.
    await router.navigate('/purchasing/bills')
    await waitFor(() => expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:bill'))
  })

  it('UI-T-094: a file is attached and replaced with the version; a stale copy and a used file are refused', async () => {
    const api = serve()
    const bill = masalaBill(api)
    const puts = () => api.calls.filter((c) => c.call === `PUT /v1/purchase-bills/${bill.id}/attachment`)
    renderApp(`/purchasing/bills/${bill.id}`)
    expect(await screen.findByText('No file attached.')).toBeInTheDocument()
    await userEvent.upload(field("Attach the supplier's bill"), file('scan.pdf', 100))
    expect(await screen.findByRole('button', { name: 'Download bill (PDF)' })).toBeInTheDocument()
    expect(puts()[0].body).toMatchObject({ fileId: expect.any(String), version: 1 })

    // Someone else changes the bill: the old version is refused until it is read again.
    api.bills[0].version = 5
    await userEvent.upload(field('Replace the attached file'), file('scan-2.pdf', 100))
    expect(await screen.findByText(/Changed by someone else, reload/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(screen.queryByText(/Changed by someone else/)).not.toBeInTheDocument())
    await userEvent.upload(field('Replace the attached file'), file('scan-2.pdf', 100))
    await waitFor(() => expect(api.bills[0].version).toBe(6))
    expect(puts().at(-1)?.body).toMatchObject({ version: 5 })

    server.use(http.put('*/v1/purchase-bills/:id/attachment', () => problem(409, 'image-in-use', 'This file is already used.')))
    await userEvent.upload(field('Replace the attached file'), file('scan-3.pdf', 100))
    expect(await screen.findByText(/The file was not attached\. This file is already used\./)).toBeInTheDocument()
  })

  it('UI-T-094: the billed quantity of a part-billed receipt shows on the purchase order view and on the goods receipt view', async () => {
    const api = serve()
    const receipt = api.receipts[0]
    api.bill({
      supplierId: supplierId(1),
      supplierBillNumber: 'B-15',
      billDate: today,
      goodsReceiptId: receipt.id,
      roundOff: 0,
      lines: [{ goodsReceiptLineId: receipt.lines[0].id, quantity: 15, rate: 220, igstRate: 5 }],
    })
    const { router } = renderApp(`/purchasing/orders/${orderId(1)}`)
    const orderRow = (await screen.findByRole('rowheader', { name: 'Turmeric powder' })).closest('tr')!
    // Item, Ordered, Received, Billed, Open: 40 ordered and received, 15 billed.
    expect(within(orderRow).getAllByRole('cell').slice(0, 4).map((cell) => cell.textContent)).toEqual(['40 kg', '40', '15', '0'])
    await router.navigate(`/purchasing/receipts/${receipt.id}`)
    await screen.findByRole('heading', { level: 1, name: receipt.number })
    const receiptRow = (await screen.findByRole('rowheader', { name: 'Turmeric powder' })).closest('tr')!
    expect(within(receiptRow).getAllByRole('cell').at(-1)).toHaveTextContent('15')
    // 25 are still to bill, so the receipt offers Create bill.
    expect(screen.getByRole('link', { name: 'Create bill' })).toBeInTheDocument()
  })

  it('UI-T-094: a receipt offers Create bill only while something is unbilled and with the right', async () => {
    const api = serve()
    renderApp(`/purchasing/receipts/${receiptId(1)}`)
    expect(await screen.findByRole('link', { name: 'Create bill' })).toHaveAttribute('href', FROM_GRN)
    expect(api.orders[0].id).toBe(orderId(1))
  })

  it('UI-T-094: without the create right there is no Create bill or New bill, and the form route is refused', async () => {
    const grants = purchasingGrants()
    const api = servePurchasing({ grants })
    const bill = masalaBill(api)
    api.bills.length = 0
    grants.find((grant) => grant.module === 'purchase_bills')!.actions = ['view']
    const { router } = renderApp('/purchasing/bills')
    expect(await screen.findByText('No purchase bills yet.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'New bill' })).not.toBeInTheDocument()
    api.bills.push(bill)
    await router.navigate(`/purchasing/bills/${bill.id}`)
    expect(await screen.findByText('No file attached.')).toBeInTheDocument()
    expect(screen.queryByLabelText("Attach the supplier's bill")).not.toBeInTheDocument()
    await router.navigate(NEW)
    await waitFor(() => expect(screen.queryByRole('form', { name: 'Purchase bill' })).not.toBeInTheDocument())
    expect(api.calls.filter((c) => c.call === 'POST /v1/purchase-bills')).toHaveLength(0)
  })
})
