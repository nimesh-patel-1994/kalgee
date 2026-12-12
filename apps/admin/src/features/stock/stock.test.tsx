import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'
import { stockItemId } from '@/test/stock-fixtures'
import { serveStock, stockGrants } from '@/test/stock-server'
import { addDays, todayIn } from '@/shared/lib/format'

const MASALA = stockItemId(1)
const HAMPER = stockItemId(2)
const TURMERIC = stockItemId(10)
/** Long enough for the two automatic retries (1 s and 2 s) of a network failure or `stock-busy` (UI-002). */
const AFTER_RETRIES = { timeout: 15_000 }

async function choose(combobox: string, option: string | RegExp, scope: HTMLElement = document.body) {
  await waitFor(() => expect(within(scope).getByRole('combobox', { name: combobox })).toBeEnabled())
  await userEvent.click(within(scope).getByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

/** Date inputs take a whole value at once (jsdom has no date picker). */
const setDate = (field: HTMLElement, value: string) => fireEvent.change(field, { target: { value } })

const postsTo = (api: ReturnType<typeof serveStock>, path: string) => api.writes().filter((entry) => entry.call === `POST /v1/${path}`)

async function openAdjust(id = MASALA) {
  renderApp(`/stock/${id}`)
  await userEvent.click(await screen.findByRole('button', { name: 'Adjust' }))
  return screen.findByRole('dialog', { name: 'Adjust stock' })
}

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-047: OpeningStockForm', () => {
  it('UI-T-047: a finished good takes batch fields, with the expiry required', async () => {
    serveStock()
    renderApp(`/stock/opening?stockItemId=${HAMPER}`)
    expect(await screen.findByRole('heading', { level: 1, name: /^Opening stock: Festive hamper/ })).toBeInTheDocument()
    expect(screen.getByLabelText('Batch number')).toBeInTheDocument()
    expect(screen.getByLabelText('Manufactured on')).toBeInTheDocument()
    expect(screen.getByLabelText('Expiry date')).toHaveAttribute('aria-required', 'true')
    expect(screen.getByLabelText('Selling price (₹)')).toBeInTheDocument()
    expect(screen.getByLabelText('MRP (₹)')).toBeInTheDocument()
    expect(screen.queryByLabelText('Supplier')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Lot number')).not.toBeInTheDocument()
  })

  it('UI-T-047: raw material takes lot fields with a supplier; the lines are posted with a key and the detail opens', async () => {
    const api = serveStock()
    renderApp(`/stock/opening?stockItemId=${TURMERIC}`)
    expect(await screen.findByLabelText('Lot number')).toBeInTheDocument()
    expect(screen.queryByLabelText('MRP (₹)')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Manufactured on')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Expiry date')).not.toHaveAttribute('aria-required')
    await userEvent.type(screen.getByLabelText('Quantity (kg)'), '2.5')
    await userEvent.type(screen.getByLabelText('Unit cost (₹)'), '200')
    await choose('Supplier', 'Banyan Packaging Works')
    // A second line, then removed again.
    await userEvent.click(screen.getByRole('button', { name: 'Add line' }))
    expect(screen.getByRole('group', { name: 'Line 2' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Remove line 2' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save opening stock' }))
    expect(await screen.findByText('Opening stock saved. On hand: 7 kg.')).toBeInTheDocument()
    await screen.findByRole('heading', { level: 1, name: 'Turmeric powder' })
    const [post] = postsTo(api, 'stock/opening')
    expect(post.key).toMatch(/^[0-9a-f-]{36}$/)
    expect(post.body).toEqual({ stockItemId: TURMERIC, lines: [{ number: null, quantity: 2.5, unitCost: 200, expiryDate: null, supplierId: expect.any(String) }] })
  })
})

describe('UI-T-079: OpeningStockForm rules', () => {
  it('UI-T-079: refuses an expiry before the manufacturing date and 1.5 pcs, and sends nothing', async () => {
    const api = serveStock()
    renderApp(`/stock/opening?stockItemId=${HAMPER}`)
    await userEvent.type(await screen.findByLabelText('Quantity (pcs)'), '1.5')
    await userEvent.type(screen.getByLabelText('Unit cost (₹)'), '900')
    setDate(screen.getByLabelText('Manufactured on'), '2026-12-01')
    setDate(screen.getByLabelText('Expiry date'), '2026-11-01')
    await userEvent.click(screen.getByRole('button', { name: 'Save opening stock' }))
    expect(await screen.findByText('The expiry date cannot be before the manufacturing date.')).toBeInTheDocument()
    expect(screen.getByText('pcs takes whole numbers only.')).toBeInTheDocument()
    expect(screen.getByLabelText('Quantity (pcs)')).toHaveAttribute('aria-invalid', 'true')
    expect(postsTo(api, 'stock/opening')).toHaveLength(0)
  })

  it('UI-T-079: opening-stock-closed shows the notice with a link to adjust the item', async () => {
    serveStock()
    renderApp(`/stock/opening?stockItemId=${MASALA}`)
    await userEvent.type(await screen.findByLabelText('Quantity (pcs)'), '5')
    await userEvent.type(screen.getByLabelText('Unit cost (₹)'), '60')
    setDate(screen.getByLabelText('Expiry date'), '2027-02-01')
    await userEvent.click(screen.getByRole('button', { name: 'Save opening stock' }))
    const notice = await screen.findByRole('alert')
    expect(notice).toHaveTextContent('Opening stock is closed for this item; use an adjustment.')
    expect(within(notice).getByRole('link', { name: 'use an adjustment' })).toHaveAttribute('href', `/stock/${MASALA}`)
  })

  it('UI-T-079: a retry after a network error resends the same Idempotency-Key (SEC-UI-009)', async () => {
    const api = serveStock()
    const keys: (string | null)[] = []
    let offline = true
    server.use(
      http.post('*/v1/stock/opening', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        if (offline) return HttpResponse.error()
      }),
    )
    renderApp(`/stock/opening?stockItemId=${HAMPER}`)
    await userEvent.type(await screen.findByLabelText('Quantity (pcs)'), '10')
    await userEvent.type(screen.getByLabelText('Unit cost (₹)'), '900')
    setDate(screen.getByLabelText('Expiry date'), '2027-03-31')
    await userEvent.click(screen.getByRole('button', { name: 'Save opening stock' }))
    expect(await screen.findByText(/could not reach the server/, {}, AFTER_RETRIES)).toBeInTheDocument()
    offline = false
    await userEvent.click(screen.getByRole('button', { name: 'Save opening stock' }))
    expect(await screen.findByText('Opening stock saved. On hand: 10 pcs.')).toBeInTheDocument()
    expect(keys.length).toBeGreaterThanOrEqual(2)
    expect(new Set(keys).size).toBe(1)
    expect(postsTo(api, 'stock/opening').map((entry) => entry.key)).toEqual([keys[0]])
  })
})

describe('UI-T-048: AdjustmentForm', () => {
  it('UI-T-048: a missing reason is refused before sending; reduce shows the FEFO preview, 10 Jan batch first', async () => {
    const api = serveStock()
    const dialog = await openAdjust()
    await userEvent.type(within(dialog).getByLabelText('Quantity (pcs)'), '50')
    const preview = await within(dialog).findByRole('region', { name: 'Stock used' })
    const lines = within(preview).getAllByRole('listitem')
    expect(lines[0]).toHaveTextContent('B-261101-1, expires 10 Jan 2027: 40 pcs at ₹60.00')
    expect(lines[1]).toHaveTextContent('B-261115-1, expires 20 Jan 2027: 10 pcs at ₹62.00')
    expect(preview).toHaveTextContent('Value: ₹3,020.00')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save adjustment' }))
    expect(await within(dialog).findByText('Enter a reason of at least 3 characters.')).toBeInTheDocument()
    expect(postsTo(api, 'stock/adjustments')).toHaveLength(0)
  })

  it('UI-T-048: above the approval value the staff member is told it waits for approval, and the stock is unchanged', async () => {
    const api = serveStock({ roleKind: 'staff', grants: stockGrants(['view', 'edit']), name: 'Ravi Kumar' })
    const dialog = await openAdjust()
    await userEvent.type(within(dialog).getByLabelText('Quantity (pcs)'), '100')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Water damage in store')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save adjustment' }))
    expect(await screen.findByText('Sent for approval; stock changes after the Company Admin approves.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.stock.adjustments[0]).toMatchObject({ status: 'pending-approval', quantity: 100 })
    expect(api.stock.items[0].onHandQty).toBe(120)
    // The Opening stock action needs stock:create.
    expect(screen.queryByRole('link', { name: 'Opening stock' })).not.toBeInTheDocument()
  })

  it('UI-T-048: a 422 insufficient-stock names the item, what is available and the unit (AC REQ-025 #2)', async () => {
    serveStock()
    server.use(http.post('*/v1/stock/adjustments', () => problem(422, 'insufficient-stock', 'Not enough stock', { itemName: 'Masala Mix', available: 3, requested: 5, unitCode: 'pcs' })))
    const dialog = await openAdjust()
    await userEvent.type(within(dialog).getByLabelText('Quantity (pcs)'), '5')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Counted short')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save adjustment' }))
    expect(await within(dialog).findByText('Only 3 pcs of Masala Mix available.')).toBeInTheDocument()
    expect(within(dialog).queryByRole('button', { name: 'Retry' })).not.toBeInTheDocument()
  })

  it('UI-T-048: adding to a new batch sends its fields; a Company Admin adjustment is applied at once', async () => {
    const api = serveStock()
    const dialog = await openAdjust()
    await choose('Direction', 'Add', dialog)
    await userEvent.type(within(dialog).getByLabelText('Quantity (pcs)'), '6')
    await choose('Batch', 'New batch', dialog)
    await userEvent.type(within(dialog).getByLabelText('Unit cost (₹)'), '61')
    setDate(within(dialog).getByLabelText('Expiry date'), '2027-02-28')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Found in store room')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save adjustment' }))
    expect(await screen.findByText('Stock adjusted.')).toBeInTheDocument()
    expect(postsTo(api, 'stock/adjustments')[0].body).toMatchObject({ direction: 'add', quantity: 6, holdingId: null, newHolding: { unitCost: 61, expiryDate: '2027-02-28' } })
    expect(api.stock.items[0].onHandQty).toBe(126)
  })
})

describe('UI-T-082: AdjustmentForm retry', () => {
  it('UI-T-082: after a 409 stock-busy the retry sends the same key and succeeds', async () => {
    const api = serveStock()
    server.use(http.post('*/v1/stock/adjustments', () => problem(409, 'stock-busy', 'Stock busy', {}, { 'Retry-After': '1' }), { once: true }))
    const dialog = await openAdjust()
    await userEvent.type(within(dialog).getByLabelText('Quantity (pcs)'), '2')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Damaged pouch')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save adjustment' }))
    // The busy answer came from the override; the stock server saw the automatic retry, with the key of the first try.
    await waitFor(() => expect(postsTo(api, 'stock/adjustments')).toHaveLength(1), AFTER_RETRIES)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.stock.items[0].onHandQty).toBe(118)
    const sent = postsTo(api, 'stock/adjustments')
    expect(api.stock.replies.has(sent[0].key ?? '')).toBe(true)
  })

  it('UI-T-082: the Retry button resends the same key; a changed quantity gets a new key', async () => {
    serveStock()
    const keys: (string | null)[] = []
    let busy = true
    server.use(
      http.post('*/v1/stock/adjustments', ({ request }) => {
        keys.push(request.headers.get('Idempotency-Key'))
        if (busy) return problem(409, 'stock-busy', 'Stock busy', {}, { 'Retry-After': '1' })
      }),
    )
    const dialog = await openAdjust()
    await userEvent.type(within(dialog).getByLabelText('Quantity (pcs)'), '2')
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Damaged pouch')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save adjustment' }))
    expect(await within(dialog).findByText('The stock of this item is busy. Try again.', {}, AFTER_RETRIES)).toBeInTheDocument()
    const first = keys[0]
    expect(new Set(keys)).toEqual(new Set([first]))
    // The same values again: the same key.
    keys.length = 0
    await userEvent.click(within(dialog).getByRole('button', { name: 'Retry' }))
    expect(await within(dialog).findByText('The stock of this item is busy. Try again.', {}, AFTER_RETRIES)).toBeInTheDocument()
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Save adjustment' })).toBeEnabled(), AFTER_RETRIES)
    expect(new Set(keys)).toEqual(new Set([first]))
    // A changed quantity is a new submission: a new key.
    keys.length = 0
    busy = false
    await userEvent.clear(within(dialog).getByLabelText('Quantity (pcs)'))
    await userEvent.type(within(dialog).getByLabelText('Quantity (pcs)'), '3')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save adjustment' }))
    expect(await screen.findByText('Stock adjusted.')).toBeInTheDocument()
    expect(keys).toHaveLength(1)
    expect(keys[0]).not.toBe(first)
  })
})

describe('UI-T-050: StockDetail', () => {
  it('UI-T-050: two batches with quantity and prices in FEFO order; Show empty asks for the empty ones', async () => {
    const api = serveStock()
    renderApp(`/stock/${MASALA}`)
    const table = await screen.findByRole('table', { name: 'Batches, first to expire first' })
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows).toHaveLength(2)
    expect(rows[0]).toHaveTextContent('B-261101-1')
    expect(rows[0]).toHaveTextContent('40')
    expect(rows[0]).toHaveTextContent('₹60.00')
    expect(rows[0]).toHaveTextContent('₹95.00')
    expect(rows[0]).toHaveTextContent('₹100.00')
    expect(rows[0]).toHaveTextContent('10 Jan 2027')
    expect(rows[1]).toHaveTextContent('B-261115-1')
    expect(rows[1]).toHaveTextContent('₹62.00')
    expect(screen.getByRole('link', { name: 'Opening stock' })).toHaveAttribute('href', `/stock/opening?stockItemId=${MASALA}`)
    await userEvent.click(screen.getByRole('switch', { name: 'Show empty' }))
    await waitFor(() => expect(within(screen.getByRole('table', { name: /^Batches/ })).getAllByRole('row')).toHaveLength(4))
    expect(api.calls.at(-1)?.query.get('includeEmpty')).toBe('true')
  })

  it('UI-T-050: the list shows on hand per type, with the below-minimum badge and the nearest expiry', async () => {
    const api = serveStock()
    renderApp('/stock')
    const table = await screen.findByRole('table', { name: 'Stock: Finished goods' })
    const masala = within(table).getByRole('link', { name: 'Masala Mix 200 g' }).closest('tr') as HTMLElement
    expect(masala).toHaveTextContent('120 pcs')
    expect(masala).toHaveTextContent('10 Jan 2027')
    await userEvent.click(screen.getByRole('tab', { name: 'Raw material' }))
    const raw = await screen.findByRole('table', { name: 'Stock: Raw material' })
    expect(within(raw).getByRole('row', { name: /Turmeric powder/ })).toHaveTextContent('Below minimum')
    expect(api.calls.at(-1)?.query.get('itemType')).toBe('raw-material')
  })

  it('UI-T-050: a user without stock:view gets the 403 page and no Stock entry in the menu', async () => {
    serveStock({ roleKind: 'staff', grants: [{ module: 'products', actions: ['view'] }] })
    renderApp('/stock')
    expect(await screen.findByText("You don't have access to this page.")).toBeInTheDocument()
    expect(within(screen.getByRole('navigation', { name: 'Main' })).queryByRole('link', { name: 'Stock on hand' })).not.toBeInTheDocument()
  })
})

describe('UI-T-081: StockLedger', () => {
  it('UI-T-081: a 31-day range is sent as from/to; the next page is requested; the source filter shows signed quantities and balances', async () => {
    const api = serveStock()
    renderApp(`/stock/${MASALA}?tab=ledger`)
    await screen.findByRole('table', { name: 'Movements, newest first' })
    const today = todayIn(Intl.DateTimeFormat().resolvedOptions().timeZone)
    const from = addDays(today, -30)
    setDate(screen.getByLabelText('From'), from)
    const movements = () => api.calls.filter((entry) => entry.call === `GET /v1/stock/items/${MASALA}/movements`)
    await waitFor(() => expect(movements().at(-1)?.query.get('from')).toBe(new Date(`${from}T00:00:00`).toISOString()))
    expect(movements().at(-1)?.query.get('to')).toBe(new Date(`${addDays(today, 1)}T00:00:00`).toISOString())

    // 30 movements in range: 25 on the first page.
    expect(screen.getByText(/Page 1 of 2/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(movements().at(-1)?.query.get('page')).toBe('2'))
    expect(await screen.findByText(/Page 2 of 2/)).toBeInTheDocument()

    await choose('Source', 'Opening')
    await waitFor(() => expect(movements().at(-1)?.query.get('source')).toBe('opening'))
    await waitFor(() => expect(within(screen.getByRole('table', { name: 'Movements, newest first' })).getAllByRole('row')).toHaveLength(3))
    const rows = within(screen.getByRole('table', { name: 'Movements, newest first' })).getAllByRole('row').slice(1)
    expect(rows[0]).toHaveTextContent('+80')
    expect(rows[0]).toHaveTextContent('120')
    expect(rows[1]).toHaveTextContent('+40')
    expect(movements().at(-1)?.query.get('page')).toBe('1')
  })

  it('UI-T-081: adjustments show as signed quantities, and a range above 366 days is refused before sending', async () => {
    serveStock()
    renderApp(`/stock/${MASALA}?tab=ledger`)
    const table = await screen.findByRole('table', { name: 'Movements, newest first' })
    expect(within(table).getAllByText('−1').length).toBeGreaterThan(0)
    // A press releases the held messages of an earlier test's Radix click (useAfterPress).
    await userEvent.click(screen.getByLabelText('From'))
    setDate(screen.getByLabelText('From'), '2024-01-01')
    expect(await screen.findByText('Choose at most 366 days.')).toBeInTheDocument()
    expect(screen.getByText('Correct the dates to see the movements.')).toBeInTheDocument()
  })
})

describe('UI-047: adjustment list', () => {
  it('UI-047: lists adjustments with status filter and failure reasons', async () => {
    const api = serveStock()
    api.stock.adjustments.push({
      id: '0b0f6f5e-1f3a-4a57-9a51-005500000001',
      kind: 'adjustment',
      stockItemId: MASALA,
      itemType: 'finished-good',
      itemName: 'Masala Mix 200 g',
      unitCode: 'pcs',
      direction: 'reduce',
      quantity: 90,
      value: 5500,
      reason: 'Expired stock',
      status: 'failed',
      failureReason: 'Not enough stock at approval.',
      requestedByName: 'Ravi Kumar',
      requestedAt: '2026-12-05T08:00:00Z',
      version: 2,
    })
    renderApp('/stock/adjustments')
    const row = await screen.findByRole('row', { name: /Masala Mix 200 g/ })
    expect(row).toHaveTextContent('−90 pcs')
    expect(row).toHaveTextContent('₹5,500.00')
    expect(row).toHaveTextContent('Failed')
    expect(row).toHaveTextContent('Not enough stock at approval.')
    await choose('Status', 'Applied')
    expect(await screen.findByText('No adjustments with this status.')).toBeInTheDocument()
    expect(api.calls.at(-1)?.query.get('status')).toBe('applied')
  })
})

describe('UI-047: wastage requests in the adjustment list', () => {
  it('UI-047: a wastage waiting for approval is listed with its type, also from the status link', async () => {
    const api = serveStock()
    const base = {
      stockItemId: MASALA,
      itemType: 'finished-good' as const,
      unitCode: 'pcs',
      direction: 'reduce' as const,
      quantity: 55,
      value: 5500,
      status: 'pending-approval' as const,
      requestedByName: 'Ravi Kumar',
      requestedAt: '2026-12-07T08:00:00Z',
      version: 1,
    }
    api.stock.adjustments.push(
      { ...base, id: '0b0f6f5e-1f3a-4a57-9a51-005500000301', kind: 'wastage', itemName: 'Wasted Masala Mix', wastageReason: 'damage', reason: 'Cartons wet' },
      { ...base, id: '0b0f6f5e-1f3a-4a57-9a51-005500000302', kind: 'adjustment', itemName: 'Counted Masala Mix', reason: 'Count correction' },
    )
    renderApp('/stock/adjustments?status=pending-approval')
    const wasted = await screen.findByRole('row', { name: /Wasted Masala Mix/ })
    expect(wasted).toHaveTextContent('Wastage')
    expect(wasted).toHaveTextContent('Damage: Cartons wet')
    expect(screen.getByRole('row', { name: /Counted Masala Mix/ })).toHaveTextContent('Adjustment')
  })
})

describe('UI-T-086: adjustment list status from the address (CHG-103)', () => {
  const adjustment = (n: number, status: 'applied' | 'rejected', itemName: string) => ({
    id: `0b0f6f5e-1f3a-4a57-9a51-00550000010${n}`,
    kind: 'adjustment' as const,
    stockItemId: MASALA,
    itemType: 'finished-good' as const,
    itemName,
    unitCode: 'pcs',
    direction: 'reduce' as const,
    quantity: 40,
    value: 6000,
    reason: 'Write-off after count',
    status,
    failureReason: null,
    requestedByName: 'Ravi Kumar',
    requestedAt: '2026-12-07T08:00:00Z',
    version: 2,
  })

  const lastListStatus = (api: ReturnType<typeof serveStock>) => api.calls.filter((entry) => entry.call === 'GET /v1/stock/adjustments').at(-1)?.query.get('status')

  it('UI-T-086: ?status=rejected opens the list filtered on Rejected and the filter keeps the address in step', async () => {
    const api = serveStock()
    api.stock.adjustments.push(adjustment(1, 'rejected', 'Rejected Masala Mix'), adjustment(2, 'applied', 'Applied Masala Mix'))
    const { router } = renderApp('/stock/adjustments?status=rejected')
    expect(await screen.findByRole('row', { name: /Rejected Masala Mix/ })).toBeInTheDocument()
    expect(screen.queryByRole('row', { name: /Applied Masala Mix/ })).not.toBeInTheDocument()
    expect(screen.getByRole('combobox', { name: 'Status' })).toHaveTextContent('Rejected')
    expect(lastListStatus(api)).toBe('rejected')

    await choose('Status', 'All statuses')
    expect(await screen.findByRole('row', { name: /Applied Masala Mix/ })).toBeInTheDocument()
    expect(router.state.location.search).toBe('')
    await choose('Status', 'Applied')
    await waitFor(() => expect(router.state.location.search).toBe('?status=applied'))
    expect(lastListStatus(api)).toBe('applied')
  })

  it('UI-T-086: a link that changes ?status= starts on the first page', async () => {
    const api = serveStock()
    for (let n = 0; n < 30; n += 1) api.stock.adjustments.push({ ...adjustment(1, 'applied', `Applied item ${n}`), id: `0b0f6f5e-1f3a-4a57-9a51-0055000002${String(n).padStart(2, '0')}` })
    const { router } = renderApp('/stock/adjustments?status=applied')
    expect(await screen.findByRole('row', { name: /Applied item 0\b/ })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /next/i }))
    await waitFor(() => expect(api.calls.filter((entry) => entry.call === 'GET /v1/stock/adjustments').at(-1)?.query.get('page')).toBe('2'))

    await act(() => router.navigate('/stock/adjustments?status=rejected'))
    await waitFor(() => expect(lastListStatus(api)).toBe('rejected'))
    expect(api.calls.filter((entry) => entry.call === 'GET /v1/stock/adjustments').at(-1)?.query.get('page')).toBe('1')
  })

  it('UI-T-086: an unknown ?status= shows All statuses', async () => {
    const api = serveStock()
    api.stock.adjustments.push(adjustment(1, 'rejected', 'Rejected Masala Mix'), adjustment(2, 'applied', 'Applied Masala Mix'))
    renderApp('/stock/adjustments?status=bogus')
    expect(await screen.findByRole('row', { name: /Applied Masala Mix/ })).toBeInTheDocument()
    expect(screen.getByRole('row', { name: /Rejected Masala Mix/ })).toBeInTheDocument()
    expect(screen.getByRole('combobox', { name: 'Status' })).toHaveTextContent('All statuses')
    expect(lastListStatus(api)).toBeNull()
  })
})
