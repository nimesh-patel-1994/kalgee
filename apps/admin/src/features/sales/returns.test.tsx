import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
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
const MASALA_BATCH_1 = '0b0f6f5e-1f3a-4a57-9a51-3d1f6f730001'
const MASALA_BATCH_2 = '0b0f6f5e-1f3a-4a57-9a51-3d1f6f730002'
const noQuery = new URLSearchParams()

type Api = ReturnType<typeof serveSales>

const field = (label: string | RegExp) => screen.getByLabelText(label)
const type = async (label: string | RegExp, text: string) => {
  await userEvent.clear(field(label))
  await userEvent.type(field(label), text)
}
const button = (name: string | RegExp) => screen.getByRole('button', { name })
const detail = (term: string) => screen.getByText(term, { selector: 'dt' }).nextElementSibling
const cells = (row: HTMLElement) =>
  within(row)
    .getAllByRole('cell')
    .map((cell) => cell.textContent)
const heading = (name: string) => screen.findByRole('heading', { level: 1, name })

/** A credit invoice of 5 Masala Mix to Lakshmi Stores (B2B, IGST 12 %): 500 + 60 = 560. */
const b2b = {
  billType: 'credit' as const,
  customerId: customerId(1),
  lines: [{ productId: productId(1), quantity: 5 }],
}
/** A walk-in cash bill of 1 Masala Mix: 100 + 12 = 112 (B2C). */
const cash = {
  billType: 'cash' as const,
  lines: [{ productId: productId(1), quantity: 1 }],
}

/** A write made directly in the mock, to set a test up. */
const post = (api: Api, path: string, body: unknown, key: string) =>
  api.handle('POST', path, noQuery, body, key)!.body as {
    id: string
    lines: { id: string }[]
  }
const returnOf = (api: Api, invoice: { id: string; lines: { id: string }[] }, quantity: number, key: string) =>
  post(
    api,
    'credit-notes',
    {
      salesInvoiceId: invoice.id,
      reason: 'Return',
      lines: [{ salesInvoiceLineId: invoice.lines[0]!.id, quantity }],
    },
    key,
  )
const sendOf = (api: Api, consigneeName: string, quantity: number, purpose: 'exhibition' | 'on-approval' | 'other' = 'other') =>
  post(api, 'delivery-challans', { purpose, consigneeName, lines: [{ productId: productId(1), quantity }] }, consigneeName)

/** Opens the PDF download of the browser. */
function downloads() {
  const names: string[] = []
  URL.createObjectURL = vi.fn(() => 'blob:test/1')
  URL.revokeObjectURL = vi.fn()
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    names.push(this.download)
  })
  return names
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})
afterEach(() => vi.restoreAllMocks())

async function openInvoice(api: Api, body: Parameters<Api['seed']>[0] = b2b) {
  const invoice = api.seed(body)
  const app = renderApp(`/sales/invoices/${invoice.id}`)
  await screen.findByRole('table', { name: 'Lines' })
  return { invoice, ...app }
}

describe('UI-T-107: CreditNoteForm', () => {
  it('UI-T-107: returning 2 of 5 on a B2B invoice saves a B2B credit note, restocks the batch and reduces the outstanding', async () => {
    const api = serveSales()
    const { invoice } = await openInvoice(api)
    expect(detail('Outstanding')).toHaveTextContent('₹560.00')
    const before = api.onHand.get(MASALA_BATCH_1)!
    await userEvent.click(button('Return goods'))
    expect(screen.getByText(/The credit note is B2B as the invoice/)).toBeInTheDocument()
    await type('Quantity to return (pcs)', '2')
    expect(screen.getByRole('status', { name: 'Tax reversal estimate' })).toHaveTextContent('taxable ₹200.00 + tax ₹24.00 = ₹224.00')
    await type('Reason', 'Packs were damaged in transit')
    await userEvent.click(button('Save credit note'))
    await waitFor(() => expect(screen.queryByRole('form', { name: 'Credit note' })).not.toBeInTheDocument())
    const sent = api.posts('POST /v1/credit-notes')[0]!
    expect(sent.key).toEqual(expect.any(String))
    expect(sent.body).toMatchObject({
      salesInvoiceId: invoice.id,
      reason: 'Packs were damaged in transit',
      lines: [
        {
          salesInvoiceLineId: invoice.lines[0]!.id,
          quantity: 2,
          restock: true,
        },
      ],
    })
    // The invoice is read again: the note is listed and the outstanding is reduced.
    expect(await screen.findByRole('link', { name: 'CN/2627/00001' })).toBeInTheDocument()
    await waitFor(() => expect(detail('Outstanding')).toHaveTextContent('₹336.00'))
    expect(api.creditNotes[0]).toMatchObject({
      invoiceType: 'b2b',
      grandTotal: 224,
    })
    // The same batch it was sold from.
    expect(api.onHand.get(MASALA_BATCH_1)).toBe(before + 2)
    expect(screen.queryByRole('button', { name: 'Cancel invoice' })).not.toBeInTheDocument()
  })

  it('UI-T-107: the credit note page shows the B2B type, the lines and the reversal; the PDF is downloaded', async () => {
    const names = downloads()
    const api = serveSales()
    const invoice = api.seed(b2b)
    const note = returnOf(api, invoice, 2, 'k1')
    renderApp(`/sales/credit-notes/${note.id}`)
    expect(await heading('CN/2627/00001')).toBeInTheDocument()
    expect(detail('Type')).toHaveTextContent('B2B')
    expect(
      within(detail('Invoice') as HTMLElement).getByRole('link', {
        name: invoice.number,
      }),
    ).toHaveAttribute('href', `/sales/invoices/${invoice.id}`)
    const row = within(screen.getByRole('table', { name: 'Lines' })).getAllByRole('row')[1]!
    expect(cells(row)).toEqual(['2', 'Put back', '₹200.00', '₹24.00'])
    expect(row.querySelector('th')).toHaveTextContent('Masala Mix 200 gBatch MM-JAN10')
    expect(detail('IGST')).toHaveTextContent('₹24.00')
    expect(detail('Total')).toHaveTextContent('₹224.00')
    await userEvent.click(button('Download PDF'))
    await waitFor(() => expect(names).toEqual(['CN-2627-00001.pdf']))
  })

  it('UI-T-107: "Put back in stock" unticked sends restock false and leaves the stock where it is', async () => {
    const api = serveSales()
    const { invoice } = await openInvoice(api)
    const before = api.onHand.get(MASALA_BATCH_1)
    await userEvent.click(button('Return goods'))
    await userEvent.click(screen.getByRole('checkbox', { name: /Put back in stock/ }))
    await type('Quantity to return (pcs)', '1')
    await type('Reason', 'Damaged')
    await userEvent.click(button('Save credit note'))
    await screen.findByRole('link', { name: 'CN/2627/00001' })
    expect(api.posts('POST /v1/credit-notes')[0]!.body).toMatchObject({
      lines: [
        {
          salesInvoiceLineId: invoice.lines[0]!.id,
          quantity: 1,
          restock: false,
        },
      ],
    })
    expect(api.onHand.get(MASALA_BATCH_1)).toBe(before)
    expect(api.creditNotes[0]!.lines[0]!.restocked).toBe(false)
  })

  it('UI-T-107: more than sold minus returned is a line message without a request; another return meanwhile gives the server message on the line', async () => {
    const api = serveSales()
    const { invoice } = await openInvoice(api)
    await userEvent.click(button('Return goods'))
    await type('Quantity to return (pcs)', '6')
    await type('Reason', 'Too many')
    await userEvent.click(button('Save credit note'))
    expect(await screen.findByText('Only 5 pcs can still be returned.')).toBeInTheDocument()
    expect(api.posts('POST /v1/credit-notes')).toHaveLength(0)
    // Somebody returns 4 meanwhile: the form still allows 5 until the server refuses.
    await type('Quantity to return (pcs)', '3')
    returnOf(api, invoice, 4, 'other')
    await userEvent.click(button('Save credit note'))
    // The server refused (nothing more was saved); the invoice is read again and the line says what can still be returned.
    expect(await screen.findByText('Only 1 pcs can still be returned.')).toBeInTheDocument()
    expect(api.creditNotes).toHaveLength(1)
    expect(api.posts('POST /v1/credit-notes')).toHaveLength(1)
  })

  it('UI-T-107: a missing reason and no quantity are field errors without a request', async () => {
    const api = serveSales()
    await openInvoice(api)
    await userEvent.click(button('Return goods'))
    await userEvent.click(button('Save credit note'))
    expect(await screen.findByText('Give a reason of at least 3 characters.')).toBeInTheDocument()
    expect(screen.getByText('Enter a quantity for at least one line.')).toBeInTheDocument()
    expect(api.posts('POST /v1/credit-notes')).toHaveLength(0)
  })

  it('UI-T-107: an invoice with a credit note says why it cannot be cancelled', async () => {
    const api = serveSales()
    const invoice = api.seed(b2b)
    returnOf(api, invoice, 1, 'k')
    renderApp(`/sales/invoices/${invoice.id}`)
    await screen.findByRole('table', { name: 'Lines' })
    expect(await screen.findByText('This invoice has a credit note and cannot be cancelled.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Cancel invoice' })).not.toBeInTheDocument()
  })

  it('UI-T-107: a cash bill is paid in full; a return leaves nothing outstanding and the bill stays paid', async () => {
    const api = serveSales()
    const { invoice } = await openInvoice(api, cash)
    // The mock behaves like the server: the automatic receipt pays the whole bill.
    expect(detail('Received')).toHaveTextContent('₹112.00')
    expect(detail('Outstanding')).toHaveTextContent('₹0.00')
    await userEvent.click(button('Return goods'))
    await type('Quantity to return (pcs)', '1')
    await type('Reason', 'Customer changed mind')
    await userEvent.click(button('Save credit note'))
    await screen.findByRole('link', { name: 'CN/2627/00001' })
    expect(detail('Received')).toHaveTextContent('₹112.00')
    expect(detail('Outstanding')).toHaveTextContent('₹0.00')
    expect(api.creditNotes[0]).toMatchObject({
      invoiceType: 'b2c',
      salesInvoiceId: invoice.id,
      grandTotal: 112,
    })
    // Nothing is left to return.
    expect(screen.queryByRole('button', { name: 'Return goods' })).not.toBeInTheDocument()
  })

  it('UI-T-107: the notes of two returns add up to the line, and the list shows number, invoice, buyer, type and total', async () => {
    const api = serveSales()
    const invoice = api.seed({
      ...b2b,
      lines: [{ productId: productId(1), quantity: 3 }],
    })
    returnOf(api, invoice, 1, 'a')
    returnOf(api, invoice, 2, 'b')
    // 300 + 36 GST: one third, then the remainder.
    expect(api.creditNotes.map((n) => n.grandTotal)).toEqual([112, 224])
    expect(api.creditNotes.reduce((sum, n) => sum + n.taxableTotal, 0)).toBe(300)
    renderApp('/sales/credit-notes')
    const table = await screen.findByRole('table', { name: 'Credit notes' })
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows).toHaveLength(2)
    expect(cells(rows[0]!)).toEqual(['CN/2627/00002', invoice.number, 'Lakshmi Stores', 'B2B', expect.any(String), '₹224.00'])
    expect(within(rows[0]!).getByRole('link', { name: invoice.number })).toHaveAttribute('href', `/sales/invoices/${invoice.id}`)
  })

  it('UI-T-107: with no credit notes the list says so and points to the invoices', async () => {
    serveSales()
    renderApp('/sales/credit-notes')
    expect(await screen.findByText(/No credit notes yet\./)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'sales invoice' })).toHaveAttribute('href', '/sales/invoices')
  })

  it('UI-T-107: a failed load of the list or of a note offers Retry', async () => {
    serveSales()
    server.use(http.get('*/v1/credit-notes', () => problem(500, 'internal-error', 'Internal error')))
    const { router } = renderApp('/sales/credit-notes')
    expect(await screen.findByRole('button', { name: 'Retry' })).toBeInTheDocument()
    server.use(http.get('*/v1/credit-notes/:id', () => problem(404, 'not-found', 'Not found')))
    await router.navigate('/sales/credit-notes/0b0f6f5e-1f3a-4a57-9a51-3d1f6f780009')
    expect(await screen.findByText(/The credit note could not be loaded\./)).toBeInTheDocument()
  })

  it('UI-T-107: without sales_returns:create there is no "Return goods"; the note is still listed on the invoice', async () => {
    const api = serveSales({
      grants: salesGrants(['view', 'create', 'edit'], ['view'], ['view'], ['view'], ['view']),
    })
    const invoice = api.seed(b2b)
    returnOf(api, invoice, 1, 'k')
    renderApp(`/sales/invoices/${invoice.id}`)
    await screen.findByRole('table', { name: 'Lines' })
    expect(screen.queryByRole('button', { name: 'Return goods' })).not.toBeInTheDocument()
    expect(await screen.findByRole('link', { name: 'CN/2627/00001' })).toBeInTheDocument()
  })

  it('UI-T-107: without sales_returns:view the invoice lists the note as text and the page is refused', async () => {
    const api = serveSales({
      grants: salesGrants(['view', 'create', 'edit'], ['view'], ['view'], [], ['view']),
    })
    const invoice = api.seed(b2b)
    returnOf(api, invoice, 1, 'k')
    const { router } = renderApp(`/sales/invoices/${invoice.id}`)
    await screen.findByRole('table', { name: 'Lines' })
    expect(await screen.findByText(/CN\/2627\/00001, ₹112\.00/)).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'CN/2627/00001' })).not.toBeInTheDocument()
    await router.navigate('/sales/credit-notes')
    await waitFor(() => expect(screen.queryByRole('table', { name: 'Credit notes' })).not.toBeInTheDocument())
    expect(screen.queryByText(/No credit notes yet/)).not.toBeInTheDocument()
  })

  it('UI-T-107: the ledger of the customer links a credit note to its page and the balance is reduced', async () => {
    const api = serveSales()
    const invoice = api.seed(b2b)
    const note = returnOf(api, invoice, 2, 'k')
    renderApp(`/sales/customers/${customerId(1)}?tab=ledger`)
    const table = await screen.findByRole('table', { name: 'Customer ledger' })
    const row = within(table).getByRole('row', { name: /Credit note/ })
    expect(within(row).getByRole('link', { name: 'CN/2627/00001' })).toHaveAttribute('href', `/sales/credit-notes/${note.id}`)
    // 560 billed, 224 credited.
    expect(screen.getByText('Closing balance', { selector: 'dt' }).nextElementSibling).toHaveTextContent('₹336.00')
  })
})

describe('UI-T-108: Challans', () => {
  const scan = () => userEvent.type(field('Scan or search product'), `${MASALA_BARCODE}{Enter}`)
  const billType = async (name: string) => {
    await userEvent.click(await screen.findByRole('combobox', { name: /Bill type/ }))
    await userEvent.click(await screen.findByRole('option', { name }))
  }

  /** A challan of 10 Masala Mix on approval, saved through the form. */
  async function sendTen(api: Api) {
    const app = renderApp('/sales/challans/new')
    await heading('New delivery challan')
    await type('Consignee name', 'Pune Food Fair')
    await scan()
    await waitFor(() => expect(field(/^Quantity/)).toHaveValue('1'))
    await type(/^Quantity/, '10')
    await userEvent.click(button('Save challan'))
    expect(await heading('DC/2627/00001')).toBeInTheDocument()
    return { api, ...app }
  }

  it('UI-T-108: an on-approval challan of 10 is open with 10 sent, and the stock has left without an invoice', async () => {
    const api = serveSales()
    await sendTen(api)
    const sent = api.posts('POST /v1/delivery-challans')[0]!
    expect(sent.key).toEqual(expect.any(String))
    expect(sent.body).toMatchObject({
      purpose: 'on-approval',
      consigneeName: 'Pune Food Fair',
      lines: [{ productId: productId(1), quantity: 10 }],
    })
    expect(sent.body).not.toHaveProperty('customerId')
    expect(detail('Status')).toHaveTextContent('Open')
    const row = within(screen.getByRole('table', { name: 'Lines' })).getAllByRole('row')[1]!
    expect(row.querySelector('th')).toHaveTextContent('Masala Mix 200 gBatch MM-JAN10, expires 10 Jan 2099')
    expect(cells(row)).toEqual(['10 pcs', '0', '0', '10', '₹100.00 each'])
    expect(screen.getByText(/Not a tax invoice/)).toBeInTheDocument()
    expect(api.onHand.get(MASALA_BATCH_1)).toBe(0)
    expect(api.invoices).toHaveLength(0)
  })

  it('UI-T-108: "Invoice sold units" opens the invoice form with the open lines; 6 sold are invoiced and no stock moves again', async () => {
    const api = serveSales()
    await sendTen(api)
    await userEvent.click(screen.getByRole('link', { name: 'Invoice sold units' }))
    expect(await screen.findByRole('form', { name: 'Invoice from challan' })).toBeInTheDocument()
    expect(screen.getByText(/Stock already left with the challan/)).toBeInTheDocument()
    await billType('Cash')
    await type(/^Quantity sold/, '6')
    // The preview is the server's figures: 600 + 72 GST.
    expect(await screen.findByText('₹672.00')).toBeInTheDocument()
    await userEvent.click(button('Save invoice'))
    expect(await heading('INV/2627/00001')).toBeInTheDocument()
    const sent = api.posts()[0]!
    expect(sent.key).toEqual(expect.any(String))
    expect(sent.body).toMatchObject({
      billType: 'cash',
      deliveryChallanId: api.challans[0]!.id,
      lines: [{ deliveryChallanLineId: api.challans[0]!.lines[0]!.id, quantity: 6 }],
    })
    expect((sent.body as { lines: object[] }).lines[0]).not.toHaveProperty('productId')
    // The invoice covers 6, a cash bill is paid in full, and the stock did not move again.
    expect(within(screen.getByRole('table', { name: 'Lines' })).getAllByRole('row')[1]).toHaveTextContent('6 pcs')
    expect(detail('Received')).toHaveTextContent('₹672.00')
    expect(detail('Outstanding')).toHaveTextContent('₹0.00')
    expect(api.onHand.get(MASALA_BATCH_1)).toBe(0)
    expect(api.challans[0]).toMatchObject({
      status: 'open',
      lines: [{ invoicedQty: 6, openQty: 4 }],
    })
  })

  it('UI-T-108: 5 more than the 4 still open is a line message; the server refuses it too when another invoice took the units meanwhile', async () => {
    const api = serveSales()
    const { router, queryClient } = await sendTen(api)
    const challan = api.challans[0]!
    const line = challan.lines[0]!.id
    post(
      api,
      'sales-invoices',
      {
        billType: 'cash',
        deliveryChallanId: challan.id,
        lines: [{ deliveryChallanLineId: line, quantity: 6 }],
      },
      'first',
    )
    await queryClient.invalidateQueries()
    await router.navigate(`/sales/invoices/new?deliveryChallanId=${challan.id}`)
    await screen.findByRole('form', { name: 'Invoice from challan' })
    await billType('Cash')
    await type(/^Quantity sold/, '5')
    await userEvent.click(button('Save invoice'))
    expect(await screen.findByText('Only 4 pcs are still open.')).toBeInTheDocument()
    expect(api.posts()).toHaveLength(0)
    // 4 are open now; another invoice takes 3 before this one is saved.
    await type(/^Quantity sold/, '4')
    post(
      api,
      'sales-invoices',
      {
        billType: 'cash',
        deliveryChallanId: challan.id,
        lines: [{ deliveryChallanLineId: line, quantity: 3 }],
      },
      'second',
    )
    await userEvent.click(button('Save invoice'))
    expect(await screen.findByText('Only 1 are still open.')).toBeInTheDocument()
    expect(api.invoices).toHaveLength(2)
  })

  it('UI-T-108: "Return unsold" 4 brings them back to the same batch and closes the challan once nothing is open', async () => {
    const api = serveSales()
    const { router, queryClient } = await sendTen(api)
    const challan = api.challans[0]!
    post(
      api,
      'sales-invoices',
      {
        billType: 'cash',
        deliveryChallanId: challan.id,
        lines: [{ deliveryChallanLineId: challan.lines[0]!.id, quantity: 6 }],
      },
      'first',
    )
    await queryClient.invalidateQueries()
    await router.navigate(`/sales/challans/${challan.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Return unsold' }))
    const dialog = await screen.findByRole('dialog', {
      name: 'Return unsold stock',
    })
    const quantity = () => within(dialog).getByLabelText(/quantity to return/)
    await userEvent.type(quantity(), '5')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Return stock' }))
    expect(await within(dialog).findByText('Only 4 pcs are still open.')).toBeInTheDocument()
    expect(api.posts(`POST /v1/delivery-challans/${challan.id}/returns`)).toHaveLength(0)
    await userEvent.clear(quantity())
    await userEvent.type(quantity(), '4')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Return stock' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await waitFor(() => expect(detail('Status')).toHaveTextContent('Closed'))
    expect(api.posts(`POST /v1/delivery-challans/${challan.id}/returns`)[0]).toMatchObject({
      body: {
        lines: [{ deliveryChallanLineId: challan.lines[0]!.id, quantity: 4 }],
      },
      key: expect.any(String),
    })
    expect(api.onHand.get(MASALA_BATCH_1)).toBe(4)
    expect(screen.queryByRole('button', { name: 'Return unsold' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Invoice sold units' })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'INV/2627/00001' })).toBeInTheDocument()
  })

  it('UI-T-108: a return that is too large for what another return left open shows the server message and reads the challan again', async () => {
    const api = serveSales()
    const { router } = await sendTen(api)
    const challan = api.challans[0]!
    await router.navigate(`/sales/challans/${challan.id}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Return unsold' }))
    const dialog = await screen.findByRole('dialog', {
      name: 'Return unsold stock',
    })
    post(api, `delivery-challans/${challan.id}/returns`, { lines: [{ deliveryChallanLineId: challan.lines[0]!.id, quantity: 8 }] }, 'other')
    await userEvent.type(within(dialog).getByLabelText(/quantity to return/), '5')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Return stock' }))
    expect(await within(dialog).findByText('Only 2 are still open.')).toBeInTheDocument()
    expect(api.challans[0]!.lines[0]!.returnedQty).toBe(8)
  })

  it('UI-T-108: without a customer the consignee name is required; a customer replaces it', async () => {
    const api = serveSales()
    renderApp('/sales/challans/new')
    await heading('New delivery challan')
    await scan()
    await waitFor(() => expect(field(/^Quantity/)).toHaveValue('1'))
    await userEvent.click(button('Save challan'))
    expect(await screen.findByText('Enter the consignee name, or choose a customer.')).toBeInTheDocument()
    expect(api.posts('POST /v1/delivery-challans')).toHaveLength(0)
    await userEvent.type(field('Customer'), 'Lakshmi')
    await userEvent.click(await screen.findByRole('button', { name: /Lakshmi Stores/ }))
    expect(screen.queryByLabelText('Consignee name')).not.toBeInTheDocument()
    await userEvent.click(button('Save challan'))
    expect(await heading('DC/2627/00001')).toBeInTheDocument()
    expect(api.posts('POST /v1/delivery-challans')[0]!.body).toMatchObject({
      customerId: customerId(1),
    })
    expect(api.posts('POST /v1/delivery-challans')[0]!.body).not.toHaveProperty('consigneeName')
  })

  it('UI-T-108: more than the stock is a line message and nothing is saved', async () => {
    const api = serveSales()
    renderApp('/sales/challans/new')
    await heading('New delivery challan')
    await type('Consignee name', 'Pune Food Fair')
    await scan()
    await waitFor(() => expect(field(/^Quantity/)).toHaveValue('1'))
    await type(/^Quantity/, '16')
    await userEvent.click(button('Save challan'))
    expect(await screen.findByText('Only 15 left')).toBeInTheDocument()
    expect(api.challans).toHaveLength(0)
    expect(api.onHand.get(MASALA_BATCH_2)).toBe(5)
  })

  it('UI-T-108: the list filters by status and shows number, consignee, purpose, status and value', async () => {
    const api = serveSales()
    sendOf(api, 'Stall A', 2, 'exhibition')
    const second = sendOf(api, 'Stall B', 3, 'on-approval')
    post(api, `delivery-challans/${second.id}/returns`, { lines: [{ deliveryChallanLineId: second.lines[0]!.id, quantity: 3 }] }, 'r')
    renderApp('/sales/challans')
    const table = await screen.findByRole('table', {
      name: 'Delivery challans',
    })
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows.map((row) => cells(row).slice(2, 5))).toEqual([
      ['Stall B', 'On approval', 'Closed'],
      ['Stall A', 'Exhibition', 'Open'],
    ])
    expect(cells(rows[1]!).at(-1)).toBe('₹200.00')
    await userEvent.click(screen.getByRole('combobox', { name: 'Status' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Closed' }))
    await waitFor(() => expect(within(screen.getByRole('table', { name: 'Delivery challans' })).getAllByRole('row')).toHaveLength(2))
    expect(api.calls.some((c) => c.call === 'GET /v1/delivery-challans' && c.query.get('status') === 'closed')).toBe(true)
  })

  it('UI-T-108: an empty list offers "New challan" and a closed challan has nothing to invoice', async () => {
    const api = serveSales()
    const { router } = renderApp('/sales/challans')
    expect(await screen.findByText('No delivery challans yet.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'New challan' })).toHaveAttribute('href', '/sales/challans/new')
    const made = sendOf(api, 'X', 1)
    post(api, `delivery-challans/${made.id}/returns`, { lines: [{ deliveryChallanLineId: made.lines[0]!.id, quantity: 1 }] }, 'r')
    await router.navigate(`/sales/invoices/new?deliveryChallanId=${made.id}`)
    expect(await screen.findByText(/has nothing left open to invoice/)).toBeInTheDocument()
  })

  it('UI-T-108: a challan with a customer is invoiced to that customer only', async () => {
    const api = serveSales()
    const made = post(
      api,
      'delivery-challans',
      {
        purpose: 'on-approval',
        customerId: customerId(1),
        lines: [{ productId: productId(1), quantity: 4 }],
      },
      'k',
    )
    renderApp(`/sales/invoices/new?deliveryChallanId=${made.id}`)
    await screen.findByRole('form', { name: 'Invoice from challan' })
    expect(screen.getByText(/Lakshmi Stores/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Change customer' })).not.toBeInTheDocument()
    await type(/^Quantity sold/, '4')
    await userEvent.click(button('Save invoice'))
    expect(await heading('INV/2627/00001')).toBeInTheDocument()
    expect(api.posts()[0]!.body).toMatchObject({
      billType: 'credit',
      customerId: customerId(1),
      deliveryChallanId: made.id,
    })
    expect(detail('Outstanding')).toHaveTextContent('₹448.00')
  })

  it('UI-T-108: an invoice from a challan has no Cancel and points to a credit note', async () => {
    const api = serveSales()
    const made = sendOf(api, 'Stall', 2)
    const invoice = post(
      api,
      'sales-invoices',
      {
        billType: 'cash',
        deliveryChallanId: made.id,
        lines: [{ deliveryChallanLineId: made.lines[0]!.id, quantity: 2 }],
      },
      'i',
    )
    renderApp(`/sales/invoices/${invoice.id}`)
    await screen.findByRole('table', { name: 'Lines' })
    expect(screen.queryByRole('button', { name: 'Cancel invoice' })).not.toBeInTheDocument()
    expect(screen.getByText(/Raise a credit note instead/)).toBeInTheDocument()
    expect(api.handle('POST', `sales-invoices/${invoice.id}/cancel`, noQuery, { reason: 'x', version: 1 }, 'c')).toMatchObject({ status: 422, body: { code: 'invoice-not-cancellable' } })
  })

  it('UI-T-108: a shortfall in the preview shows on the line, hides the totals and blocks Save', async () => {
    const api = serveSales()
    const made = sendOf(api, 'Stall', 3)
    server.use(
      http.post('*/v1/sales-invoices/preview', () =>
        HttpResponse.json({
          suggestedInvoiceType: 'b2c',
          invoiceType: 'b2c',
          placeOfSupplyStateCode: '24',
          placeOfSupplySource: 'company',
          supplyType: 'intra-state',
          gstRates: [12],
          lines: [],
          problems: [
            {
              requestLineIndex: 0,
              code: 'batch-expired',
              message: 'The batch has expired.',
            },
          ],
          taxableTotal: 0,
          cgstTotal: 0,
          sgstTotal: 0,
          igstTotal: 0,
          chargesTotal: 0,
          roundOff: 0,
          grandTotal: 0,
        }),
      ),
    )
    renderApp(`/sales/invoices/new?deliveryChallanId=${made.id}`)
    await screen.findByRole('form', { name: 'Invoice from challan' })
    await type(/^Quantity sold/, '2')
    expect(await screen.findByText('The batch has expired.')).toBeInTheDocument()
    expect(screen.getByText(/The totals are not shown while a line is short/)).toBeInTheDocument()
    expect(button('Save invoice')).toBeDisabled()
  })

  it('UI-T-108: a customer challan is invoiced without reading the customer, for a user who may not see customers', async () => {
    const api = serveSales({
      grants: salesGrants(['view', 'create', 'edit'], [], ['view'], ['view'], ['view']),
    })
    const made = post(
      api,
      'delivery-challans',
      {
        purpose: 'on-approval',
        customerId: customerId(1),
        lines: [{ productId: productId(1), quantity: 2 }],
      },
      'k',
    )
    renderApp(`/sales/invoices/new?deliveryChallanId=${made.id}`)
    await screen.findByRole('form', { name: 'Invoice from challan' })
    expect(screen.getByText(/Lakshmi Stores/)).toBeInTheDocument()
    expect(api.calls.some((c) => c.call === `GET /v1/customers/${customerId(1)}`)).toBe(false)
  })

  it('UI-T-108: a challan page downloads its PDF', async () => {
    const names = downloads()
    const api = serveSales()
    const made = sendOf(api, 'Stall', 1, 'exhibition')
    renderApp(`/sales/challans/${made.id}`)
    await heading('DC/2627/00001')
    await userEvent.click(button('Download PDF'))
    await waitFor(() => expect(names).toEqual(['DC-2627-00001.pdf']))
  })

  it('UI-T-108: with view only there is no "Return unsold" and no "Invoice sold units"', async () => {
    const api = serveSales({
      grants: salesGrants(['view'], ['view'], ['view'], ['view'], ['view']),
    })
    const made = sendOf(api, 'Stall', 1, 'exhibition')
    renderApp(`/sales/challans/${made.id}`)
    await heading('DC/2627/00001')
    expect(screen.queryByRole('button', { name: 'Return unsold' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Invoice sold units' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Download PDF' })).toBeInTheDocument()
  })

  it('UI-T-108: a failed load of the list or of a challan offers Retry', async () => {
    serveSales()
    server.use(http.get('*/v1/delivery-challans', () => problem(500, 'internal-error', 'Internal error')))
    const { router } = renderApp('/sales/challans')
    expect(await screen.findByRole('button', { name: 'Retry' })).toBeInTheDocument()
    await router.navigate('/sales/challans/0b0f6f5e-1f3a-4a57-9a51-3d1f6f790009')
    expect(await screen.findByText(/The delivery challan could not be loaded\./)).toBeInTheDocument()
  })
})

describe('UI-T-109: Sales tax summary', () => {
  const setRange = (from: string, to: string) => {
    fireEvent.change(field('From date'), { target: { value: from } })
    fireEvent.change(field('To date'), { target: { value: to } })
  }
  const summaryCalls = (api: Api) => api.calls.filter((c) => c.call === 'GET /v1/sales/tax-summary')

  it('UI-T-109: B2B and B2C rows are totalled apart with invoices, credit notes and net', async () => {
    const api = serveSales()
    const invoice = api.seed(b2b)
    api.seed(cash)
    returnOf(api, invoice, 2, 'k')
    renderApp('/sales/tax-summary')
    await heading('Sales tax summary')
    // The default is last month, with nothing in it.
    await waitFor(() => expect(summaryCalls(api)).toHaveLength(1))
    expect(summaryCalls(api)[0]!.query.get('toDate')! < `${today.slice(0, 7)}-01`).toBe(true)
    setRange(addDays(today, -1), today)
    const table = await screen.findByRole('table', {
      name: 'Sales tax summary',
    })
    await waitFor(() => expect(cells(within(table).getByRole('row', { name: /^B2B/ }))[0]).toBe('1'))
    // Count, taxable, CGST, SGST, IGST and total for invoices, then credit notes, then net.
    expect(cells(within(table).getByRole('row', { name: /^B2B/ }))).toEqual([
      '1',
      '₹500.00',
      '₹0.00',
      '₹0.00',
      '₹60.00',
      '₹560.00',
      '1',
      '₹200.00',
      '₹0.00',
      '₹0.00',
      '₹24.00',
      '₹224.00',
      '₹300.00',
      '₹0.00',
      '₹0.00',
      '₹36.00',
      '₹336.00',
    ])
    expect(cells(within(table).getByRole('row', { name: /^B2C/ }))).toEqual([
      '1',
      '₹100.00',
      '₹6.00',
      '₹6.00',
      '₹0.00',
      '₹112.00',
      '0',
      '₹0.00',
      '₹0.00',
      '₹0.00',
      '₹0.00',
      '₹0.00',
      '₹100.00',
      '₹6.00',
      '₹6.00',
      '₹0.00',
      '₹112.00',
    ])
    expect(screen.getByText('Cancelled invoices (left out): 0')).toBeInTheDocument()
    expect(screen.getByText(/Invoice taxable includes other charges/)).toBeInTheDocument()
  })

  it('UI-T-109: a range of 367 days is refused on the page without a request; 366 days is allowed', async () => {
    const api = serveSales()
    renderApp('/sales/tax-summary')
    await heading('Sales tax summary')
    await waitFor(() => expect(summaryCalls(api).length).toBeGreaterThan(0))
    setRange(addDays(today, -366), today)
    expect(await screen.findByRole('alert')).toHaveTextContent('Choose a range of at most 366 days.')
    expect(screen.queryByRole('table', { name: 'Sales tax summary' })).not.toBeInTheDocument()
    // A range that is too long is never asked for.
    expect(summaryCalls(api).some((c) => c.query.get('fromDate') === addDays(today, -366) && c.query.get('toDate') === today)).toBe(false)
    setRange(addDays(today, -365), today)
    expect(await screen.findByRole('table', { name: 'Sales tax summary' })).toBeInTheDocument()
  })

  it('UI-T-109: at 375 px the table scrolls and its first column stays in place', async () => {
    setViewport(375)
    serveSales()
    renderApp('/sales/tax-summary')
    const table = await screen.findByRole('table', {
      name: 'Sales tax summary',
    })
    const region = screen.getByRole('region', { name: 'Sales tax by type' })
    expect(region).toHaveAttribute('tabindex', '0')
    expect(region).toHaveClass('overflow-x-auto')
    expect(within(table).getByRole('columnheader', { name: 'Type' })).toHaveClass('sticky')
    expect(within(table).getByRole('rowheader', { name: 'B2B' })).toHaveClass('sticky')
  })

  it('UI-T-109: a failed load offers Retry', async () => {
    serveSales()
    server.use(http.get('*/v1/sales/tax-summary', () => problem(500, 'internal-error', 'Internal error')))
    renderApp('/sales/tax-summary')
    expect(await screen.findByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })

  it('UI-T-109: the turnover card nets the credit notes', async () => {
    const api = serveSales()
    const invoice = api.seed(b2b)
    returnOf(api, invoice, 2, 'k')
    renderApp('/sales/invoices')
    const card = await screen.findByRole('region', { name: 'Turnover' })
    await waitFor(() => expect(within(card).getByText('Total', { exact: true }).nextElementSibling).toHaveTextContent('₹300.00'))
  })
})
