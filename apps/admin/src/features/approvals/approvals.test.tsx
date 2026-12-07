import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { holdingId, stockItemId } from '@/test/stock-fixtures'
import { serveStock, stockGrants } from '@/test/stock-server'

const RAVI = { companyAdmin: false, can: () => true, name: 'Ravi Kumar' }

/** Two requests of a staff member above the approval value: reduce Masala Mix by 100 (₹6,120) and add 5,000 pouches (₹6,000). */
function withPending(api = serveStock()) {
  api.handle('POST', 'stock/adjustments', new URLSearchParams(), { stockItemId: stockItemId(1), direction: 'reduce', quantity: 100, reason: 'Water damage in store' }, RAVI, 'key-1')
  api.handle('POST', 'stock/adjustments', new URLSearchParams(), { stockItemId: stockItemId(11), direction: 'add', quantity: 5000, reason: 'Delivery counted late', holdingId: holdingId(11) }, RAVI, 'key-2')
  return api
}

const inbox = () => screen.findByRole('table', { name: 'Approval requests' })

async function approve(item: string) {
  await userEvent.click(await screen.findByRole('button', { name: `Approve ${item}` }))
  const dialog = await screen.findByRole('alertdialog', { name: 'Approve this request?' })
  await userEvent.click(within(dialog).getByRole('button', { name: 'Approve' }))
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-049: ApprovalInbox', () => {
  it('UI-T-049: lists the pending requests with the count in the menu; approve removes the row and changes the stock (AC WB-1.4.2 #3)', async () => {
    const api = withPending()
    renderApp('/approvals')
    const table = await inbox()
    expect(within(table).getAllByRole('row')).toHaveLength(3)
    const masala = within(table).getByRole('row', { name: /Masala Mix 200 g/ })
    expect(masala).toHaveTextContent('Reduce 100 pcs')
    expect(masala).toHaveTextContent('₹6,120.00')
    expect(masala).toHaveTextContent('Water damage in store')
    expect(masala).toHaveTextContent('Ravi Kumar')
    expect(await within(screen.getByRole('navigation', { name: 'Main' })).findByRole('link', { name: 'Approvals, 2 pending' })).toBeInTheDocument()
    // Before the decision the stock is unchanged.
    expect(api.stock.items[0].onHandQty).toBe(120)

    await approve('Masala Mix 200 g')
    expect(await screen.findByText('Approved: Masala Mix 200 g, reduce 100 pcs.')).toBeInTheDocument()
    await waitFor(() => expect(within(screen.getByRole('table', { name: 'Approval requests' })).queryByRole('row', { name: /Masala Mix/ })).not.toBeInTheDocument())
    expect(api.stock.items[0].onHandQty).toBe(20)
    const [decision] = api.writes().filter((entry) => entry.call.endsWith('/approve'))
    expect(decision.key).toMatch(/^[0-9a-f-]{36}$/)
    expect(decision.body).toEqual({ version: 1 })
    expect(await screen.findByRole('link', { name: 'Approvals, 1 pending' })).toBeInTheDocument()
  })

  it('UI-T-049: a 422 on approve says the request failed, and the row moves to the failed requests', async () => {
    const api = withPending()
    // The stock went down after the request: the server cannot post it now.
    for (const holding of api.stock.items[0].holdings) holding.quantity = 0
    renderApp('/approvals')
    await approve('Masala Mix 200 g')
    expect(await screen.findByText('Not enough stock now; the request failed.')).toBeInTheDocument()
    await waitFor(() => expect(within(screen.getByRole('table', { name: 'Approval requests' })).getAllByRole('row')).toHaveLength(2))
    await userEvent.click(screen.getByRole('combobox', { name: 'Status' }))
    await userEvent.click(await screen.findByRole('option', { name: 'Failed' }))
    const row = await screen.findByRole('row', { name: /Masala Mix 200 g/ })
    expect(row).toHaveTextContent('Failed')
    expect(row).toHaveTextContent('Not enough stock at approval.')
  })

  it('UI-T-049: an empty inbox says so', async () => {
    serveStock()
    renderApp('/approvals')
    expect(await screen.findByText('Nothing waits for your approval.')).toBeInTheDocument()
  })
})

describe('UI-T-080: ApprovalInbox detail', () => {
  it('UI-T-080: reject needs a note; with one the request is rejected and the stock stays', async () => {
    const api = withPending()
    renderApp('/approvals')
    await userEvent.click(await screen.findByRole('button', { name: 'Reject Pouch 200 g' }))
    const dialog = await screen.findByRole('dialog', { name: 'Reject this request?' })
    await userEvent.click(within(dialog).getByRole('button', { name: 'Reject request' }))
    expect(await within(dialog).findByText('Enter a note of at least 3 characters.')).toBeInTheDocument()
    expect(api.writes().filter((entry) => entry.call.endsWith('/reject'))).toHaveLength(0)
    await userEvent.type(within(dialog).getByLabelText('Note'), 'Count again tomorrow')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Reject request' }))
    expect(await screen.findByText('Request rejected.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.stock.approvals.find((a) => a.adjustment.itemName === 'Pouch 200 g')).toMatchObject({ status: 'rejected', note: 'Count again tomorrow' })
    expect(api.stock.items.find((item) => item.name === 'Pouch 200 g')?.onHandQty).toBe(500)
  })

  it('UI-T-080: a 409 approval-already-decided reloads the list with a message', async () => {
    const api = withPending()
    server.use(http.post('*/v1/approvals/:approvalId/approve', () => problem(409, 'approval-already-decided', 'Already decided')))
    renderApp('/approvals')
    await inbox()
    const reads = () => api.calls.filter((entry) => entry.call === 'GET /v1/approvals' && entry.query.get('pageSize') === '25').length
    const before = reads()
    await approve('Pouch 200 g')
    expect(await screen.findByText('This request has already been decided by someone else. The list has been reloaded.')).toBeInTheDocument()
    await waitFor(() => expect(reads()).toBeGreaterThan(before))
  })

  it('UI-T-080: a staff member opening /approvals gets the 403 page and no Approvals entry (SEC-UI-009)', async () => {
    serveStock({ roleKind: 'staff', grants: stockGrants(['view', 'edit']) })
    renderApp('/approvals')
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
    const menu = screen.getByRole('navigation', { name: 'Main' })
    expect(within(menu).getByRole('link', { name: 'Stock on hand' })).toBeInTheDocument()
    expect(within(menu).queryByRole('link', { name: /^Approvals/ })).not.toBeInTheDocument()
  })
})
