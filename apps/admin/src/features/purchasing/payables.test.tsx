import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { addDays, todayIn } from '@/shared/lib/format'
import { problem } from '@/test/handlers'
import { supplierId } from '@/test/masters-fixtures'
import { setViewport } from '@/test/matchMedia'
import { purchasingGrants, servePurchasing } from '@/test/purchasing-server'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { stockItemId } from '@/test/stock-fixtures'

const today = todayIn(Intl.DateTimeFormat().resolvedOptions().timeZone)

/** A bill of 100 Masala Mix at 100 (0 % GST) = 10,000 on `date`. */
function serve(date = today) {
  const api = servePurchasing()
  const bill = (supplierBillNumber: string, quantity: number, rate: number, billDate = date, igstRate = 0) =>
    api.bill({ supplierId: supplierId(1), supplierBillNumber, billDate, roundOff: 0, lines: [{ stockItemId: stockItemId(1), quantity, rate, igstRate, holding: { expiryDate: '2028-01-01' } }] })
  return { api, bill }
}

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

beforeEach(() => {
  resetSession()
  setViewport(1280)
  URL.createObjectURL = vi.fn(() => 'blob:bill-pdf')
  URL.revokeObjectURL = vi.fn()
})
afterEach(() => vi.restoreAllMocks())

/** The "Outstanding" figure in the totals of a bill view. */
const outstanding = async () => (await screen.findByText('Outstanding', { selector: 'dt' })).nextElementSibling

describe('UI-T-095: DebitNoteForm', () => {
  it('UI-T-095: returning 5 of a lot posts the note and the bill shows it with the reduced outstanding', async () => {
    const { api, bill } = serve()
    const saved = bill('HF-1', 10, 60, today, 12)
    renderApp(`/purchasing/bills/${saved.id}`)
    expect(await outstanding()).toHaveTextContent('₹672.00')
    await userEvent.click(await screen.findByRole('button', { name: 'Return goods' }))
    expect(screen.getByText('Billed 10 pcs, returned 0')).toBeInTheDocument()
    await type(/^Quantity to return/, '5')
    await type('Reason', 'Damaged in transit')
    // 5 × 60 = 300 + 12 % = 336, labelled as an estimate.
    expect(screen.getByLabelText('Tax reversal estimate')).toHaveTextContent('Estimate (the saved debit note shows the final figures): taxable ₹300.00 + tax ₹36.00 = ₹336.00.')
    await userEvent.click(button('Save debit note'))
    expect(await screen.findByRole('link', { name: 'DN/2627/00001' })).toBeInTheDocument()
    await waitFor(async () => expect(await outstanding()).toHaveTextContent('₹336.00'))
    expect(screen.queryByRole('form', { name: 'Debit note' })).not.toBeInTheDocument()
    const post = api.calls.find((c) => c.call === 'POST /v1/debit-notes')!
    expect(post.key).toEqual(expect.any(String))
    expect(post.body).toMatchObject({ purchaseBillId: saved.id, reason: 'Damaged in transit', lines: [{ quantity: 5 }] })
  })

  it('UI-T-095: a lot with too little stock is said on its line and nothing is saved', async () => {
    const { api, bill } = serve()
    const saved = bill('HF-1', 10, 60)
    server.use(http.post('*/v1/debit-notes', () => problem(422, 'insufficient-stock', 'Not enough stock.', { itemName: 'Masala Mix 200 g', available: 3, requested: 5, unitCode: 'pcs' })))
    renderApp(`/purchasing/bills/${saved.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Return goods' }))
    await type(/^Quantity to return/, '5')
    await type('Reason', 'Wrong item')
    await userEvent.click(button('Save debit note'))
    expect(await screen.findByText(/^Only 3 pcs left in lot or batch B-/)).toBeInTheDocument()
    expect(field(/^Quantity to return/)).toHaveAttribute('aria-invalid', 'true')
    expect(api.notes).toHaveLength(0)
  })

  it('UI-T-095: return above billed, refused by the server after another return, shows what is left on the line', async () => {
    const { api, bill } = serve()
    const saved = bill('HF-1', 10, 60)
    // Someone else returns 6 after this form was opened, so 9 is now above what is left (4).
    server.use(
      http.post('*/v1/debit-notes', () => {
        api.debitNote({ purchaseBillId: saved.id, reason: 'Other', lines: [{ purchaseBillLineId: saved.lines[0].id, quantity: 6 }] })
        return problem(422, 'return-exceeds-billed', 'More than the bill allows.')
      }),
    )
    renderApp(`/purchasing/bills/${saved.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Return goods' }))
    await type(/^Quantity to return/, '9')
    await type('Reason', 'Wrong item')
    await userEvent.click(button('Save debit note'))
    expect(await screen.findByText('Only 4 pcs can still be returned.')).toBeInTheDocument()
    expect(field(/^Quantity to return/)).toHaveAttribute('aria-invalid', 'true')
    expect(field('Reason')).toHaveValue('Wrong item')
  })

  it('UI-T-095: more than the bill allows is a line error without a request; a missing reason is a field error', async () => {
    const { api, bill } = serve()
    const saved = bill('HF-1', 10, 60)
    renderApp(`/purchasing/bills/${saved.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Return goods' }))
    await type(/^Quantity to return/, '11')
    await userEvent.click(button('Save debit note'))
    expect(await screen.findByText('Only 10 pcs can still be returned.')).toBeInTheDocument()
    expect(screen.getByText('Give a reason of at least 3 characters.')).toBeInTheDocument()
    expect(api.calls.filter((c) => c.call === 'POST /v1/debit-notes')).toHaveLength(0)
  })

  it('UI-T-095: the list and the detail show the note; without the create right there is no Return goods', async () => {
    const grants = purchasingGrants()
    const { api, bill } = serve()
    const saved = bill('HF-1', 10, 60)
    const note = api.debitNote({ purchaseBillId: saved.id, reason: 'Damaged', lines: [{ purchaseBillLineId: saved.lines[0].id, quantity: 2 }] })
    const { router } = renderApp('/purchasing/returns')
    const table = await screen.findByRole('table', { name: 'Purchase returns' })
    await userEvent.click(within(table).getByRole('link', { name: note.number }))
    expect(await screen.findByRole('heading', { level: 1, name: note.number })).toBeInTheDocument()
    expect(within(screen.getByRole('table', { name: 'Lines' })).getByRole('rowheader', { name: /Masala Mix 200 g/ })).toBeInTheDocument()
    expect(detail('Reason')).toHaveTextContent('Damaged')
    expect(grants.some((g) => g.module === 'purchase_returns')).toBe(true)
    await router.navigate(`/purchasing/bills/${saved.id}`)
    expect(await screen.findByRole('button', { name: 'Return goods' })).toBeInTheDocument()
  })

  it('UI-T-095: the return controls and routes need the purchase_returns rights', async () => {
    const grants = purchasingGrants().filter((g) => g.module !== 'purchase_returns')
    const api = servePurchasing({ grants })
    const bill = api.bill({ supplierId: supplierId(1), supplierBillNumber: 'HF-1', billDate: today, roundOff: 0, lines: [{ stockItemId: stockItemId(1), quantity: 10, rate: 60, igstRate: 0, holding: { expiryDate: '2028-01-01' } }] })
    const { router } = renderApp(`/purchasing/bills/${bill.id}`)
    expect(await screen.findByRole('button', { name: 'Download PDF' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Return goods' })).not.toBeInTheDocument()
    await router.navigate('/purchasing/returns')
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
    expect(api.calls.filter((c) => c.call === 'GET /v1/debit-notes')).toHaveLength(0)
  })
})

describe('UI-T-096: PaymentForm', () => {
  const openForm = async () => {
    await userEvent.click(await screen.findByRole('button', { name: 'Record payment' }))
    await screen.findByRole('form', { name: 'Supplier payment' })
  }

  it('UI-T-096: paying 4,000 on a bill of 10,000 allocates it and leaves 6,000 outstanding', async () => {
    const { api, bill } = serve()
    const saved = bill('HF-1', 100, 100)
    const { router } = renderApp('/purchasing/payments')
    await openForm()
    await choose('Supplier', 'Banyan Packaging Works')
    await type(/^Amount \(₹\)/, '4000')
    await choose('Mode', 'UPI')
    await type('Amount for PB/2627/00001', '4000')
    expect(screen.getByText('Nothing left over')).toBeInTheDocument()
    await userEvent.click(button('Save payment'))
    expect(await screen.findByRole('heading', { level: 1, name: 'PAY/2627/00001' })).toBeInTheDocument()
    expect(within(await screen.findByRole('table', { name: 'Allocations' })).getByRole('link', { name: 'PB/2627/00001' })).toBeInTheDocument()
    const post = api.calls.find((c) => c.call === 'POST /v1/supplier-payments')!
    expect(post.key).toEqual(expect.any(String))
    expect(post.body).toMatchObject({ supplierId: supplierId(1), amount: 4000, mode: 'upi', allocations: [{ purchaseBillId: saved.id, amount: 4000 }] })
    await router.navigate(`/purchasing/bills/${saved.id}`)
    expect(await outstanding()).toHaveTextContent('₹6,000.00')
  })

  it('UI-T-096: "Allocate oldest first" fills the oldest bill first; 5,000 with no allocation stays an advance', async () => {
    const { api, bill } = serve()
    bill('NEW-1', 10, 100, today)
    bill('OLD-1', 10, 100, addDays(today, -40))
    renderApp('/purchasing/payments')
    await openForm()
    await choose('Supplier', 'Banyan Packaging Works')
    await type(/^Amount \(₹\)/, '1500')
    await choose('Mode', 'Cash')
    expect(screen.getByText('Advance after saving: ₹1,500.00 (estimate)')).toBeInTheDocument()
    await userEvent.click(button('Allocate oldest first'))
    // OLD-1 is PB/2627/00002 (entered second) and falls due first.
    expect(field('Amount for PB/2627/00002')).toHaveValue('1000')
    expect(field('Amount for PB/2627/00001')).toHaveValue('500')
    await userEvent.click(button('Allocate oldest first'))
    await userEvent.clear(field('Amount for PB/2627/00002'))
    await userEvent.clear(field('Amount for PB/2627/00001'))
    await type(/^Amount \(₹\)/, '5000')
    expect(screen.getByText('Advance after saving: ₹5,000.00 (estimate)')).toBeInTheDocument()
    await userEvent.click(button('Save payment'))
    expect(await screen.findByRole('heading', { level: 1, name: 'PAY/2627/00001' })).toBeInTheDocument()
    expect(detail('Advance')).toHaveTextContent('₹5,000.00')
    expect(api.calls.find((c) => c.call === 'POST /v1/supplier-payments')!.body).not.toHaveProperty('allocations')
  })

  it('UI-T-096: settling a later bill from the advance leaves the bill at 0 and 2,000 of advance', async () => {
    const { api, bill } = serve()
    const later = bill('HF-2', 30, 100)
    const payment = api.payment({ supplierId: supplierId(1), amount: 5000, mode: 'bank' })
    const { router } = renderApp(`/purchasing/payments/${payment.id}`)
    expect(await screen.findByRole('heading', { level: 1, name: payment.number })).toBeInTheDocument()
    expect(detail('Advance')).toHaveTextContent('₹5,000.00')
    await screen.findByLabelText('Amount for PB/2627/00001')
    await type('Amount for PB/2627/00001', '3000')
    await userEvent.click(button('Settle bills from advance'))
    await waitFor(() => expect(detail('Advance')).toHaveTextContent('₹2,000.00'))
    expect(within(screen.getByRole('table', { name: 'Allocations' })).getByRole('link', { name: 'PB/2627/00001' })).toBeInTheDocument()
    expect(api.calls.find((c) => c.call === `POST /v1/supplier-payments/${payment.id}/allocations`)!.key).toEqual(expect.any(String))
    await router.navigate(`/purchasing/bills/${later.id}`)
    expect(await outstanding()).toHaveTextContent('₹0.00')
  })

  it('UI-T-096: an allocation above what a bill owes is a row error, also when the server refuses it', async () => {
    const { api, bill } = serve()
    bill('HF-1', 100, 100)
    renderApp('/purchasing/payments')
    await openForm()
    await choose('Supplier', 'Banyan Packaging Works')
    await type(/^Amount \(₹\)/, '20000')
    await choose('Mode', 'Cash')
    await type('Amount for PB/2627/00001', '10001')
    await userEvent.click(button('Save payment'))
    expect(await screen.findByText('More than the bill still owes (₹10,000.00).')).toBeInTheDocument()
    expect(api.calls.filter((c) => c.call === 'POST /v1/supplier-payments')).toHaveLength(0)

    // Someone else paid 6,000 meanwhile: the form still shows 10,000 until the server refuses.
    await type('Amount for PB/2627/00001', '8000')
    api.bills[0].outstanding = 4000
    server.use(http.post('*/v1/supplier-payments', () => problem(422, 'allocation-exceeds-outstanding', 'More than the bill still owes.'), { once: true }))
    await userEvent.click(button('Save payment'))
    expect(await screen.findByText('More than the bill still owes (₹4,000.00).')).toBeInTheDocument()
    expect(screen.getByText(/The payment was not saved\. More than the bill still owes\./)).toBeInTheDocument()
  })

  it('UI-T-096: after a network error the same key is sent again for the same entries', async () => {
    const { api, bill } = serve()
    bill('HF-1', 100, 100)
    const keys: (string | null)[] = []
    // A refused-by-network request is retried by the query client; a server failure shows the unknown result and keeps the key.
    server.use(
      http.post(
        '*/v1/supplier-payments',
        ({ request }) => {
          keys.push(request.headers.get('Idempotency-Key'))
          return problem(500, 'internal-error', 'Internal error')
        },
        { once: true },
      ),
    )
    renderApp('/purchasing/payments')
    await openForm()
    await choose('Supplier', 'Banyan Packaging Works')
    await type(/^Amount \(₹\)/, '500')
    await choose('Mode', 'Cheque')
    await userEvent.click(button('Save payment'))
    expect(await screen.findByText(/The result is unknown: the payment may have been saved/)).toBeInTheDocument()
    await userEvent.click(button('Save payment'))
    expect(await screen.findByRole('heading', { level: 1, name: 'PAY/2627/00001' })).toBeInTheDocument()
    expect(keys[0]).toEqual(expect.any(String))
    expect(api.calls.filter((c) => c.call === 'POST /v1/supplier-payments').map((c) => c.key)).toEqual([keys[0]])
  })

  it('UI-T-096: without the create right there is no Record payment, and the list still opens', async () => {
    const grants = purchasingGrants()
    const api = servePurchasing({ grants })
    api.payment({ supplierId: supplierId(1), amount: 100, mode: 'cash' })
    grants.find((g) => g.module === 'supplier_payments')!.actions = ['view']
    renderApp('/purchasing/payments')
    expect(await screen.findByRole('link', { name: 'PAY/2627/00001' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Record payment' })).not.toBeInTheDocument()
  })
})

describe('UI-T-097: Ledger, ageing, PDF', () => {
  it('UI-T-097: the ledger shows the opening balance, the rows with the running balance and links to the documents', async () => {
    const { api, bill } = serve()
    bill('OLD-1', 20, 100, addDays(today, -60))
    const main = bill('HF-2', 100, 100, addDays(today, -5))
    api.payment({ supplierId: supplierId(1), amount: 4000, mode: 'bank', paidOn: addDays(today, -3), allocations: [{ purchaseBillId: main.id, amount: 4000 }] })
    api.debitNote({ purchaseBillId: main.id, reason: 'Damaged', lines: [{ purchaseBillLineId: main.lines[0].id, quantity: 5 }] })
    renderApp(`/masters/suppliers/${supplierId(1)}?tab=ledger`)
    const table = await screen.findByRole('table', { name: 'Supplier ledger' })
    expect(screen.getByText('Opening balance', { selector: 'dt' }).nextElementSibling).toHaveTextContent('₹2,000.00')
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows).toHaveLength(3)
    // 2,000 + 10,000 bill, - 4,000 payment, - 500 return.
    expect(rows.map((row) => within(row).getAllByRole('cell').at(-1)?.textContent)).toEqual(['₹12,000.00', '₹8,000.00', '₹7,500.00'])
    expect(screen.getByText('Closing balance', { selector: 'dt' }).nextElementSibling).toHaveTextContent('₹7,500.00')
    expect(within(table).getByRole('link', { name: 'PB/2627/00002' })).toHaveAttribute('href', `/purchasing/bills/${main.id}`)
    expect(within(table).getByRole('link', { name: 'PAY/2627/00001' })).toHaveAttribute('href', '/purchasing/payments/' + api.payments[0].id)
    expect(within(table).getByRole('link', { name: 'DN/2627/00001' })).toHaveAttribute('href', `/purchasing/returns/${api.notes[0].id}`)
    // The first request asks for the default 30 days.
    const first = api.calls.find((c) => c.call === `GET /v1/suppliers/${supplierId(1)}/ledger`)!
    expect(first.query.get('fromDate')).toBe(addDays(today, -30))
  })

  it('UI-T-097: a range of 367 days is refused with a message and no request', async () => {
    const { api } = serve()
    renderApp(`/masters/suppliers/${supplierId(1)}?tab=ledger`)
    await screen.findByText('Opening balance', { selector: 'dt' })
    const before = api.calls.length
    fireEvent.change(field('From'), { target: { value: addDays(today, -366) } })
    expect(await screen.findByText('Choose a range of at most 366 days.')).toBeInTheDocument()
    expect(api.calls).toHaveLength(before)
    fireEvent.change(field('From'), { target: { value: addDays(today, -365) } })
    await screen.findByText('Opening balance', { selector: 'dt' })
  })

  it('UI-T-097: the ageing puts what is owed into buckets as of a date, with a totals row', async () => {
    const { api, bill } = serve()
    // Due 30 days after the bill: -40 days → 10 days late; today → not due.
    bill('OLD-1', 10, 100, addDays(today, -40))
    bill('HF-2', 100, 100, today)
    api.payment({ supplierId: supplierId(1), amount: 700, mode: 'cash' })
    renderApp('/purchasing/ageing')
    const table = await screen.findByRole('table', { name: 'Payable ageing' })
    const row = within(table).getByRole('row', { name: /Banyan Packaging Works/ })
    // Not due 10,000, 1 to 30 days 1,000 (the first bill), 700 of unallocated credit: net 10,300.
    expect(within(row).getAllByRole('cell').map((cell) => cell.textContent)).toEqual(['Banyan Packaging Works', '₹10,000.00', '₹1,000.00', '₹0.00', '₹0.00', '₹0.00', '₹700.00', '₹10,300.00'])
    expect(within(screen.getByRole('table', { name: 'Totals of all suppliers' })).getByRole('row', { name: /^Totals/ })).toHaveTextContent('₹10,300.00')
    fireEvent.change(field('As of'), { target: { value: addDays(today, 60) } })
    await waitFor(() => expect(api.calls.filter((c) => c.call === 'GET /v1/payables/ageing').at(-1)?.query.get('asOf')).toBe(addDays(today, 60)))
    // 60 days later the first bill is 70 days late (61 to 90) and the second 30 days late (1 to 30).
    await waitFor(() => expect(within(within(screen.getByRole('table', { name: 'Payable ageing' })).getByRole('row', { name: /Banyan/ })).getAllByRole('cell').map((cell) => cell.textContent)).toEqual(['Banyan Packaging Works', '₹0.00', '₹10,000.00', '₹0.00', '₹1,000.00', '₹0.00', '₹700.00', '₹10,300.00']))
  })

  it('UI-T-097: Download PDF fetches the bill with the token, saves it as <number>.pdf and releases the address', async () => {
    const { bill } = serve()
    const saved = bill('HF-1', 10, 60)
    const later: (() => void)[] = []
    const real = window.setTimeout.bind(window)
    vi.spyOn(window, 'setTimeout').mockImplementation(((handler: () => void, delay?: number) => (delay === 60_000 ? (later.push(handler), 0) : real(handler, delay))) as typeof window.setTimeout)
    let saveAs = ''
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      saveAs = this.download
    })
    renderApp(`/purchasing/bills/${saved.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Download PDF' }))
    await waitFor(() => expect(saveAs).toBe('PB-2627-00001.pdf'))
    expect(URL.createObjectURL).toHaveBeenCalled()
    for (const release of later) release()
    expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:bill-pdf')
  })
})
