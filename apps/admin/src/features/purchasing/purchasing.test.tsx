import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { page } from '@/test/access-fixtures'
import { companySettings } from '@/test/company-setup-fixtures'
import { problem } from '@/test/handlers'
import { suppliers, supplierId } from '@/test/masters-fixtures'
import { setViewport } from '@/test/matchMedia'
import { toOrderValues } from '@/features/purchasing/values'
import { orderId } from '@/test/purchasing-fixtures'
import { purchasingGrants, servePurchasing } from '@/test/purchasing-server'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { stockItemId } from '@/test/stock-fixtures'

const MASALA = 'Masala Mix 200 g'
const BANYAN = 'Banyan Packaging Works'
const HILL = 'Hill Farm Produce Cooperative of the Western Valley Villages'

/** The mock with its second supplier (another state) offered too. */
function serve(options?: Parameters<typeof servePurchasing>[0]) {
  const api = servePurchasing(options)
  server.use(http.get('*/v1/suppliers', () => HttpResponse.json(page(suppliers().map((s) => ({ ...s, active: true }))))))
  return api
}

/** One line of Masala Mix from Banyan: 100 x 60 + 12 % = 6,720. */
const write = (supplier = 1) => ({ supplierId: supplierId(supplier), lines: [{ stockItemId: stockItemId(1), quantity: 100, rate: 60, igstRate: 12 }] })

async function choose(label: string | RegExp, option: string | RegExp) {
  await userEvent.click(await screen.findByRole('combobox', { name: label }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

async function confirm(button: string, dialog: string, action: string) {
  await userEvent.click(await screen.findByRole('button', { name: button }))
  await userEvent.click(within(await screen.findByRole('alertdialog', { name: dialog })).getByRole('button', { name: action }))
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-087: PurchaseOrderList', () => {
  it('UI-T-087: shows each status as text and sends the status and supplier filters', async () => {
    const api = serve()
    api.add(write(), { status: 'draft' })
    api.add(write(), { approval: 'pending' })
    api.add(write(), { approval: 'rejected' })
    api.add(write(), { status: 'approved' })
    api.add(write(), { status: 'partly-received' })
    api.add(write(), { status: 'closed' })
    api.add(write(), { status: 'cancelled' })
    renderApp('/purchasing/orders')
    const table = await screen.findByRole('table', { name: 'Purchase orders' })
    for (const label of ['Draft', 'Waiting for approval', 'Rejected', 'Approved', 'Partly received', 'Closed', 'Cancelled']) {
      expect(within(table).getByText(label)).toBeInTheDocument()
    }
    await choose('Status', 'Approved')
    await choose('Supplier', BANYAN)
    await waitFor(() => {
      const query = api.calls.filter((c) => c.call === 'GET /v1/purchase-orders').at(-1)!.query
      expect([query.get('status'), query.get('supplierId')]).toEqual(['approved', supplierId(1)])
    })
  })

  it('UI-T-087: an empty list offers New', async () => {
    serve()
    renderApp('/purchasing/orders')
    expect(await screen.findByText('No purchase orders yet.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'New purchase order' })).toBeInTheDocument()
  })

  it('UI-T-087: staff without create sees no New button', async () => {
    serve({ roleKind: 'staff', grants: purchasingGrants(['view']) })
    renderApp('/purchasing/orders')
    expect(await screen.findByText('No purchase orders yet.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'New purchase order' })).not.toBeInTheDocument()
  })
})

describe('UI-T-088: PurchaseOrderForm', () => {
  it('UI-T-088: a supplier in another state shows IGST; a finished good fills 12 %; the draft is created with one key', async () => {
    const api = serve()
    renderApp('/purchasing/orders/new')
    await choose(/^Supplier/, HILL)
    const estimate = screen.getByRole('region', { name: 'Tax estimate' })
    expect(await within(estimate).findByRole('columnheader', { name: 'IGST' })).toBeInTheDocument()
    expect(within(estimate).queryByRole('columnheader', { name: 'CGST' })).not.toBeInTheDocument()
    await choose(/^Item/, `${MASALA} (MM-200)`)
    await waitFor(() => expect(screen.getByRole('combobox', { name: /^GST rate/ })).toHaveTextContent('12 %'))
    await userEvent.type(screen.getByLabelText(/^Quantity/), '10')
    await userEvent.type(screen.getByLabelText(/^Rate/), '60')
    await userEvent.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'PO/2627/00001' })).toBeInTheDocument()
    const created = api.calls.filter((c) => c.call === 'POST /v1/purchase-orders')
    expect(created).toHaveLength(1)
    expect(created[0].key).toBeTruthy()
    expect(created[0].body).toMatchObject({ supplierId: supplierId(2), lines: [{ stockItemId: stockItemId(1), quantity: 10, rate: 60, igstRate: 12 }] })
  })

  it('UI-T-088: an expected date before the order date and the same item twice are field errors, nothing is sent', async () => {
    const api = serve()
    renderApp('/purchasing/orders/new')
    await choose(/^Supplier/, BANYAN)
    await userEvent.type(screen.getByLabelText('Order date'), '2026-12-13')
    await userEvent.type(screen.getByLabelText('Expected date'), '2026-12-01')
    await choose(/^Item/, `${MASALA} (MM-200)`)
    await userEvent.click(screen.getByRole('button', { name: 'Add line' }))
    await userEvent.click(within(screen.getByRole('group', { name: 'Line 2' })).getByRole('combobox', { name: /^Item/ }))
    await userEvent.click(await screen.findByRole('option', { name: `${MASALA} (MM-200)` }))
    await userEvent.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(await screen.findByText('The expected date cannot be before the order date.')).toBeInTheDocument()
    expect(screen.getByText('This item is already on another line.')).toBeInTheDocument()
    expect(api.calls.filter((c) => c.call === 'POST /v1/purchase-orders')).toHaveLength(0)
  })

  it('UI-T-088: a refused GST rate is shown on the line rate', async () => {
    serve()
    server.use(http.post('*/v1/purchase-orders', () => problem(422, 'rate-not-in-tax-master', 'Not a rate')))
    renderApp('/purchasing/orders/new')
    await choose(/^Supplier/, BANYAN)
    await choose(/^Item/, `${MASALA} (MM-200)`)
    await waitFor(() => expect(screen.getByRole('combobox', { name: /^GST rate/ })).toHaveTextContent('12 %'))
    await userEvent.type(screen.getByLabelText(/^Quantity/), '1')
    await userEvent.type(screen.getByLabelText(/^Rate/), '60')
    await userEvent.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(await screen.findByText('This GST rate is not in the tax master.')).toBeInTheDocument()
    expect(screen.getByRole('combobox', { name: /^GST rate/ })).toHaveAttribute('aria-invalid', 'true')
  })
})

describe('UI-T-089: PurchaseOrderView actions', () => {
  const staff = () => serve({ roleKind: 'staff', grants: purchasingGrants() })

  it('UI-T-089: staff submit above the value waits for approval (AC WB-2.1.1 #1)', async () => {
    const api = staff()
    api.add(write())
    renderApp(`/purchasing/orders/${orderId(1)}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Submit' }))
    expect(await screen.findByText('Sent for approval; the Company Admin decides.')).toBeInTheDocument()
    expect(await screen.findByText('Waiting for approval')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Approve' })).not.toBeInTheDocument()
    expect(api.calls.find((c) => c.call.endsWith('/submit'))!.key).toBeTruthy()
  })

  it('UI-T-089: submit at or below the value is approved (AC WB-2.1.1 #2)', async () => {
    const api = staff()
    api.add({ ...write(), lines: [{ stockItemId: stockItemId(1), quantity: 1, rate: 60, igstRate: 12 }] })
    renderApp(`/purchasing/orders/${orderId(1)}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Submit' }))
    expect(await screen.findByText('Approved', { selector: '[data-slot="badge"]' })).toBeInTheDocument()
  })

  it('UI-T-089: the Company Admin approves a pending order', async () => {
    const api = serve()
    api.add(write(), { approval: 'pending' })
    renderApp(`/purchasing/orders/${orderId(1)}`)
    await confirm('Approve', 'Approve this purchase order?', 'Approve')
    expect(await screen.findByText('Approved', { selector: '[data-slot="badge"]' })).toBeInTheDocument()
  })

  it('UI-T-089: reject needs a note, then shows the rejection banner', async () => {
    const api = serve()
    api.add(write(), { approval: 'pending' })
    renderApp(`/purchasing/orders/${orderId(1)}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Reject' }))
    const dialog = await screen.findByRole('dialog', { name: 'Reject this purchase order?' })
    await userEvent.click(within(dialog).getByRole('button', { name: 'Reject order' }))
    expect(await within(dialog).findByText('Enter a note of at least 3 characters.')).toBeInTheDocument()
    await userEvent.type(within(dialog).getByLabelText(/^Note/), 'Rate is too high')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Reject order' }))
    expect(await screen.findByText('Rejected: Rate is too high')).toBeInTheDocument()
  })

  it('UI-T-089: an order decided by someone else is reloaded with a message', async () => {
    const api = serve()
    const order = api.add(write(), { approval: 'pending' })
    renderApp(`/purchasing/orders/${orderId(1)}`)
    await screen.findByRole('button', { name: 'Approve' })
    server.use(
      http.post('*/v1/purchase-orders/:id/approve', () => {
        Object.assign(order, { status: 'approved', approval: 'none' })
        return problem(409, 'approval-already-decided', 'Decided')
      }),
    )
    await confirm('Approve', 'Approve this purchase order?', 'Approve')
    expect(await screen.findByText('This order has already been decided by someone else. It has been reloaded.')).toBeInTheDocument()
    expect(await screen.findByText('Approved', { selector: '[data-slot="badge"]' })).toBeInTheDocument()
  })

  it('UI-T-089: a refused cancel is a toast and the status stays', async () => {
    const api = serve()
    api.add(write(), { status: 'approved' })
    server.use(http.post('*/v1/purchase-orders/:id/cancel', () => problem(422, 'po-not-cancellable', 'This order can no longer be cancelled.')))
    renderApp(`/purchasing/orders/${orderId(1)}`)
    await confirm('Cancel order', 'Cancel this purchase order?', 'Cancel order')
    expect(await screen.findByText('This order can no longer be cancelled.')).toBeInTheDocument()
    expect(screen.getByText('Approved', { selector: '[data-slot="badge"]' })).toBeInTheDocument()
  })
})

describe('UI-T-090: alert to PO, approvals tab, setting', () => {
  const createFor = async (item: string) => userEvent.click(await screen.findByRole('button', { name: `Create PO for ${item}` }))

  it('UI-T-090: Create PO opens the draft with item and supplier; a second time opens the same draft (AC WB-2.1.1 #3)', async () => {
    const api = serve()
    const { router } = renderApp('/alerts')
    await createFor('Turmeric powder')
    expect(await screen.findByRole('heading', { level: 1, name: 'PO/2627/00001' })).toBeInTheDocument()
    expect(within(screen.getByRole('table', { name: 'Lines' })).getByRole('rowheader', { name: 'Turmeric powder' })).toBeInTheDocument()
    expect(screen.getByText(BANYAN)).toBeInTheDocument()

    await router.navigate('/alerts')
    await createFor('Turmeric powder')
    await waitFor(() => expect(router.state.location.pathname).toBe(`/purchasing/orders/${orderId(1)}`))
    expect(api.orders).toHaveLength(1)
  })

  it('UI-T-090: an item without a supplier asks for one and retries with it', async () => {
    const api = serve()
    Object.assign(api.stock.items.find((i) => i.id === stockItemId(1))!, { minStockQty: 500 })
    api.runAlertJob()
    renderApp('/alerts')
    await createFor(MASALA)
    const dialog = await screen.findByRole('dialog', { name: 'Choose a supplier' })
    await userEvent.click(within(dialog).getByRole('combobox', { name: 'Supplier' }))
    await userEvent.click(await screen.findByRole('option', { name: BANYAN }))
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create draft' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'PO/2627/00001' })).toBeInTheDocument()
    expect(api.calls.filter((c) => c.call.startsWith('POST /v1/alerts')).at(-1)!.body).toEqual({ supplierId: supplierId(1) })
  })

  it('UI-T-090: the Purchase orders tab lists the pending orders and approves one', async () => {
    const api = serve()
    api.add(write(), { approval: 'pending' })
    renderApp('/approvals')
    await userEvent.click(await screen.findByRole('tab', { name: 'Purchase orders' }))
    expect(await screen.findByRole('table', { name: 'Purchase orders to approve' })).toBeInTheDocument()
    await confirm('Approve PO/2627/00001', 'Approve this purchase order?', 'Approve')
    expect(await screen.findByText('No purchase order waits for your approval.')).toBeInTheDocument()
    expect(api.orders[0].status).toBe('approved')
  })

  it('UI-T-090: staff opening /approvals gets the 403 page', async () => {
    serve({ roleKind: 'staff', grants: purchasingGrants() })
    renderApp('/approvals')
    expect(await screen.findByRole('heading', { name: 'No access' })).toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: 'Purchase orders' })).not.toBeInTheDocument()
  })

  it('UI-T-090: an empty PO approval value is sent as null', async () => {
    const sent: unknown[] = []
    server.use(
      http.get('*/v1/company/settings', () => HttpResponse.json({ ...companySettings, poApprovalValue: 2000 })),
      http.patch('*/v1/company/settings', async ({ request }) => {
        sent.push(await request.json())
        return HttpResponse.json({ ...companySettings, poApprovalValue: null })
      }),
    )
    renderApp('/settings/company?tab=alerts')
    const input = await screen.findByLabelText('Purchase order approval value (₹)')
    await userEvent.clear(input)
    await userEvent.click(screen.getByRole('button', { name: /^Save alert/ }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ poApprovalValue: null })
  })
})

describe('UI-T-088: PurchaseOrderForm edit', () => {
  it('UI-T-088: keeps the chosen GST rate of an intra-state line', () => {
    const order = {
      supplierId: 's',
      orderDate: '2026-12-13',
      lines: [{ stockItemId: 'i', quantity: 1, rate: 100, tax: { igstRate: 0, cgstRate: 9, sgstRate: 9 } }],
    } as unknown as Parameters<typeof toOrderValues>[0]
    expect(toOrderValues(order).lines[0]?.igstRate).toBe('18')
  })
})
