import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { addDays, todayIn } from '@/shared/lib/format'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { stockItemId } from '@/test/stock-fixtures'
import { serveStockMasters, stockMasterGrants } from '@/test/stock-masters-server'

const HAMPER = stockItemId(2)
const TURMERIC = stockItemId(10)
const FRONT_LABEL = stockItemId(12)

async function choose(combobox: string, option: string | RegExp, scope: HTMLElement) {
  await waitFor(() => expect(within(scope).getByRole('combobox', { name: combobox })).toBeEnabled())
  await userEvent.click(within(scope).getByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

async function openDialog(button: string | RegExp, title: string) {
  await userEvent.click(await screen.findByRole('button', { name: button }))
  return screen.findByRole('dialog', { name: title })
}

const caller = { companyAdmin: true, can: () => true, name: 'Asha Verma' }
const lot = (api: ReturnType<typeof serveStockMasters>, quantity: number, unitCost: number, key: string) =>
  api.handle('POST', 'stock/receipts', new URLSearchParams(), { stockItemId: TURMERIC, lines: [{ quantity, unitCost }] }, caller, key)

beforeEach(() => {
  resetSession()
  setViewport(1280)
})

describe('UI-T-051: PriceHistory', () => {
  it('UI-T-051: lots at 50 and 60 show latest 60 and the average by quantity (AC WB-1.4.3 #1)', async () => {
    const api = serveStockMasters()
    lot(api, 10, 50, 'first')
    lot(api, 30, 60, 'second')
    renderApp('/raw-materials')
    const dialog = await openDialog('Price history of Turmeric powder', 'Price history')
    expect(await within(dialog).findByText('Latest price')).toBeInTheDocument()
    expect(within(dialog).getByText('Latest price').nextElementSibling).toHaveTextContent('₹60.00')
    expect(within(dialog).getByText('Average price (by quantity)').nextElementSibling).toHaveTextContent('₹57.50')
    expect(within(within(dialog).getByRole('table', { name: 'Price history, newest first' })).getAllByRole('row')).toHaveLength(3)
  })
})

describe('UI-T-052: PackingItems', () => {
  it('UI-T-052: a stock-in raises the quantity on hand, posted with a key', async () => {
    const api = serveStockMasters()
    renderApp('/packing-items')
    const row = () => screen.getByRole('row', { name: /Pouch 200 g/ })
    await screen.findByRole('table', { name: 'Packing items' })
    expect(within(row()).getByRole('cell', { name: '500' })).toBeInTheDocument()
    const dialog = await openDialog('Stock in Pouch 200 g', 'Stock in')
    await userEvent.type(await within(dialog).findByLabelText('Quantity (pcs)'), '100')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save stock in' }))
    expect(await screen.findByText('Stock added. On hand: 600 pcs.')).toBeInTheDocument()
    await waitFor(() => expect(within(row()).getByRole('cell', { name: '600' })).toBeInTheDocument())
    const [post] = api.writes()
    expect(post.call).toBe('POST /v1/stock/receipts')
    expect(post.key).toMatch(/^[0-9a-f-]{36}$/)
    expect(post.body).toEqual({ stockItemId: stockItemId(11), lines: [{ number: null, quantity: 100, unitCost: 1.5, expiryDate: null, supplierId: null }] })
  })
})

describe('UI-T-053: WastageForm', () => {
  it('UI-T-053: 20 misprinted labels lower the stock and are listed as wastage (AC WB-1.4.3 #2)', async () => {
    const api = serveStockMasters()
    const { router } = renderApp(`/stock/${FRONT_LABEL}`)
    const dialog = await openDialog('Record wastage', 'Record wastage')
    await choose('Reason', 'Misprint', dialog)
    await userEvent.type(within(dialog).getByLabelText('Quantity (pcs)'), '20')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save wastage' }))
    expect(await screen.findByText('Wastage recorded.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByText('On hand').nextElementSibling).toHaveTextContent('980 pcs'))
    expect(api.writes()[0]).toMatchObject({ call: 'POST /v1/stock/wastage', body: { stockItemId: FRONT_LABEL, reason: 'misprint', quantity: 20, note: null, holdingId: null } })
    expect(api.writes()[0].key).toMatch(/^[0-9a-f-]{36}$/)
    await router.navigate('/stock/wastage')
    const table = await screen.findByRole('table', { name: 'Wastage, newest first' })
    const row = within(table).getByRole('row', { name: /Masala Mix front label/ })
    expect(row).toHaveTextContent('Misprint')
    expect(row).toHaveTextContent('20 pcs')
    expect(row).toHaveTextContent('₹8.00')
  })

  it('UI-T-053: misprint is for labels only, and a large value by staff shows the approval notice (202)', async () => {
    const api = serveStockMasters({ roleKind: 'staff' })
    lot(api, 100, 220, 'big')
    renderApp(`/stock/${TURMERIC}`)
    const dialog = await openDialog('Record wastage', 'Record wastage')
    await userEvent.click(within(dialog).getByRole('combobox', { name: 'Reason' }))
    expect((await screen.findAllByRole('option')).map((option) => option.textContent)).toEqual(['Wastage', 'Spoilage', 'Damage'])
    await userEvent.click(screen.getByRole('option', { name: 'Spoilage' }))
    await userEvent.type(within(dialog).getByLabelText('Quantity (kg)'), '50')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save wastage' }))
    expect(await screen.findByText('Sent for approval; stock changes after the Company Admin approves.')).toBeInTheDocument()
    expect(api.state.wastage).toHaveLength(0)
  })
})

describe('UI-T-083: stock master forms', () => {
  it('UI-T-083: a taken raw material code is shown on the code field', async () => {
    serveStockMasters()
    renderApp('/raw-materials')
    const dialog = await openDialog('New raw material', 'New raw material')
    await userEvent.type(within(dialog).getByLabelText('Code'), 'rm-tur')
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Turmeric whole')
    await choose('Unit', 'Kilogram (kg)', dialog)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create raw material' }))
    expect(await within(dialog).findByText('Another raw material already uses this code.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Code')).toHaveAttribute('aria-invalid', 'true')
  })

  it('UI-T-083: label-exists is shown on the form; a PDF design is accepted and offered as a download', async () => {
    const api = serveStockMasters()
    renderApp('/labels')
    const dialog = await openDialog('New label', 'New label')
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Second front label')
    await choose('Product', 'Masala Mix 200 g', dialog)
    await userEvent.type(within(dialog).getByLabelText('Size'), '50 x 25 mm')
    await userEvent.type(within(dialog).getByLabelText('Language'), 'English')
    await choose('Unit', 'Pieces (pcs)', dialog)
    await userEvent.upload(within(dialog).getByLabelText('Design file'), new File(['%PDF-1.7'], 'design.pdf', { type: 'application/pdf' }))
    expect(await within(dialog).findByRole('button', { name: 'Download the design of this label' })).toHaveTextContent('Download PDF')
    expect(within(dialog).queryByRole('img')).not.toBeInTheDocument()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create label' }))
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('A label for this product, size and language exists already.')
    await userEvent.clear(within(dialog).getByLabelText('Language'))
    await userEvent.type(within(dialog).getByLabelText('Language'), 'Hindi')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Create label' }))
    expect(await screen.findByText('Label created.')).toBeInTheDocument()
    expect(api.writes().at(-1)?.body).toMatchObject({ language: 'Hindi', designFileId: api.state.files[0].id })
    expect(await screen.findByRole('button', { name: 'Download the design of Second front label' })).toBeInTheDocument()
  })

  it('UI-T-083: a stock-in is pre-filled with the standard price', async () => {
    serveStockMasters()
    renderApp('/raw-materials')
    const dialog = await openDialog('Stock in Turmeric powder', 'Stock in')
    expect(await within(dialog).findByLabelText('Unit cost (₹)')).toHaveValue('220')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Add line' }))
    expect(within(dialog).getAllByLabelText('Unit cost (₹)')[1]).toHaveValue('220')
  })

  it('UI-T-083: without create and edit rights the list has no form or stock-in actions', async () => {
    serveStockMasters({ roleKind: 'staff', grants: stockMasterGrants(['raw_materials', 'stock'], ['view']) })
    renderApp('/raw-materials')
    expect(await screen.findByRole('link', { name: 'Stock of Turmeric powder' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^(New|Edit|Stock in)/ })).not.toBeInTheDocument()
  })
})

describe('UI-T-054: AlertsWidget', () => {
  it('UI-T-054: one low-stock alert is shown once, also after the job ran again (AC WB-1.4.3 #3)', async () => {
    const api = serveStockMasters()
    api.runAlertJob()
    renderApp('/')
    const widget = await screen.findByRole('region', { name: 'Low stock' })
    expect(await within(widget).findAllByRole('listitem')).toHaveLength(1)
    expect(within(widget).getByRole('link', { name: 'Turmeric powder' })).toHaveAttribute('href', `/stock/${TURMERIC}`)
    expect(within(widget).getByRole('link', { name: 'View all 1 low stock alerts' })).toHaveAttribute('href', '/alerts?kind=low-stock')
    expect(screen.getByRole('region', { name: 'Expiring soon' })).toBeInTheDocument()
    expect(api.calls.find((entry) => entry.call === 'GET /v1/alerts')?.query.get('pageSize')).toBe('5')
  })

  it('UI-T-054: the widgets are hidden without alerts:view', async () => {
    const api = serveStockMasters({ roleKind: 'staff', grants: stockMasterGrants(['stock'], ['view']) })
    renderApp('/')
    expect(await screen.findByRole('link', { name: 'Stock on hand' })).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Low stock' })).not.toBeInTheDocument()
    expect(api.calls.filter((entry) => entry.call === 'GET /v1/alerts')).toHaveLength(0)
  })

  it('UI-T-054: an alert is acknowledged from the list', async () => {
    const api = serveStockMasters()
    renderApp('/alerts?kind=low-stock')
    await userEvent.click(await screen.findByRole('button', { name: /^Acknowledge Turmeric powder/ }))
    expect(await screen.findByText('Acknowledged: Turmeric powder.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('row', { name: /Turmeric powder/ })).toHaveTextContent('Asha Verma'))
    expect(api.writes()).toHaveLength(1)
  })
})

describe('UI-T-084: ExpiryView', () => {
  it('UI-T-084: within 15 days, the expired lot is marked with text and the rows are sorted by date', async () => {
    const api = serveStockMasters()
    const today = todayIn('UTC')
    const [turmeric, pouch] = [TURMERIC, stockItemId(11)].map((itemId) => api.state.items.find((item) => item.id === itemId)!)
    turmeric.holdings[0].expiryDate = addDays(today, 10)
    pouch.holdings[0].expiryDate = addDays(today, -2)
    renderApp('/stock/expiry')
    await userEvent.click(await screen.findByRole('combobox', { name: 'Expiring within' }))
    await userEvent.click(await screen.findByRole('option', { name: '15 days' }))
    await waitFor(() => expect(api.calls.some((entry) => entry.call === 'GET /v1/stock/expiry' && entry.query.get('withinDays') === '15')).toBe(true))
    const table = await screen.findByRole('table', { name: 'Batches and lots, first to expire first' })
    const [, first, second] = within(table).getAllByRole('row')
    expect(first).toHaveTextContent('Pouch 200 g')
    expect(within(first).getByText('Expired')).toBeInTheDocument()
    expect(second).toHaveTextContent('Turmeric powder')
    expect(second).toHaveTextContent('10 days left')
  })
})

describe('UI-T-085: ThresholdsDialog', () => {
  it('UI-T-085: 2.5 pcs is refused; the saved minimum sends the version and the badge follows the answer', async () => {
    const api = serveStockMasters()
    renderApp(`/stock/${HAMPER}`)
    expect(await screen.findByRole('heading', { level: 1, name: /^Festive hamper/ })).toBeInTheDocument()
    expect(screen.queryByText('Below minimum')).not.toBeInTheDocument()
    const dialog = await openDialog('Minimum stock', 'Minimum stock')
    const minimum = within(dialog).getByLabelText('Minimum (pcs)')
    await userEvent.clear(minimum)
    await userEvent.type(minimum, '2.5')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save minimum' }))
    expect(await within(dialog).findByText('pcs takes whole numbers only.')).toBeInTheDocument()
    expect(minimum).toHaveAttribute('aria-invalid', 'true')
    expect(api.writes()).toHaveLength(0)
    await userEvent.clear(minimum)
    await userEvent.type(minimum, '3')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save minimum' }))
    expect(await screen.findByText('Below minimum')).toBeInTheDocument()
    expect(api.writes()).toMatchObject([{ call: `PUT /v1/stock/items/${HAMPER}/thresholds`, body: { minStockQty: 3, reorderQty: 0, version: 1 } }])
  })
})

describe('UI-T-055: Valuation', () => {
  it('UI-T-055: 10 units at cost 50 and selling 80 are worth 500 and 800 (AC REQ-028)', async () => {
    const api = serveStockMasters()
    const hamper = api.state.items.find((item) => item.id === HAMPER)!
    hamper.onHandQty = 10
    hamper.holdings.push({ ...api.state.items[0].holdings[0], quantity: 10, unitCost: 50, sellingPrice: 80 })
    api.state.items.splice(0, api.state.items.length, hamper, ...api.state.items.filter((item) => item.id === TURMERIC))
    renderApp('/stock/valuation')
    const totals = await screen.findByRole('table', { name: 'Value by stock type' })
    const finished = within(totals).getByRole('row', { name: /^Finished goods/ })
    expect(finished).toHaveTextContent('₹500.00')
    expect(finished).toHaveTextContent('₹800.00')
    expect(within(totals).getByRole('row', { name: /^Raw material/ })).toHaveTextContent('—')
    expect(screen.getByText(/only finished goods are sold/)).toBeInTheDocument()
    expect(within(screen.getByRole('table', { name: 'Value by item' })).getByRole('row', { name: /^Festive hamper/ })).toHaveTextContent('₹800.00')
  })
})
