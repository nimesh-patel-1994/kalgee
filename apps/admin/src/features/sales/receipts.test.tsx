import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { addDays } from '@/shared/lib/format'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { customerId, MASALA_BARCODE, productId, today as todayOf } from '@/test/sales-fixtures'
import { salesGrants, serveSales } from '@/test/sales-server'
import { server } from '@/test/server'

const today = todayOf()
const LAKSHMI = 'Lakshmi Stores'
const MEENA = 'Meena Rao'

const field = (label: string | RegExp) => screen.getByLabelText(label)
const type = async (label: string | RegExp, text: string) => {
  await userEvent.clear(field(label))
  await userEvent.type(field(label), text)
}
const choose = async (label: string | RegExp, option: string | RegExp) => {
  await userEvent.click(screen.getByRole('combobox', { name: label }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}
const button = (name: string) => screen.getByRole('button', { name })
const detail = (term: string) => screen.getByText(term, { selector: 'dt' }).nextElementSibling
const outstanding = async () => (await screen.findByText('Outstanding', { selector: 'dt' })).nextElementSibling
/** The figure under a term in a card. */
const detailOf = (card: HTMLElement, term: string) => within(card).getByText(term, { selector: 'dt' }).nextElementSibling
const cells = (row: HTMLElement) => within(row).getAllByRole('cell').map((cell) => cell.textContent)

/** One invoice line of 100 + 12 % GST (inter-state for Lakshmi Stores) and a freight charge without GST that makes the total `total`. */
const invoiceOf = (total: number, buyer = customerId(1), extra: { invoiceDate?: string } = {}) => ({
  billType: 'credit' as const,
  customerId: buyer,
  lines: [{ productId: productId(1), quantity: 1 }],
  ...(total > 112 && { charges: [{ label: 'Freight', amount: total - 112, igstRate: 0 }] }),
  ...extra,
})

beforeEach(() => {
  resetSession()
  setViewport(1280)
})
afterEach(() => vi.restoreAllMocks())

const openForm = async () => userEvent.click(await screen.findByRole('button', { name: 'Record payment' }))

describe('UI-T-105: ReceiptForm', () => {
  it('UI-T-105: receiving 2,000 by UPI on an invoice of 5,000 allocates it and leaves 3,000 outstanding', async () => {
    const api = serveSales()
    const saved = api.seed(invoiceOf(5000))
    const { router } = renderApp('/sales/receipts')
    await openForm()
    await choose('Customer', LAKSHMI)
    await type(/^Amount \(₹\)/, '2000')
    await choose('Mode', 'UPI')
    await type('Amount for INV/2627/00001', '2000')
    expect(screen.getByText('Nothing left over')).toBeInTheDocument()
    await userEvent.click(button('Save payment'))
    expect(await screen.findByRole('heading', { level: 1, name: 'RCT/2627/00001' })).toBeInTheDocument()
    expect(within(await screen.findByRole('table', { name: 'Allocations' })).getByRole('link', { name: 'INV/2627/00001' })).toBeInTheDocument()
    const post = api.posts('POST /v1/customer-receipts')[0]!
    expect(post.key).toEqual(expect.any(String))
    expect(post.body).toMatchObject({ customerId: customerId(1), amount: 2000, mode: 'upi', allocations: [{ salesInvoiceId: saved.id, amount: 2000 }] })
    await router.navigate(`/sales/invoices/${saved.id}`)
    expect(await outstanding()).toHaveTextContent('₹3,000.00')
    expect(detail('Received')).toHaveTextContent('₹2,000.00')
    expect(within(screen.getByRole('table', { name: 'Receipts' })).getByRole('link', { name: 'RCT/2627/00001' })).toBeInTheDocument()
    expect(within(screen.getByRole('table', { name: 'Receipts' })).getByText('UPI')).toBeInTheDocument()
  })

  it('UI-T-105: 3,000 with no allocation stays an advance, and "Allocate oldest first" fills the oldest invoice first', async () => {
    const api = serveSales()
    api.seed(invoiceOf(1000, customerId(1), { invoiceDate: today }))
    api.seed(invoiceOf(1000, customerId(1), { invoiceDate: addDays(today, -40) }))
    renderApp('/sales/receipts')
    await openForm()
    await choose('Customer', LAKSHMI)
    await type(/^Amount \(₹\)/, '1500')
    await choose('Mode', 'Cash')
    expect(screen.getByText('Advance after saving: ₹1,500.00 (estimate)')).toBeInTheDocument()
    await userEvent.click(button('Allocate oldest first'))
    // The second invoice is the older one: it falls due first.
    expect(field('Amount for INV/2627/00002')).toHaveValue('1000')
    expect(field('Amount for INV/2627/00001')).toHaveValue('500')
    await userEvent.clear(field('Amount for INV/2627/00002'))
    await userEvent.clear(field('Amount for INV/2627/00001'))
    await type(/^Amount \(₹\)/, '3000')
    expect(screen.getByText('Advance after saving: ₹3,000.00 (estimate)')).toBeInTheDocument()
    await userEvent.click(button('Save payment'))
    expect(await screen.findByRole('heading', { level: 1, name: 'RCT/2627/00001' })).toBeInTheDocument()
    expect(detail('Advance')).toHaveTextContent('₹3,000.00')
    expect(api.posts('POST /v1/customer-receipts')[0]!.body).not.toHaveProperty('allocations')
  })

  it('UI-T-105: settling 2,000 from an advance of 3,000 leaves the invoice at 0 and 1,000 of advance', async () => {
    const api = serveSales()
    const later = api.seed(invoiceOf(2000))
    const receipt = api.receipt({ customerId: customerId(1), amount: 3000, mode: 'bank' })
    const { router } = renderApp(`/sales/receipts/${receipt.id}`)
    expect(await screen.findByRole('heading', { level: 1, name: receipt.number })).toBeInTheDocument()
    expect(detail('Advance')).toHaveTextContent('₹3,000.00')
    await screen.findByLabelText('Amount for INV/2627/00001')
    await type('Amount for INV/2627/00001', '2000')
    await userEvent.click(button('Settle invoices from advance'))
    await waitFor(() => expect(detail('Advance')).toHaveTextContent('₹1,000.00'))
    expect(within(screen.getByRole('table', { name: 'Allocations' })).getByRole('link', { name: 'INV/2627/00001' })).toBeInTheDocument()
    expect(api.posts(`POST /v1/customer-receipts/${receipt.id}/allocations`)[0]!.key).toEqual(expect.any(String))
    await router.navigate(`/sales/invoices/${later.id}`)
    expect(await outstanding()).toHaveTextContent('₹0.00')
  })

  it('UI-T-105: an allocation above what an invoice owes is a row error, also when the server refuses it', async () => {
    const api = serveSales()
    const saved = api.seed(invoiceOf(5000))
    renderApp('/sales/receipts')
    await openForm()
    await choose('Customer', LAKSHMI)
    await type(/^Amount \(₹\)/, '9000')
    await choose('Mode', 'Cash')
    await type('Amount for INV/2627/00001', '5001')
    await userEvent.click(button('Save payment'))
    expect(await screen.findByText('More than the invoice still owes (₹5,000.00).')).toBeInTheDocument()
    expect(field('Amount for INV/2627/00001')).toHaveAttribute('aria-invalid', 'true')
    expect(api.posts('POST /v1/customer-receipts')).toHaveLength(0)

    // Someone else received 3,000 meanwhile: the form still shows 5,000 until the server refuses.
    await type('Amount for INV/2627/00001', '4000')
    api.receipt({ customerId: customerId(1), amount: 3000, mode: 'cash', allocations: [{ salesInvoiceId: saved.id, amount: 3000 }] })
    await userEvent.click(button('Save payment'))
    expect(await screen.findByText('More than the invoice still owes (₹2,000.00).')).toBeInTheDocument()
    expect(screen.getByText(/The payment was not saved\. More than the invoice still owes\./)).toBeInTheDocument()
    expect(field('Amount for INV/2627/00001')).toHaveValue('4000')
  })

  it('UI-T-105: amounts that add up to more than the payment are refused on the total without a request', async () => {
    const api = serveSales()
    api.seed(invoiceOf(5000))
    renderApp('/sales/receipts')
    await openForm()
    await choose('Customer', LAKSHMI)
    await type(/^Amount \(₹\)/, '1000')
    await choose('Mode', 'Card')
    await type('Amount for INV/2627/00001', '1500')
    await userEvent.click(button('Save payment'))
    expect(await screen.findByText('The amounts add up to more than ₹1,000.00.')).toBeInTheDocument()
    expect(api.posts('POST /v1/customer-receipts')).toHaveLength(0)
  })

  it('UI-T-105: a missing customer, amount and mode are field errors', async () => {
    const api = serveSales()
    renderApp('/sales/receipts')
    await openForm()
    await userEvent.click(button('Save payment'))
    expect(await screen.findByText('Choose a customer.')).toBeInTheDocument()
    expect(screen.getByText('Enter an amount above 0 with at most 2 decimals.')).toBeInTheDocument()
    expect(screen.getByText('Choose how it was paid.')).toBeInTheDocument()
    expect(api.posts('POST /v1/customer-receipts')).toHaveLength(0)
  })

  it('UI-T-105: the form opens with the customer filled from the customer page and the invoice view', async () => {
    const api = serveSales()
    const saved = api.seed(invoiceOf(5000))
    const { router } = renderApp(`/sales/customers/${customerId(1)}`)
    await userEvent.click(await screen.findByRole('link', { name: 'Record payment' }))
    expect(await screen.findByRole('combobox', { name: 'Customer' })).toHaveTextContent(LAKSHMI)
    expect(await screen.findByLabelText('Amount for INV/2627/00001')).toBeInTheDocument()
    await router.navigate(`/sales/invoices/${saved.id}`)
    await userEvent.click(await screen.findByRole('link', { name: 'Record payment' }))
    expect(await screen.findByRole('combobox', { name: 'Customer' })).toHaveTextContent(LAKSHMI)
  })

  it('UI-T-105: after a server failure the same key is sent again for the same entries', async () => {
    const api = serveSales()
    api.seed(invoiceOf(5000))
    const keys: (string | null)[] = []
    server.use(
      http.post(
        '*/v1/customer-receipts',
        ({ request }) => {
          keys.push(request.headers.get('Idempotency-Key'))
          return problem(500, 'internal-error', 'Internal error')
        },
        { once: true },
      ),
    )
    renderApp('/sales/receipts')
    await openForm()
    await choose('Customer', LAKSHMI)
    await type(/^Amount \(₹\)/, '500')
    await choose('Mode', 'Cheque')
    await userEvent.click(button('Save payment'))
    expect(await screen.findByText(/The result is unknown: the payment may have been saved/)).toBeInTheDocument()
    await userEvent.click(button('Save payment'))
    expect(await screen.findByRole('heading', { level: 1, name: 'RCT/2627/00001' })).toBeInTheDocument()
    expect(keys[0]).toEqual(expect.any(String))
    expect(api.posts('POST /v1/customer-receipts').map((c) => c.key)).toEqual([keys[0]])
  })

  it('UI-T-105: a cash bill paid by card sends the payment mode, and the invoice view shows the automatic receipt', async () => {
    const api = serveSales()
    const { router } = renderApp('/sales/invoices/new')
    await screen.findByRole('form', { name: 'Sales invoice' })
    expect(screen.getByRole('combobox', { name: 'Paid by' })).toHaveTextContent('Cash')
    await userEvent.type(screen.getByRole('searchbox', { name: 'Scan or search product' }), `${MASALA_BARCODE}{Enter}`)
    await screen.findByRole('group', { name: 'Line 1: Masala Mix 200 g' })
    await choose('Paid by', 'Card')
    await type('Payment reference', 'SLIP-77')
    await userEvent.click(button('Save invoice'))
    expect(await screen.findByRole('heading', { level: 1, name: 'INV/2627/00001' })).toBeInTheDocument()
    expect(api.posts()[0]!.body).toMatchObject({ billType: 'cash', payment: { mode: 'card', reference: 'SLIP-77' } })
    expect(await outstanding()).toHaveTextContent('₹0.00')
    const receipts = await screen.findByRole('table', { name: 'Receipts' })
    expect(within(receipts).getByText('Card')).toBeInTheDocument()
    // Paid in full: nothing to record; its own receipt does not stop the cancellation of the day.
    expect(screen.queryByRole('link', { name: 'Record payment' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cancel invoice' })).toBeInTheDocument()
    await userEvent.click(within(receipts).getByRole('link', { name: 'RCT/2627/00001' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'RCT/2627/00001' })).toBeInTheDocument()
    expect(detail('Mode')).toHaveTextContent('Card')
    expect(detail('Cash bill')).toHaveTextContent('INV/2627/00001')
    expect(router.state.location.pathname).toMatch(/^\/sales\/receipts\//)
  })

  it('UI-T-105: a same-day cash bill can be cancelled although its own receipt paid it, and its receipt is voided', async () => {
    const api = serveSales()
    const saved = api.seed({ billType: 'cash', lines: [{ productId: productId(1), quantity: 1 }] })
    const { router } = renderApp(`/sales/invoices/${saved.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Cancel invoice' }))
    const dialog = await screen.findByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Wrong item')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel invoice' }))
    expect(await screen.findByText('Reason: Wrong item')).toBeInTheDocument()
    // Its automatic receipt stays on record as void and no longer counts.
    expect(api.receipts.map((r) => r.status)).toEqual(['void'])
    await router.navigate('/sales/receipts')
    await userEvent.click(await screen.findByRole('link', { name: 'RCT/2627/00001' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'RCT/2627/00001' })).toBeInTheDocument()
    expect(detail('Status')).toHaveTextContent('Void')
    expect(screen.queryByRole('button', { name: 'Settle invoices from advance' })).not.toBeInTheDocument()
  })

  it('UI-T-105: the list marks a void receipt and the ledger leaves it out', async () => {
    const api = serveSales()
    const saved = api.seed({ billType: 'cash', customerId: customerId(2), lines: [{ productId: productId(1), quantity: 1 }] })
    api.handle('POST', `sales-invoices/${saved.id}/cancel`, new URLSearchParams(), { reason: 'Wrong item', version: 1 }, 'k2')
    const { router } = renderApp('/sales/receipts')
    const row = await screen.findByRole('row', { name: /RCT\/2627\/00001/ })
    expect(within(row).getByText('Void')).toBeInTheDocument()
    await router.navigate(`/sales/customers/${customerId(2)}?tab=ledger`)
    const table = await screen.findByRole('table', { name: 'Customer ledger' })
    expect(within(table).getAllByRole('row')).toHaveLength(2)
    expect(screen.getByText('Closing balance', { selector: 'dt' }).nextElementSibling).toHaveTextContent('₹0.00')
  })

  it('UI-T-105: a payment set against a credit invoice is refused by the server with its reason', async () => {
    const api = serveSales()
    const saved = api.seed(invoiceOf(5000))
    api.receipt({ customerId: customerId(1), amount: 100, mode: 'cash', allocations: [{ salesInvoiceId: saved.id, amount: 100 }] })
    renderApp(`/sales/invoices/${saved.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Cancel invoice' }))
    const dialog = await screen.findByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Wrong buyer')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel invoice' }))
    expect(await within(dialog).findByText('A payment is set against it.')).toBeInTheDocument()
  })

  it('UI-T-105: a plain cash bill sends no payment, and only a cash bill asks how it is paid', async () => {
    const api = serveSales()
    renderApp('/sales/invoices/new')
    await screen.findByRole('form', { name: 'Sales invoice' })
    await userEvent.type(screen.getByRole('searchbox', { name: 'Scan or search product' }), `${MASALA_BARCODE}{Enter}`)
    await screen.findByRole('group', { name: 'Line 1: Masala Mix 200 g' })
    await userEvent.click(button('Save invoice'))
    expect(await screen.findByRole('heading', { level: 1, name: 'INV/2627/00001' })).toBeInTheDocument()
    expect(api.posts()[0]!.body).not.toHaveProperty('payment')
    expect(api.receipts[0]).toMatchObject({ mode: 'cash', salesInvoiceId: api.invoices[0]!.id })
  })

  it('UI-T-105: a credit bill does not ask how it is paid', async () => {
    serveSales()
    renderApp('/sales/invoices/new')
    await screen.findByRole('form', { name: 'Sales invoice' })
    await choose('Bill type', 'Credit')
    expect(screen.queryByRole('combobox', { name: 'Paid by' })).not.toBeInTheDocument()
  })

  it('UI-T-105: without the create right there is no Record payment, and the list still opens', async () => {
    const grants = salesGrants()
    const api = serveSales({ grants })
    api.receipt({ customerId: customerId(1), amount: 100, mode: 'cash' })
    grants.find((g) => g.module === 'customer_receipts')!.actions = ['view']
    const saved = api.seed(invoiceOf(5000))
    const { router } = renderApp('/sales/receipts')
    expect(await screen.findByRole('link', { name: 'RCT/2627/00001' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Record payment' })).not.toBeInTheDocument()
    await router.navigate(`/sales/invoices/${saved.id}`)
    await screen.findByRole('table', { name: 'Lines' })
    expect(screen.queryByRole('link', { name: 'Record payment' })).not.toBeInTheDocument()
  })
})

describe('UI-T-106: Ledger, ageing, turnover, synced times', () => {
  it('UI-T-106: the ledger shows the opening balance, a cancelled invoice and the rows with the running balance', async () => {
    const api = serveSales()
    api.seed(invoiceOf(112, customerId(1), { invoiceDate: addDays(today, -60) }))
    const main = api.seed(invoiceOf(5000, customerId(1), { invoiceDate: addDays(today, -5) }))
    const receipt = api.receipt({ customerId: customerId(1), amount: 2000, mode: 'upi', receivedOn: addDays(today, -3) })
    const wrong = api.seed(invoiceOf(300))
    api.handle('POST', `sales-invoices/${wrong.id}/cancel`, new URLSearchParams(), { reason: 'Wrong buyer', version: 1 }, 'k1')
    renderApp(`/sales/customers/${customerId(1)}?tab=ledger`)
    const table = await screen.findByRole('table', { name: 'Customer ledger' })
    expect(screen.getByText('Opening balance', { selector: 'dt' }).nextElementSibling).toHaveTextContent('₹112.00')
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows).toHaveLength(3)
    // 112 + 5,000 invoice; 2,000 received by UPI leaves 3,112 (AC 1 of the batch: the receipt is shown by mode); the cancelled invoice adds nothing.
    expect(rows.map((row) => cells(row).at(-1))).toEqual(['₹5,112.00', '₹3,112.00', '₹3,112.00'])
    expect(cells(rows[1]!)).toEqual([expect.any(String), 'Receipt', receipt.number, 'UPI', '', '₹2,000.00', '₹3,112.00'])
    expect(within(rows[2]!).getByText('Cancelled')).toBeInTheDocument()
    expect(screen.getByText('Closing balance', { selector: 'dt' }).nextElementSibling).toHaveTextContent('₹3,112.00')
    expect(within(table).getByRole('link', { name: main.number })).toHaveAttribute('href', `/sales/invoices/${main.id}`)
    expect(within(table).getByRole('link', { name: receipt.number })).toHaveAttribute('href', `/sales/receipts/${receipt.id}`)
    // The first request asks for the default 30 days.
    const first = api.calls.find((c) => c.call === `GET /v1/customers/${customerId(1)}/ledger`)!
    expect(first.query.get('fromDate')).toBe(addDays(today, -30))
  })

  it('UI-T-106: a ledger of an empty range says so, and the Details tab still has the form', async () => {
    serveSales()
    renderApp(`/sales/customers/${customerId(2)}`)
    expect(await screen.findByRole('tab', { name: 'Details' })).toHaveAttribute('aria-selected', 'true')
    await userEvent.click(screen.getByRole('tab', { name: 'Ledger' }))
    expect(await screen.findByText('No invoices, payments or credit notes in this range.')).toBeInTheDocument()
    expect(screen.getByText('Closing balance', { selector: 'dt' }).nextElementSibling).toHaveTextContent('₹0.00')
  })

  it('UI-T-106: a range of 367 days is refused with a message and no request', async () => {
    const api = serveSales()
    renderApp(`/sales/customers/${customerId(1)}?tab=ledger`)
    await screen.findByText('Opening balance', { selector: 'dt' })
    const before = api.calls.length
    fireEvent.change(field('From'), { target: { value: addDays(today, -366) } })
    expect(await screen.findByText('Choose a range of at most 366 days.')).toBeInTheDocument()
    expect(api.calls).toHaveLength(before)
    fireEvent.change(field('From'), { target: { value: addDays(today, -365) } })
    await screen.findByText('Opening balance', { selector: 'dt' })
  })

  it('UI-T-106: without the receipts right there is no Ledger tab', async () => {
    serveSales({ grants: salesGrants(undefined, undefined, []) })
    renderApp(`/sales/customers/${customerId(1)}`)
    expect(await screen.findByRole('heading', { level: 1, name: LAKSHMI })).toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: 'Ledger' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Record payment' })).not.toBeInTheDocument()
  })

  it('UI-T-106: invoices overdue by 10 and 45 days fall into 1 to 30 and 31 to 60, with a totals row', async () => {
    const api = serveSales()
    api.seed(invoiceOf(112, customerId(2), { invoiceDate: addDays(today, -10) }))
    api.seed(invoiceOf(112, customerId(2), { invoiceDate: addDays(today, -45) }))
    api.receipt({ customerId: customerId(2), amount: 50, mode: 'cash' })
    renderApp('/sales/ageing')
    const table = await screen.findByRole('table', { name: 'Receivable ageing' })
    const row = within(table).getByRole('row', { name: new RegExp(MEENA) })
    // 112 in 1 to 30 days, 112 in 31 to 60, 50 of unallocated credit: net 174.
    expect(cells(row)).toEqual([MEENA, '₹0.00', '₹112.00', '₹112.00', '₹0.00', '₹0.00', '₹50.00', '₹174.00'])
    expect(within(row).getByRole('link', { name: MEENA })).toHaveAttribute('href', `/sales/customers/${customerId(2)}?tab=ledger`)
    expect(within(screen.getByRole('table', { name: 'Totals of all customers' })).getByRole('row', { name: /^Totals/ })).toHaveTextContent('₹174.00')
    fireEvent.change(field('As of'), { target: { value: addDays(today, 60) } })
    await waitFor(() => expect(api.calls.filter((c) => c.call === 'GET /v1/receivables/ageing').at(-1)?.query.get('asOf')).toBe(addDays(today, 60)))
    // 60 days later the invoices are 70 days late (61 to 90) and 105 days late (over 90).
    await waitFor(() => expect(cells(within(screen.getByRole('table', { name: 'Receivable ageing' })).getByRole('row', { name: new RegExp(MEENA) }))).toEqual([MEENA, '₹0.00', '₹0.00', '₹0.00', '₹112.00', '₹112.00', '₹50.00', '₹174.00']))
  })

  it('UI-T-106: with nothing owed the ageing says so', async () => {
    serveSales()
    renderApp('/sales/ageing')
    expect(await screen.findByText('No customer owes anything on this date.')).toBeInTheDocument()
  })

  it('UI-T-106: the list shows turnover as B2B, B2C and total, with the months on request', async () => {
    const api = serveSales()
    api.seed({ billType: 'credit', customerId: customerId(1), lines: [{ productId: productId(1), quantity: 1 }] })
    api.seed({ billType: 'cash', lines: [{ productId: productId(1), quantity: 2 }] })
    renderApp('/sales/invoices')
    const card = await screen.findByRole('region', { name: 'Turnover' })
    expect(within(card).getByText('Turnover this financial year (without GST)')).toBeInTheDocument()
    await waitFor(() => expect(detailOf(card, 'B2B')).toHaveTextContent('₹100.00'))
    expect(detailOf(card, 'B2C')).toHaveTextContent('₹200.00')
    expect(detailOf(card, 'Total')).toHaveTextContent('₹300.00')
    const toggle = within(card).getByRole('button', { name: 'Show months' })
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    await userEvent.click(toggle)
    const months = within(card).getByRole('table', { name: 'Turnover by month' })
    expect(within(months).getAllByRole('row')).toHaveLength(2)
    expect(within(months).getAllByRole('cell').map((cell) => cell.textContent)).toEqual(['₹100.00', '₹200.00', '₹300.00'])
    expect(within(card).getByRole('button', { name: 'Hide months' })).toHaveAttribute('aria-expanded', 'true')
  })

  it('UI-T-106: a turnover that cannot be read is said in the card and the list still opens', async () => {
    const api = serveSales()
    api.seed({ billType: 'cash', lines: [{ productId: productId(1), quantity: 1 }] })
    server.use(http.get('*/v1/sales/turnover', () => problem(500, 'internal-error', 'Internal error')))
    renderApp('/sales/invoices')
    expect(await screen.findByText(/The turnover could not be loaded/)).toBeInTheDocument()
    expect(await screen.findByRole('table', { name: 'Sales invoices' })).toBeInTheDocument()
  })

  it('UI-T-106: the invoice list shows what is outstanding and filters open and paid invoices', async () => {
    const api = serveSales()
    api.seed(invoiceOf(5000))
    api.seed(invoiceOf(2000))
    api.receipt({ customerId: customerId(1), amount: 2000, mode: 'cash', allocations: [{ salesInvoiceId: api.invoices[1]!.id, amount: 2000 }] })
    renderApp('/sales/invoices')
    const table = await screen.findByRole('table', { name: 'Sales invoices' })
    expect(within(table).getByRole('columnheader', { name: 'Outstanding' })).toBeInTheDocument()
    const rows = () => within(screen.getByRole('table', { name: 'Sales invoices' })).getAllByRole('row').slice(1)
    expect(rows().map((row) => cells(row)[7])).toEqual(['₹0.00', '₹5,000.00'])
    await choose('Status', 'Open')
    await waitFor(() => expect(rows()).toHaveLength(1))
    expect(api.calls.filter((c) => c.call === 'GET /v1/sales-invoices').at(-1)?.query.get('status')).toBe('open')
    await choose('Status', 'Paid')
    await waitFor(() => expect(rows().map((row) => cells(row)[7])).toEqual(['₹0.00']))
    expect(api.calls.filter((c) => c.call === 'GET /v1/sales-invoices').at(-1)?.query.get('status')).toBe('paid')
  })

  it('UI-T-106: the customer list shows each balance', async () => {
    const api = serveSales()
    api.seed(invoiceOf(5000))
    api.receipt({ customerId: customerId(1), amount: 2000, mode: 'cash' })
    renderApp('/sales/customers')
    const table = await screen.findByRole('table', { name: 'Customers' })
    expect(within(table).getByRole('columnheader', { name: 'Balance' })).toBeInTheDocument()
    expect(within(within(table).getByRole('row', { name: new RegExp(LAKSHMI) })).getAllByRole('cell').map((cell) => cell.textContent)).toContain('₹3,000.00')
  })

  it('UI-T-106: a synced invoice shows the device time and the time of the sync, a web invoice only its creation', async () => {
    const api = serveSales()
    const synced = api.seed({ billType: 'cash', lines: [{ productId: productId(1), quantity: 1 }] })
    Object.assign(synced, { source: 'sync', provisionalNumber: 'DEV-0007', deviceCreatedAt: '2026-12-18T10:30:00.000Z', createdAt: '2026-12-18T11:00:00.000Z' })
    const web = api.seed({ billType: 'cash', lines: [{ productId: productId(1), quantity: 1 }] })
    const { router } = renderApp(`/sales/invoices/${synced.id}`)
    await screen.findByRole('table', { name: 'Lines' })
    expect(detail('Created on device')).toHaveTextContent(/18 Dec 2026.*\(device reference DEV-0007\)/)
    expect(detail('Synced')).toHaveTextContent('18 Dec 2026')
    expect(detail('Created on device')?.textContent).not.toEqual(detail('Synced')?.textContent)
    expect(screen.queryByText('Created', { selector: 'dt' })).not.toBeInTheDocument()
    await router.navigate(`/sales/invoices/${web.id}`)
    expect(await screen.findByText('Created', { selector: 'dt' })).toBeInTheDocument()
    expect(screen.queryByText('Synced', { selector: 'dt' })).not.toBeInTheDocument()
    expect(screen.queryByText('Created on device', { selector: 'dt' })).not.toBeInTheDocument()
  })
})
